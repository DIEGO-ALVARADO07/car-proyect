using Inventario.SharedKernel.Domain;

namespace Inventario.Ventas.Domain;

public enum TipoVenta
{
    Contado,
    Credito,
}

public enum EstadoVenta
{
    Registrada,
    Anulada,
}

/// <summary>RF-VEN-11: el negocio factura a mano en su propio sistema y aquí registra el número.</summary>
public enum EstadoFacturacion
{
    PorFacturar,
    Facturada,
}

/// <summary>Línea que pide el caso de uso, con precio y costo ya tomados del producto.</summary>
/// <param name="Descuento">Descuento de la línea en pesos (no por unidad).</param>
public sealed record LineaVentaNueva(
    Guid ProductoId, string Referencia, string Descripcion, decimal Cantidad, decimal PrecioUnitario,
    decimal Descuento, decimal CostoUnitario);

public sealed record PagoNuevo(MetodoPago MetodoPago, decimal Valor, string? Referencia);

/// <summary>
/// Registro de una venta (la aplicación NO cobra ni factura). Guarda una copia de referencia,
/// descripción, precio y costo de cada producto del momento (RN-05): si después cambia el
/// producto, la venta no cambia. El costo congelado da el margen real.
/// </summary>
public sealed class Venta : Entity, ITenantEntity, IAuditable
{
    /// <summary>RF-AUD-01: se auditan los cambios (cierre, anulación...), no cada creación.</summary>
    bool IAuditable.DebeAuditar(CambioAuditado cambio, IReadOnlyCollection<string> propiedadesModificadas) =>
        cambio == CambioAuditado.Modificado;


    public const int MaxLineas = 200;
    public const int MaxNotas = 300;
    public const int MaxMotivo = 200;
    public const int MaxNumeroFactura = 40;

    private readonly List<VentaDetalle> _lineas = [];
    private readonly List<VentaPago> _pagos = [];

    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public string Numero { get; private set; } = null!;
    public DateTimeOffset Fecha { get; private set; }
    public TipoVenta Tipo { get; private set; }
    public Guid? ClienteId { get; private set; }
    public Guid VendedorId { get; private set; }
    public Guid SesionCajaId { get; private set; }

    /// <summary>Suma de cantidad × precio, antes de descuentos.</summary>
    public decimal Subtotal { get; private set; }
    public decimal DescuentoTotal { get; private set; }
    public decimal Total { get; private set; }
    public decimal CostoTotal { get; private set; }
    public EstadoVenta Estado { get; private set; }
    public string? MotivoAnulacion { get; private set; }
    public Guid? AnuladaPor { get; private set; }
    public DateTimeOffset? AnuladaEn { get; private set; }

    /// <summary>RF-VEN-17: total ≥ 5 UVT del año de la venta.</summary>
    public bool RequiereFacturaElectronica { get; private set; }
    public EstadoFacturacion EstadoFacturacion { get; private set; }
    public string? NumeroFacturaExterna { get; private set; }
    public Guid? FacturadaPor { get; private set; }
    public DateTimeOffset? FacturadaEn { get; private set; }
    public string? Notas { get; private set; }

    public IReadOnlyList<VentaDetalle> Lineas => _lineas.AsReadOnly();
    public IReadOnlyList<VentaPago> Pagos => _pagos.AsReadOnly();
    public decimal Margen => Total - CostoTotal;

    private Venta() { }

    /// <summary>
    /// RF-VEN-09: venta de contado. El descuento general se reparte entre las líneas según su
    /// valor, para que cada producto muestre su precio real. RN-06: los pagos suman el total.
    /// </summary>
    /// <param name="topeFacturaElectronica">5 UVT del año (null si no hay UVT cargada).</param>
    public static Venta RegistrarContado(
        Guid tenantId, Guid sucursalId, string numero, Guid? clienteId, Guid vendedorId, Guid sesionCajaId,
        IReadOnlyList<LineaVentaNueva> lineas, decimal descuentoGeneral, IReadOnlyList<PagoNuevo> pagos,
        decimal? topeFacturaElectronica, string? notas, DateTimeOffset ahora)
    {
        var venta = Registrar(TipoVenta.Contado, tenantId, sucursalId, numero, clienteId, vendedorId, sesionCajaId,
            lineas, descuentoGeneral, pagos, topeFacturaElectronica, notas, ahora);
        var pagado = venta._pagos.Sum(p => p.Valor);
        if (pagado != venta.Total)
            throw new DomainException($"Los pagos ({pagado:N2}) deben sumar el total de la venta ({venta.Total:N2}).");
        return venta;
    }

