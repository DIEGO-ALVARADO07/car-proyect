using Inventario.Caja.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Caja.Application;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface ICajaDbContext
{
    DbSet<CajaRegistradora> Cajas { get; }
    DbSet<SesionCaja> Sesiones { get; }
    DbSet<MovimientoCaja> Movimientos { get; }
    DbSet<CategoriaGasto> CategoriasGasto { get; }
    DbSet<Gasto> Gastos { get; }

    /// <summary>Empresas (tenants), solo para leer la zona horaria.</summary>
    IQueryable<EmpresaRef> Empresas { get; }

    /// <summary>Usuarios de Plataforma, solo para leer.</summary>
    IQueryable<UsuarioRef> Usuarios { get; }

    /// <summary>Sucursales de Plataforma, solo para leer.</summary>
    IQueryable<SucursalRef> Sucursales { get; }
    IQueryable<UsuarioSucursalRef> SucursalesDeUsuario { get; }

    /// <summary>
    /// Bloquea la fila de la sesión hasta el final de la transacción: así una venta no entra en
    /// una caja que se está cerrando y el arqueo ve todos los movimientos.
    /// </summary>
    Task BloquearSesionAsync(Guid sesionId, CancellationToken ct);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Sesión de caja abierta que otro módulo (ventas, cartera) necesita conocer.</summary>
public sealed record SesionAbiertaDto(Guid Id, Guid CajaId, Guid SucursalId, Guid UsuarioId);

/// <summary>Un movimiento que otro caso de uso pide registrar en el libro de caja.</summary>
/// <param name="Valor">Con signo: + entra, − sale (según el tipo).</param>
public sealed record SolicitudMovimientoCaja(
    TipoMovimientoCaja Tipo,
    MetodoPago MetodoPago,
    decimal Valor,
    string? DocumentoTipo = null,
    Guid? DocumentoId = null,
    string? Descripcion = null);

/// <summary>
/// RF-CAJ-02: lo que los demás módulos usan para registrar dinero en la caja (ventas de contado,
/// anulaciones, abonos, gastos). Debe llamarse dentro de la transacción del caso de uso.
/// </summary>
public interface IRegistroCaja
{
    /// <summary>La sesión abierta del usuario de la petición, o null si no tiene caja abierta.</summary>
    Task<SesionAbiertaDto?> SesionAbiertaDelUsuarioAsync(CancellationToken ct);

    /// <summary>La sesión abierta de otro usuario (ej. el vendedor de una solicitud aprobada), o null.</summary>
    Task<SesionAbiertaDto?> SesionAbiertaDeUsuarioAsync(Guid usuarioId, CancellationToken ct);

    /// <summary>La sesión indicada si sigue abierta, o null.</summary>
    Task<SesionAbiertaDto?> SesionAbiertaAsync(Guid sesionId, CancellationToken ct);

    /// <summary>Bloquea la sesión, verifica que siga abierta y registra los movimientos.</summary>
    Task<Result> RegistrarAsync(Guid sesionId, IReadOnlyList<SolicitudMovimientoCaja> solicitudes, CancellationToken ct);
}

public sealed record MovimientoCajaDto(
    Guid Id,
    TipoMovimientoCaja Tipo,
    MetodoPago MetodoPago,
    decimal Valor,
    string? DocumentoTipo,
    Guid? DocumentoId,
    string? Descripcion,
    Guid UsuarioId,
    DateTimeOffset Fecha);

/// <summary>Totales de la sesión por método de pago: lo que entró, lo que salió y el neto.</summary>
public sealed record TotalMetodoDto(MetodoPago MetodoPago, decimal Entradas, decimal Salidas, decimal Neto);

public sealed record TotalTipoDto(TipoMovimientoCaja Tipo, decimal Total);

public sealed record SesionCajaDto(
    Guid Id,
    Guid CajaId,
    string CajaNombre,
    Guid SucursalId,
    Guid UsuarioId,
    string UsuarioNombre,
    EstadoSesionCaja Estado,
    DateTimeOffset AbiertaEn,
    decimal MontoApertura,
    decimal EfectivoEsperado,
    DateTimeOffset? CerradaEn,
    decimal? EfectivoContado,
    decimal? Diferencia,
    string? Justificacion,
    List<TotalMetodoDto> PorMetodo,
    List<TotalTipoDto> PorTipo,
    List<MovimientoCajaDto> Movimientos);

public sealed record SesionCajaResumenDto(
    Guid Id,
    string CajaNombre,
    Guid SucursalId,
    Guid UsuarioId,
    string UsuarioNombre,
    EstadoSesionCaja Estado,
    DateTimeOffset AbiertaEn,
    decimal MontoApertura,
    decimal EfectivoEsperado,
    DateTimeOffset? CerradaEn,
    decimal? EfectivoContado,
    decimal? Diferencia);

/// <summary>Errores del módulo; públicos porque también los usan otros módulos.</summary>
public static class CajaErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("caja.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError SinUsuario =
        AppError.Unauthorized("caja.sin_usuario", "No se pudo identificar al usuario de la sesión.");

    public static readonly AppError SinSesion =
        AppError.Conflict("caja.sin_sesion", "No tienes una caja abierta: ábrela con el monto inicial para continuar.");

    public static readonly AppError SesionNoEncontrada =
        AppError.NotFound("caja.sesion_no_encontrada", "La sesión de caja no existe.");

    public static readonly AppError SesionCerrada =
        AppError.Conflict("caja.sesion_cerrada", "La sesión de caja ya está cerrada.");

    public static readonly AppError SucursalNoEncontrada =
        AppError.NotFound("sucursal.no_encontrada", "La sucursal no existe o está inactiva.");

    public static readonly AppError SucursalNoAsignada =
        AppError.Forbidden("caja.sucursal_no_asignada", "No tienes asignada esa sucursal. Pídele al Dueño que te la asigne.");

    public static readonly AppError CajaInactiva =
        AppError.Conflict("caja.inactiva", "Tu caja en esta sucursal está inactiva.");

    public static readonly AppError TipoManual =
        AppError.Validation("caja.tipo", "A mano solo se registran retiros (retiro) u otros ingresos (ingreso_otro).");

    public static AppError YaAbierta(Guid sesionId) =>
        AppError.Conflict("caja.sesion_abierta", $"Ya tienes una caja abierta (sesión {sesionId}): ciérrala antes de abrir otra.");

    public static AppError EfectivoInsuficiente(decimal disponible) =>
        AppError.Conflict("caja.efectivo_insuficiente",
            $"No hay suficiente efectivo en la caja: hay {disponible:N2}.");

    public static AppError Datos(Exception ex) => AppError.Validation("caja.datos", ex.Message);
}

/// <summary>Consultas comunes del módulo.</summary>
public static class ConsultasCaja
{
    /// <summary>Monto de apertura + todo lo que entró y salió en efectivo.</summary>
    public static async Task<decimal> EfectivoEsperadoAsync(ICajaDbContext db, Guid sesionId, decimal montoApertura, CancellationToken ct) =>
        montoApertura + await db.Movimientos.AsNoTracking()
            .Where(m => m.SesionCajaId == sesionId && m.MetodoPago == MetodoPago.Efectivo)
            .SumAsync(m => m.Valor, ct);
}
