using Inventario.SharedKernel.Domain;

namespace Inventario.Ventas.Domain;

/// <summary>Una línea de la venta que se devuelve y cuánto se devuelve.</summary>
public sealed record LineaDevolucion(VentaDetalle Linea, decimal Cantidad);

/// <summary>Lo que ya se había devuelto de una línea en devoluciones anteriores.</summary>
public sealed record YaDevuelto(decimal Cantidad, decimal Valor);

/// <summary>
/// RF-VEN-13: devolución parcial o total de productos de una venta, con o sin reingreso al stock. El
/// valor de cada línea sale de su subtotal (con su descuento) en proporción a la cantidad; al devolver
/// lo último de una línea se toma exactamente lo que falta, sin diferencias de redondeo. En contado se
/// reembolsa por la caja; a crédito baja el saldo (y solo se reembolsa lo que el cliente pagó de más).
/// </summary>
public sealed class Devolucion : Entity, ITenantEntity, IAuditable
{
    public const int MaxMotivo = 200;

    private readonly List<DevolucionDetalle> _detalles = [];

    public Guid TenantId { get; private set; }
    public Guid VentaId { get; private set; }
    public string Numero { get; private set; } = null!;
    public DateTimeOffset Fecha { get; private set; }
    public string Motivo { get; private set; } = null!;
    public decimal Total { get; private set; }

    /// <summary>Costo de lo que volvió al stock (0 si no se reintegra: el producto se perdió).</summary>
    public decimal CostoDevuelto { get; private set; }
    public bool ReintegraStock { get; private set; }

    /// <summary>Parte del total que bajó el saldo del crédito (ventas a crédito).</summary>
    public decimal AplicadoCredito { get; private set; }

    /// <summary>Dinero que salió de la caja para el cliente.</summary>
    public decimal Reembolsado { get; private set; }
    public MetodoPago? MetodoReembolso { get; private set; }
    public Guid? SesionCajaId { get; private set; }
    public Guid UsuarioId { get; private set; }

    public IReadOnlyList<DevolucionDetalle> Detalles => _detalles.AsReadOnly();

    private Devolucion() { }

    public static Devolucion Crear(
        Venta venta, string numero, string? motivo, bool reintegraStock, IReadOnlyList<LineaDevolucion> lineas,
        IReadOnlyDictionary<Guid, YaDevuelto> yaDevuelto, Guid usuarioId, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(venta);
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(yaDevuelto);
        if (venta.Estado == EstadoVenta.Anulada) throw new DomainException("La venta está anulada: no tiene devoluciones.");
        if (lineas.Count == 0) throw new DomainException("Indique qué productos se devuelven.");
        if (lineas.GroupBy(l => l.Linea.Id).Any(g => g.Count() > 1)) throw new DomainException("Una línea de la venta aparece dos veces.");

        var devolucion = new Devolucion
        {
            TenantId = venta.TenantId,
            VentaId = venta.Id,
            Numero = numero,
            Fecha = ahora,
            Motivo = Texto.Obligatorio(motivo, MaxMotivo, "El motivo de la devolución"),
            ReintegraStock = reintegraStock,
            UsuarioId = usuarioId,
        };
        foreach (var (linea, cantidad) in lineas)
        {
            if (linea.VentaId != venta.Id) throw new DomainException("La línea no es de esta venta.");
            if (cantidad <= 0 || decimal.Round(cantidad, 3) != cantidad)
                throw new DomainException($"{linea.Referencia}: la cantidad debe ser mayor que cero (máximo 3 decimales).");
            var previo = yaDevuelto.GetValueOrDefault(linea.Id) ?? new YaDevuelto(0, 0);
            var disponible = linea.Cantidad - previo.Cantidad;
            if (cantidad > disponible)
                throw new DomainException($"{linea.Referencia}: se vendieron {linea.Cantidad:0.###} y quedan {disponible:0.###} por devolver.");

            var valor = cantidad == disponible
                ? linea.Subtotal - previo.Valor
                : decimal.Round(linea.Subtotal / linea.Cantidad * cantidad, 2, MidpointRounding.AwayFromZero);
            devolucion._detalles.Add(new DevolucionDetalle(devolucion, linea, cantidad, valor));
        }
        devolucion.Total = devolucion._detalles.Sum(d => d.Valor);
        devolucion.CostoDevuelto = reintegraStock ? devolucion._detalles.Sum(d => decimal.Round(d.Cantidad * d.CostoUnitario, 2)) : 0;
        return devolucion;
    }

    /// <summary>Cómo se le devolvió al cliente: bajando el crédito, con dinero de la caja o ambos.</summary>
    public void Liquidar(decimal aplicadoCredito, MetodoPago? metodoReembolso, Guid? sesionCajaId)
    {
        if (aplicadoCredito < 0 || aplicadoCredito > Total) throw new DomainException("El valor aplicado al crédito no es válido.");
        AplicadoCredito = aplicadoCredito;
        Reembolsado = Total - aplicadoCredito;
        MetodoReembolso = Reembolsado > 0 ? metodoReembolso : null;
        SesionCajaId = Reembolsado > 0 ? sesionCajaId : null;
    }
}

public sealed class DevolucionDetalle : Entity, ITenantEntity
{
    public Guid TenantId { get; private set; }
    public Guid DevolucionId { get; private set; }
    public Guid VentaDetalleId { get; private set; }
    public Guid ProductoId { get; private set; }
    public decimal Cantidad { get; private set; }
    public decimal Valor { get; private set; }
    public decimal CostoUnitario { get; private set; }

    private DevolucionDetalle() { }

    internal DevolucionDetalle(Devolucion devolucion, VentaDetalle linea, decimal cantidad, decimal valor)
    {
        TenantId = devolucion.TenantId;
        DevolucionId = devolucion.Id;
        VentaDetalleId = linea.Id;
        ProductoId = linea.ProductoId;
        Cantidad = cantidad;
        Valor = valor;
        CostoUnitario = linea.CostoUnitario;
    }
}