    /// <summary>
    /// RF-VEN-07 / RN-07: venta a crédito. Necesita cliente; los pagos son la cuota inicial (puede
    /// ser cero) y deben dejar algo por financiar. Cuenta como venta del día (RN-08); a la caja
    /// entra solo la cuota inicial.
    /// </summary>
    public static Venta RegistrarCredito(
        Guid tenantId, Guid sucursalId, string numero, Guid clienteId, Guid vendedorId, Guid sesionCajaId,
        IReadOnlyList<LineaVentaNueva> lineas, decimal descuentoGeneral, IReadOnlyList<PagoNuevo> cuotaInicial,
        decimal? topeFacturaElectronica, string? notas, DateTimeOffset ahora)
    {
        if (clienteId == Guid.Empty) throw new DomainException("La venta a crédito necesita un cliente identificado.");
        var venta = Registrar(TipoVenta.Credito, tenantId, sucursalId, numero, clienteId, vendedorId, sesionCajaId,
            lineas, descuentoGeneral, cuotaInicial, topeFacturaElectronica, notas, ahora);
        if (venta.CuotaInicial >= venta.Total)
            throw new DomainException($"La cuota inicial ({venta.CuotaInicial:N2}) debe ser menor que el total ({venta.Total:N2}).");
        return venta;
    }

    /// <summary>Total que tendría la venta (para armar el plan de crédito antes de registrarla).</summary>
    public static decimal CalcularTotal(IReadOnlyList<LineaVentaNueva> lineas, decimal descuentoGeneral)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (lineas.Count == 0) throw new DomainException("La venta necesita al menos un producto.");
        var netos = lineas.Select(l => ValidarLinea(l) - l.Descuento).ToArray();
        var reparto = RepartirDescuento(descuentoGeneral, netos);
        return netos.Sum() - reparto.Sum();
    }

    /// <summary>Lo que el cliente pagó al momento de la venta (en crédito, la cuota inicial).</summary>
    public decimal CuotaInicial => _pagos.Sum(p => p.Valor);

    private static Venta Registrar(
        TipoVenta tipo, Guid tenantId, Guid sucursalId, string numero, Guid? clienteId, Guid vendedorId, Guid sesionCajaId,
        IReadOnlyList<LineaVentaNueva> lineas, decimal descuentoGeneral, IReadOnlyList<PagoNuevo> pagos,
        decimal? topeFacturaElectronica, string? notas, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(pagos);
        if (tenantId == Guid.Empty || sucursalId == Guid.Empty || vendedorId == Guid.Empty || sesionCajaId == Guid.Empty)
            throw new DomainException("La venta necesita empresa, sucursal, vendedor y caja.");
        if (lineas.Count == 0) throw new DomainException("La venta necesita al menos un producto.");
        if (lineas.Count > MaxLineas) throw new DomainException($"Una venta admite máximo {MaxLineas} líneas.");

        var venta = new Venta
        {
            TenantId = tenantId,
            SucursalId = sucursalId,
            Numero = Texto.Obligatorio(numero, 20, "El número de la venta"),
            Fecha = ahora,
            Tipo = tipo,
            ClienteId = clienteId,
            VendedorId = vendedorId,
            SesionCajaId = sesionCajaId,
            Estado = EstadoVenta.Registrada,
            EstadoFacturacion = EstadoFacturacion.PorFacturar,
            Notas = Texto.Opcional(notas, MaxNotas, "Las notas"),
        };

        var brutos = lineas.Select(l => ValidarLinea(l)).ToArray();
        var netos = brutos.Select((bruto, i) => bruto - lineas[i].Descuento).ToArray();
        var reparto = RepartirDescuento(descuentoGeneral, netos);

        for (var i = 0; i < lineas.Count; i++)
            venta._lineas.Add(new VentaDetalle(venta, lineas[i], brutos[i], lineas[i].Descuento + reparto[i]));

        venta.Subtotal = brutos.Sum();
        venta.DescuentoTotal = venta._lineas.Sum(l => l.Descuento);
        venta.Total = venta.Subtotal - venta.DescuentoTotal;
        venta.CostoTotal = venta._lineas.Sum(l => Redondear(l.Cantidad * l.CostoUnitario));
        venta.RequiereFacturaElectronica = topeFacturaElectronica is { } tope && venta.Total >= tope;

        foreach (var pago in pagos) venta._pagos.Add(new VentaPago(venta, pago));
        return venta;
    }

    /// <summary>RF-VEN-12: con motivo. El stock y la caja los revierte el caso de uso.</summary>
    public void Anular(string? motivo, Guid usuarioId, DateTimeOffset ahora)
    {
        if (Estado == EstadoVenta.Anulada) throw new DomainException("La venta ya está anulada.");
        MotivoAnulacion = Texto.Obligatorio(motivo, MaxMotivo, "El motivo de la anulación");
        Estado = EstadoVenta.Anulada;
        AnuladaPor = usuarioId;
        AnuladaEn = ahora;
    }

    /// <summary>RF-VEN-11: número de la factura que el negocio emitió a mano (se puede corregir).</summary>
    public void MarcarFacturada(string? numeroFactura, Guid usuarioId, DateTimeOffset ahora)
    {
        if (Estado == EstadoVenta.Anulada) throw new DomainException("Una venta anulada no se factura.");
        NumeroFacturaExterna = Texto.Obligatorio(numeroFactura, MaxNumeroFactura, "El número de la factura");
        EstadoFacturacion = EstadoFacturacion.Facturada;
        FacturadaPor = usuarioId;
        FacturadaEn = ahora;
    }

    /// <summary>Valida la línea y devuelve su valor bruto (cantidad × precio).</summary>
    private static decimal ValidarLinea(LineaVentaNueva linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        if (linea.Cantidad <= 0) throw new DomainException($"La cantidad de '{linea.Referencia}' debe ser mayor que cero.");
        if (decimal.Round(linea.Cantidad, 3) != linea.Cantidad)
            throw new DomainException($"La cantidad de '{linea.Referencia}' admite máximo 3 decimales.");
        ValidarPesos(linea.PrecioUnitario, $"El precio de '{linea.Referencia}'");
        ValidarPesos(linea.CostoUnitario, $"El costo de '{linea.Referencia}'");
        ValidarPesos(linea.Descuento, $"El descuento de '{linea.Referencia}'");

        var bruto = Redondear(linea.Cantidad * linea.PrecioUnitario);
        if (linea.Descuento > bruto)
            throw new DomainException($"El descuento de '{linea.Referencia}' supera el valor de la línea.");
        return bruto;
    }

    /// <summary>
    /// Reparte el descuento general en proporción al valor de cada línea. Lo que sobra por el
    /// redondeo va a la línea de mayor valor, así la suma da exacta.
    /// </summary>
    private static decimal[] RepartirDescuento(decimal descuento, decimal[] netos)
    {
        ValidarPesos(descuento, "El descuento general");
        var reparto = new decimal[netos.Length];
        var totalNeto = netos.Sum();
        if (descuento == 0) return reparto;
        if (descuento > totalNeto) throw new DomainException("El descuento general supera el valor de la venta.");

        for (var i = 0; i < netos.Length; i++)
            reparto[i] = Redondear(descuento * netos[i] / totalNeto);

        var mayor = Array.IndexOf(netos, netos.Max());
        reparto[mayor] += descuento - reparto.Sum();
        return reparto;
    }

    private static void ValidarPesos(decimal valor, string campo)
    {
        if (valor < 0) throw new DomainException($"{campo} no puede ser negativo.");
        if (decimal.Round(valor, 2) != valor) throw new DomainException($"{campo} admite máximo 2 decimales.");
    }

    internal static decimal Redondear(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero);
}

