using Inventario.SharedKernel.Domain;

namespace Inventario.Compras.Domain;

/// <summary>Cómo se cargó: a mano o leyendo la factura PDF del proveedor (RF-COM-08, pendiente de P-08).</summary>
public enum OrigenRecepcion
{
    Manual,
    FacturaPdf,
}

/// <summary>RN-27: en revisión no afecta nada; solo al confirmar cambia stock, costos y precios.</summary>
public enum EstadoRecepcion
{
    EnRevision,
    Confirmada,
    Descartada,
}

/// <param name="ProductoId">Null solo si la línea viene de una factura y no se reconoció (RF-COM-11).</param>
/// <param name="Incluida">false = la línea no llegó (se desmarca en la revisión).</param>
/// <param name="PrecioVentaNuevo">Precio que valida el empleado (RF-COM-10); null = se deja el vigente.</param>
public sealed record LineaRecepcionNueva(
    Guid? ProductoId,
    Guid? OrdenCompraDetalleId,
    string? ReferenciaProveedor,
    string? DescripcionFactura,
    decimal Cantidad,
    decimal CostoUnitario,
    bool Incluida,
    decimal? PrecioVentaAnterior,
    decimal? PrecioVentaNuevo);

public sealed record DatosRecepcion(string? NumeroFacturaProveedor, DateOnly? FechaFactura, string? Notas);

/// <summary>
/// RF-COM-06: entrada de mercancía de un proveedor, con o sin orden de compra, total o parcial.
/// Queda en revisión hasta que el empleado la confirma (RN-27). La fecha es el día en que llegó la
/// mercancía: desde ella se cuentan los días de crédito del proveedor (RN-30).
/// </summary>
public sealed class Recepcion : Entity, ITenantEntity, IAuditable
{
    /// <summary>RF-AUD-01: solo los cambios de estado (no cada abono ni cada edición en revisión).</summary>
    bool IAuditable.DebeAuditar(CambioAuditado cambio, IReadOnlyCollection<string> propiedadesModificadas) =>
        cambio == CambioAuditado.Modificado && propiedadesModificadas.Contains(nameof(Estado));


    public const int MaxLineas = 500;
    public const int MaxNumeroFactura = 40;
    public const int MaxNotas = 300;

    private readonly List<RecepcionDetalle> _lineas = [];

    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid ProveedorId { get; private set; }
    public Guid? OrdenCompraId { get; private set; }
    public OrigenRecepcion Origen { get; private set; }
    public EstadoRecepcion Estado { get; private set; }
    public DateOnly Fecha { get; private set; }
    public string? NumeroFacturaProveedor { get; private set; }
    public DateOnly? FechaFactura { get; private set; }

    /// <summary>Σ cantidad × costo de las líneas incluidas.</summary>
    public decimal Total { get; private set; }

    /// <summary>Copia de los días de crédito del proveedor al confirmar.</summary>
    public int? DiasCredito { get; private set; }

    /// <summary>RN-30: fecha + días de crédito. Con ella el calendario agenda el pago (RF-COM-07).</summary>
    public DateOnly? FechaVencimientoPago { get; private set; }
    public Guid RecibidoPor { get; private set; }
    public Guid? ConfirmadoPor { get; private set; }
    public DateTimeOffset? ConfirmadoEn { get; private set; }
    public DateTimeOffset? DescartadaEn { get; private set; }
    public string? Notas { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    public IReadOnlyList<RecepcionDetalle> Lineas => _lineas.AsReadOnly();
    public IEnumerable<RecepcionDetalle> LineasIncluidas => _lineas.Where(l => l.Incluida);

    private Recepcion() { }

    public static Recepcion Crear(
        Guid tenantId, Guid sucursalId, Guid proveedorId, Guid? ordenCompraId, DateOnly fecha, DatosRecepcion datos,
        IReadOnlyList<LineaRecepcionNueva> lineas, Guid usuarioId, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty || sucursalId == Guid.Empty || proveedorId == Guid.Empty || usuarioId == Guid.Empty)
            throw new DomainException("La recepción necesita empresa, sucursal, proveedor y usuario.");

        var recepcion = new Recepcion
        {
            TenantId = tenantId,
            SucursalId = sucursalId,
            ProveedorId = proveedorId,
            OrdenCompraId = ordenCompraId,
            Origen = OrigenRecepcion.Manual,
            Estado = EstadoRecepcion.EnRevision,
            Fecha = fecha,
            RecibidoPor = usuarioId,
            CreadoEn = ahora,
        };
        recepcion.Revisar(datos, lineas, ahora);
        recepcion.ActualizadoEn = null;
        return recepcion;
    }

