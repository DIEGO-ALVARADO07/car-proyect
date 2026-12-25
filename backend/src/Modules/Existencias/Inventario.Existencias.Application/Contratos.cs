using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Existencias.Application;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface IExistenciasDbContext
{
    IQueryable<MovimientoInventario> Movimientos { get; }
    IQueryable<Existencia> Existencias { get; }

    /// <summary>Productos del Catálogo, solo para leer.</summary>
    IQueryable<ProductoRef> Productos { get; }

    /// <summary>Sucursales de Plataforma, solo para leer.</summary>
    IQueryable<SucursalRef> Sucursales { get; }

    IQueryable<CategoriaRef> Categorias { get; }
    IQueryable<UsuarioRef> Usuarios { get; }

    /// <summary>RF-INV-06: conteos físicos (los movimientos los registra <see cref="IRegistroMovimientos"/>).</summary>
    DbSet<ConteoInventario> Conteos { get; }

    /// <summary>Reserva el conteo hasta el fin de la transacción: dos aprobaciones a la vez no ajustan el stock dos veces.</summary>
    Task BloquearConteoAsync(Guid conteoId, CancellationToken ct);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Un movimiento que otro caso de uso pide registrar (venta, importación, recepción, ajuste).</summary>
/// <param name="SucursalId">Null = la sucursal principal de la empresa.</param>
/// <param name="Cantidad">Con signo: + entra, − sale. Se ignora si viene <paramref name="CantidadFinal"/>.</param>
/// <param name="CantidadFinal">Solo ajustes: deja el stock en este valor (la diferencia se calcula con la fila bloqueada).</param>
/// <param name="CostoUnitario">Null = el costo promedio actual del producto.</param>
/// <param name="OmitirSiNoCambia">Con <paramref name="CantidadFinal"/>: si el stock ya está en ese valor, no registra nada en vez de fallar.</param>
public sealed record SolicitudMovimiento(
    Guid ProductoId,
    Guid? SucursalId,
    TipoMovimiento Tipo,
    decimal Cantidad,
    decimal? CantidadFinal = null,
    decimal? CostoUnitario = null,
    string? DocumentoTipo = null,
    Guid? DocumentoId = null,
    string? Motivo = null,
    bool OmitirSiNoCambia = false);

public sealed record MovimientoDto(
    Guid Id,
    Guid ProductoId,
    Guid SucursalId,
    string SucursalNombre,
    TipoMovimiento Tipo,
    decimal Cantidad,
    decimal? CostoUnitario,
    decimal SaldoResultante,
    string? DocumentoTipo,
    Guid? DocumentoId,
    string? Motivo,
    Guid UsuarioId,
    DateTimeOffset Fecha);

/// <summary>
/// RF-INV-01/03: registra movimientos de kardex y actualiza la existencia de cada sucursal en una
/// sola transacción, bloqueando la fila de existencia para que dos movimientos simultáneos no
/// calculen el mismo saldo. Lo usan los demás módulos (ventas, importación, recepción).
/// </summary>
public interface IRegistroMovimientos
{
    /// <param name="permitirNegativo">false: si alguna salida deja el stock en negativo, no se registra nada (RF-INV-09).</param>
    Task<Result<List<MovimientoDto>>> RegistrarAsync(
        IReadOnlyList<SolicitudMovimiento> solicitudes, bool permitirNegativo, CancellationToken ct);
}

/// <summary>Errores del módulo; públicos porque también los usa Infrastructure.</summary>
public static class ExistenciasErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("inventario.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError SinUsuario =
        AppError.Unauthorized("inventario.sin_usuario", "No se pudo identificar al usuario de la sesión.");

    public static readonly AppError ProductoNoEncontrado =
        AppError.NotFound("producto.no_encontrado", "El producto no existe.");

    public static readonly AppError SucursalNoEncontrada =
        AppError.NotFound("sucursal.no_encontrada", "La sucursal no existe o está inactiva.");

    public static readonly AppError SinCambios =
        AppError.Validation("inventario.sin_cambios", "La cantidad final es igual al stock actual: no hay nada que ajustar.");

    public static readonly AppError AjusteAmbiguo =
        AppError.Validation("inventario.ajuste",
            "Envíe la cantidad final contada o la diferencia (positiva o negativa), pero solo una de las dos.");

    public static AppError StockInsuficiente(string referencia, decimal disponible, decimal pedido) =>
        AppError.Conflict("inventario.stock_insuficiente",
            $"No hay stock suficiente de '{referencia}': hay {disponible:0.###} y se necesitan {pedido:0.###}.");

    public static AppError Datos(Exception ex) => AppError.Validation("inventario.datos", ex.Message);
}

/// <summary>Consultas comunes del módulo (proyección del kardex).</summary>
public static class ConsultasInventario
{
    public static IQueryable<MovimientoDto> ADto(IExistenciasDbContext db, IQueryable<MovimientoInventario> movimientos, bool verCostos) =>
        movimientos.Select(m => new MovimientoDto(
            m.Id, m.ProductoId, m.SucursalId,
            db.Sucursales.Where(s => s.Id == m.SucursalId).Select(s => s.Nombre).FirstOrDefault() ?? "",
            m.Tipo, m.Cantidad, verCostos ? m.CostoUnitario : null, m.SaldoResultante,
            m.DocumentoTipo, m.DocumentoId, m.Motivo, m.UsuarioId, m.Fecha));

    public static Task<bool> ProductoExisteAsync(IExistenciasDbContext db, Guid productoId, CancellationToken ct) =>
        db.Productos.AnyAsync(p => p.Id == productoId, ct);
}
