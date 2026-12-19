using Inventario.SharedKernel.Domain;

namespace Inventario.Ventas.Domain;

/// <summary>Se guardan pendiente, aprobada, rechazada y cancelada; "vencida" se calcula con la hora.</summary>
public enum EstadoSolicitudCredito
{
    Pendiente,
    Aprobada,
    Rechazada,
    Vencida,
    Cancelada,
}

/// <summary>Producto del carrito con el precio y el descuento que se le ofrecieron al cliente.</summary>
public sealed record LineaCarrito(
    Guid ProductoId, string Referencia, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal Descuento);

public sealed record PagoCarrito(MetodoPago MetodoPago, decimal Valor, string? Referencia);

/// <summary>Lo que se le vendería al cliente si el Dueño aprueba (se guarda como jsonb).</summary>
public sealed record CarritoSolicitud(List<LineaCarrito> Lineas, decimal DescuentoGeneral, List<PagoCarrito> Pagos, string? Notas);

/// <summary>
/// RF-CAR-15 / 16 / 20: primer crédito de un cliente sin crédito habilitado. Guarda el carrito y el
/// plan; el stock y la caja no se tocan hasta que el Dueño aprueba. Al aprobar se registra la venta
/// (1 a 1). Vence a las N horas de la política si nadie la resuelve.
/// </summary>
public sealed class SolicitudCredito : Entity, ITenantEntity
{
    public const int MaxMotivo = 200;

    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid ClienteId { get; private set; }
    public Guid SolicitadoPor { get; private set; }
    public CarritoSolicitud Carrito { get; private set; } = null!;
    public decimal Total { get; private set; }
    public decimal CuotaInicial { get; private set; }
    public int NumeroCuotas { get; private set; }
    public FrecuenciaCuotas Frecuencia { get; private set; }
    public DateOnly FechaPrimerVencimiento { get; private set; }
    public EstadoSolicitudCredito Estado { get; private set; }
    public Guid? ResueltoPor { get; private set; }
    public DateTimeOffset? ResueltoEn { get; private set; }
    public string? MotivoRechazo { get; private set; }
    public Guid? VentaId { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset ExpiraEn { get; private set; }

    private SolicitudCredito() { }

    public static SolicitudCredito Crear(
        Guid tenantId, Guid sucursalId, Guid clienteId, Guid solicitadoPor, CarritoSolicitud carrito, decimal total,
        int numeroCuotas, FrecuenciaCuotas frecuencia, DateOnly fechaPrimerVencimiento, int horasValidez, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(carrito);
        if (tenantId == Guid.Empty || sucursalId == Guid.Empty || clienteId == Guid.Empty || solicitadoPor == Guid.Empty)
            throw new DomainException("La solicitud necesita empresa, sucursal, cliente y vendedor.");
        if (carrito.Lineas.Count == 0) throw new DomainException("La solicitud necesita al menos un producto.");
        if (!Enum.IsDefined(frecuencia)) throw new DomainException("La frecuencia de las cuotas no es válida.");
        if (horasValidez < 1) throw new DomainException("La solicitud debe tener al menos una hora de validez.");

        var cuotaInicial = carrito.Pagos.Sum(p => p.Valor);
        if (cuotaInicial < 0 || cuotaInicial >= total)
            throw new DomainException($"La cuota inicial ({cuotaInicial:N2}) debe ser menor que el total ({total:N2}).");

        return new SolicitudCredito
        {
            TenantId = tenantId,
            SucursalId = sucursalId,
            ClienteId = clienteId,
            SolicitadoPor = solicitadoPor,
            Carrito = carrito,
            Total = total,
            CuotaInicial = cuotaInicial,
            NumeroCuotas = numeroCuotas,
            Frecuencia = frecuencia,
            FechaPrimerVencimiento = fechaPrimerVencimiento,
            Estado = EstadoSolicitudCredito.Pendiente,
            CreadoEn = ahora,
            ExpiraEn = ahora.AddHours(horasValidez),
        };
    }

    /// <summary>Estado a una hora dada: una pendiente que pasó su plazo está vencida (RF-CAR-20).</summary>
    public EstadoSolicitudCredito EstadoEn(DateTimeOffset ahora) =>
        Estado == EstadoSolicitudCredito.Pendiente && ExpiraEn <= ahora ? EstadoSolicitudCredito.Vencida : Estado;

    public void Aprobar(Guid usuarioId, Guid ventaId, DateTimeOffset ahora)
    {
        ValidarPendiente(ahora);
        Estado = EstadoSolicitudCredito.Aprobada;
        VentaId = ventaId;
        Resolver(usuarioId, ahora);
    }

    public void Rechazar(string? motivo, Guid usuarioId, DateTimeOffset ahora)
    {
        ValidarPendiente(ahora);
        MotivoRechazo = Texto.Obligatorio(motivo, MaxMotivo, "El motivo del rechazo");
        Estado = EstadoSolicitudCredito.Rechazada;
        Resolver(usuarioId, ahora);
    }

    /// <summary>El vendedor la retira (por ejemplo, el cliente ya no quiere el crédito).</summary>
    public void Cancelar(Guid usuarioId, DateTimeOffset ahora)
    {
        ValidarPendiente(ahora);
        Estado = EstadoSolicitudCredito.Cancelada;
        Resolver(usuarioId, ahora);
    }

    /// <summary>Deja guardado que venció (para liberar al cliente y pedir una nueva).</summary>
    public void MarcarVencida(DateTimeOffset ahora)
    {
        if (EstadoEn(ahora) != EstadoSolicitudCredito.Vencida || Estado != EstadoSolicitudCredito.Pendiente) return;
        Estado = EstadoSolicitudCredito.Vencida;
    }

    private void ValidarPendiente(DateTimeOffset ahora)
    {
        switch (EstadoEn(ahora))
        {
            case EstadoSolicitudCredito.Pendiente: return;
            case EstadoSolicitudCredito.Vencida: throw new DomainException("La solicitud venció sin respuesta: el vendedor debe crear una nueva.");
            default: throw new DomainException("La solicitud ya fue resuelta.");
        }
    }

    private void Resolver(Guid usuarioId, DateTimeOffset ahora)
    {
        ResueltoPor = usuarioId;
        ResueltoEn = ahora;
    }
}