/// <summary>Producto vendido, con la copia de sus datos del momento (RN-05).</summary>
public sealed class VentaDetalle : Entity, ITenantEntity
{
    public Guid TenantId { get; private set; }
    public Guid VentaId { get; private set; }
    public Guid ProductoId { get; private set; }
    public string Referencia { get; private set; } = null!;
    public string Descripcion { get; private set; } = null!;
    public decimal Cantidad { get; private set; }
    public decimal PrecioUnitario { get; private set; }

    /// <summary>Descuento de la línea en pesos, incluida su parte del descuento general.</summary>
    public decimal Descuento { get; private set; }
    public decimal CostoUnitario { get; private set; }

    /// <summary>Cantidad × precio − descuento.</summary>
    public decimal Subtotal { get; private set; }

    private VentaDetalle() { }

    internal VentaDetalle(Venta venta, LineaVentaNueva linea, decimal bruto, decimal descuento)
    {
        TenantId = venta.TenantId;
        VentaId = venta.Id;
        ProductoId = linea.ProductoId;
        Referencia = Texto.Obligatorio(linea.Referencia, 60, "La referencia");
        var descripcion = string.IsNullOrWhiteSpace(linea.Descripcion) ? Referencia : linea.Descripcion.Trim();
        Descripcion = descripcion.Length > 200 ? descripcion[..200] : descripcion;
        Cantidad = linea.Cantidad;
        PrecioUnitario = linea.PrecioUnitario;
        Descuento = descuento;
        CostoUnitario = linea.CostoUnitario;
        Subtotal = bruto - descuento;
    }
}

/// <summary>Cómo pagó el cliente (RN-06: puede ser mixto, ej. parte en efectivo y parte por Nequi).</summary>
public sealed class VentaPago : Entity, ITenantEntity
{
    public const int MaxReferencia = 60;

    public Guid TenantId { get; private set; }
    public Guid VentaId { get; private set; }
    public MetodoPago MetodoPago { get; private set; }
    public decimal Valor { get; private set; }

    /// <summary>N.º de la transferencia o del voucher, si lo hay.</summary>
    public string? Referencia { get; private set; }

    private VentaPago() { }

    internal VentaPago(Venta venta, PagoNuevo pago)
    {
        ArgumentNullException.ThrowIfNull(pago);
        if (!Enum.IsDefined(pago.MetodoPago)) throw new DomainException("El método de pago no es válido.");
        if (pago.Valor <= 0) throw new DomainException("Cada pago debe ser mayor que cero.");
        if (decimal.Round(pago.Valor, 2) != pago.Valor) throw new DomainException("El valor del pago admite máximo 2 decimales.");

        TenantId = venta.TenantId;
        VentaId = venta.Id;
        MetodoPago = pago.MetodoPago;
        Valor = pago.Valor;
        Referencia = Texto.Opcional(pago.Referencia, MaxReferencia, "La referencia del pago");
    }
}