    /// <summary>RF-COM-10: en la revisión se corrigen datos de la factura, cantidades, costos y precios.</summary>
    public void Revisar(DatosRecepcion datos, IReadOnlyList<LineaRecepcionNueva> lineas, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(lineas);
        ValidarEnRevision();
        if (lineas.Count == 0) throw new DomainException("La recepción necesita al menos una línea.");
        if (lineas.Count > MaxLineas) throw new DomainException($"Una recepción admite máximo {MaxLineas} líneas.");

        NumeroFacturaProveedor = Texto.Codigo(datos.NumeroFacturaProveedor, MaxNumeroFactura, "El número de la factura");
        FechaFactura = datos.FechaFactura;
        Notas = Texto.Opcional(datos.Notas, MaxNotas, "Las notas");

        _lineas.Clear();
        for (var i = 0; i < lineas.Count; i++) _lineas.Add(new RecepcionDetalle(this, i + 1, lineas[i]));
        Total = CalcularTotal();
        ActualizadoEn = ahora;
    }

    /// <summary>
    /// RN-27: el empleado oprime Guardar. Toda línea incluida debe tener producto; desde aquí el
    /// caso de uso suma el stock y actualiza costos y precios.
    /// </summary>
    public void Confirmar(int diasCredito, Guid usuarioId, DateTimeOffset ahora)
    {
        ValidarEnRevision();
        if (!LineasIncluidas.Any()) throw new DomainException("Marque al menos una línea que haya llegado.");
        if (LineasIncluidas.Any(l => l.ProductoId is null))
            throw new DomainException("Hay líneas sin producto: asócielas a un producto o desmárquelas.");
        if (diasCredito is < 0 or > 365) throw new DomainException("Los días de crédito deben estar entre 0 y 365.");

        Total = CalcularTotal();
        DiasCredito = diasCredito;
        FechaVencimientoPago = Fecha.AddDays(diasCredito);
        Estado = EstadoRecepcion.Confirmada;
        ConfirmadoPor = usuarioId;
        ConfirmadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>RN-27: descartarla no deja ningún efecto.</summary>
    public void Descartar(DateTimeOffset ahora)
    {
        ValidarEnRevision();
        Estado = EstadoRecepcion.Descartada;
        DescartadaEn = ahora;
        ActualizadoEn = ahora;
    }

    private decimal CalcularTotal() => LineasIncluidas.Sum(l => l.Subtotal);

    private void ValidarEnRevision()
    {
        if (Estado != EstadoRecepcion.EnRevision) throw new DomainException("La recepción ya fue confirmada o descartada.");
    }
}

/// <summary>Línea de la recepción: lo que llegó y lo que el empleado revisó (producto, precio).</summary>
public sealed class RecepcionDetalle : Entity, ITenantEntity
{
    public const int MaxDescripcion = 300;

    public Guid TenantId { get; private set; }
    public Guid RecepcionId { get; private set; }
    public Guid? OrdenCompraDetalleId { get; private set; }
    public Guid? ProductoId { get; private set; }
    public int Linea { get; private set; }
    public string? ReferenciaProveedor { get; private set; }
    public string? DescripcionFactura { get; private set; }
    public bool Incluida { get; private set; }
    public decimal Cantidad { get; private set; }
    public decimal CostoUnitario { get; private set; }

    /// <summary>Precio de venta vigente cuando se cargó la línea (para comparar en la revisión).</summary>
    public decimal? PrecioVentaAnterior { get; private set; }
    public decimal? PrecioVentaNuevo { get; private set; }

    public decimal Subtotal => decimal.Round(Cantidad * CostoUnitario, 2, MidpointRounding.AwayFromZero);

    private RecepcionDetalle() { }

    internal RecepcionDetalle(Recepcion recepcion, int numero, LineaRecepcionNueva linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        Cantidades.Validar(linea.Cantidad, $"La cantidad de la línea {numero}");
        Cantidades.ValidarPesos(linea.CostoUnitario, $"El costo de la línea {numero}");
        if (linea.PrecioVentaNuevo is { } precio)
        {
            if (precio <= 0) throw new DomainException($"El precio de venta de la línea {numero} debe ser mayor que cero.");
            Cantidades.ValidarPesos(precio, $"El precio de venta de la línea {numero}");
        }
        if (linea.ProductoId is null && linea.ReferenciaProveedor is null && linea.DescripcionFactura is null)
            throw new DomainException($"La línea {numero} necesita un producto.");

        TenantId = recepcion.TenantId;
        RecepcionId = recepcion.Id;
        Linea = numero;
        ProductoId = linea.ProductoId;
        OrdenCompraDetalleId = linea.OrdenCompraDetalleId;
        ReferenciaProveedor = Texto.Codigo(linea.ReferenciaProveedor, OrdenCompraDetalle.MaxReferencia, "La referencia del proveedor");
        DescripcionFactura = Texto.Opcional(linea.DescripcionFactura, MaxDescripcion, "La descripción");
        Incluida = linea.Incluida;
        Cantidad = linea.Cantidad;
        CostoUnitario = linea.CostoUnitario;
        PrecioVentaAnterior = linea.PrecioVentaAnterior;
        PrecioVentaNuevo = linea.PrecioVentaNuevo;
    }
}
