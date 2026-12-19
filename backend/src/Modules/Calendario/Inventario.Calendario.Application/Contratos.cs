using Inventario.Calendario.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Calendario.Application;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface ICalendarioDbContext
{
    DbSet<Obligacion> Obligaciones { get; }
    DbSet<ObligacionPago> Ocurrencias { get; }

    IQueryable<ProveedorRef> Proveedores { get; }
    IQueryable<CategoriaGastoRef> CategoriasGasto { get; }
    IQueryable<EmpresaRef> Empresas { get; }

    /// <summary>Bloquea la obligación: dos pagos simultáneos de la misma ocurrencia no crean dos gastos.</summary>
    Task BloquearObligacionAsync(Guid obligacionId, CancellationToken ct);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Una factura de proveedor confirmada que se agenda para pagar (RF-COM-07).</summary>
public sealed record ObligacionDeRecepcion(
    Guid RecepcionId, Guid ProveedorId, Guid SucursalId, decimal Total, DateOnly FechaVencimiento, string Nombre);

/// <summary>Lo que otros módulos usan para agendar pagos. Debe llamarse dentro de su transacción.</summary>
public interface IRegistroObligaciones
{
    /// <summary>RF-COM-07: obligación única por el total de la factura, en la categoría "Compras a proveedores".</summary>
    Task<Result<Guid>> CrearDeRecepcionAsync(ObligacionDeRecepcion recepcion, CancellationToken ct);
}

public sealed record ObligacionDto(
    Guid Id,
    string Nombre,
    string? Descripcion,
    Guid CategoriaGastoId,
    string CategoriaNombre,
    Guid? ProveedorId,
    string? ProveedorNombre,
    Guid? SucursalId,
    Guid? RecepcionId,
    decimal MontoEstimado,
    TipoObligacion Tipo,
    FrecuenciaObligacion? Frecuencia,
    int? DiaVencimiento,
    DateOnly FechaInicio,
    DateOnly? FechaFin,
    int DiasAviso,
    bool NotificarWhatsapp,
    bool Activa,
    DateOnly? ProximoVencimiento,
    DateTimeOffset CreadoEn);

/// <param name="FechaOriginal">La fecha que da la regla: con ella se ajusta, paga u omite la ocurrencia.</param>
/// <param name="Ajustada">true si se cambió el monto o la fecha solo de esta ocurrencia.</param>
/// <param name="DiasParaVencer">Negativo = días de atraso.</param>
public sealed record OcurrenciaDto(
    Guid ObligacionId,
    string Nombre,
    string CategoriaNombre,
    string? ProveedorNombre,
    DateOnly FechaOriginal,
    DateOnly FechaVencimiento,
    decimal Monto,
    EstadoOcurrencia Estado,
    bool Ajustada,
    DateOnly? PagadoEn,
    decimal? MontoPagado,
    Guid? GastoId,
    int DiasParaVencer);

/// <summary>RF-CAL-02: lo que vence en un rango (un mes del calendario) y sus totales.</summary>
public sealed record CalendarioDto(
    DateOnly Desde, DateOnly Hasta, decimal TotalPendiente, decimal TotalVencido, decimal TotalPagado, List<OcurrenciaDto> Ocurrencias);

public static class CalendarioErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("calendario.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError SinUsuario =
        AppError.Unauthorized("calendario.sin_usuario", "No se pudo identificar al usuario de la sesión.");

    public static readonly AppError ObligacionNoEncontrada =
        AppError.NotFound("obligacion.no_encontrada", "La obligación no existe.");

    public static readonly AppError OcurrenciaNoEncontrada =
        AppError.NotFound("obligacion.ocurrencia_no_encontrada", "La obligación no tiene un vencimiento en esa fecha.");

    public static readonly AppError CategoriaInvalida =
        AppError.Validation("obligacion.categoria", "La categoría de gasto no existe o está inactiva.");

    public static readonly AppError ProveedorNoEncontrado =
        AppError.NotFound("proveedor.no_encontrado", "El proveedor no existe.");

    public static readonly AppError RangoInvalido =
        AppError.Validation("calendario.rango", "El rango debe tener la fecha inicial antes de la final y máximo 400 días.");

    public static AppError Estado(Exception ex) => AppError.Conflict("obligacion.estado", ex.Message);

    public static AppError Datos(Exception ex) => AppError.Validation("obligacion.datos", ex.Message);
}
