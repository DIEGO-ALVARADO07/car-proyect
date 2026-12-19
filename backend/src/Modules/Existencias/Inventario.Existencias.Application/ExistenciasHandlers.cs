using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Existencias.Application;

/// <param name="SucursalId">Null = sucursal principal.</param>
/// <param name="CantidadFinal">Lo que se contó: el stock queda en este valor.</param>
/// <param name="Diferencia">O bien cuánto sumar (+) o restar (−).</param>
public sealed record AjusteInventarioCommand(
    Guid ProductoId, Guid? SucursalId, decimal? CantidadFinal, decimal? Diferencia, string? Motivo, bool VerCostos);

public sealed record KardexQuery(
    Guid ProductoId, Guid? SucursalId, DateTimeOffset? Desde, DateTimeOffset? Hasta, TipoMovimiento? Tipo,
    int? Pagina, int? Tamano, bool VerCostos, bool Exportar = false);

public sealed record ExistenciaSucursalDto(Guid SucursalId, string SucursalNombre, bool EsPrincipal, decimal Cantidad);

public sealed record ExistenciasProductoDto(
    Guid ProductoId, string Referencia, string? Nombre, string UnidadMedida, decimal Total, List<ExistenciaSucursalDto> Sucursales);

/// <summary>
/// RF-INV-05: ajuste manual con motivo obligatorio. Se indica la cantidad contada (el sistema
/// calcula la diferencia con el stock del momento) o la diferencia directa. Nunca deja el stock
/// en negativo.
/// </summary>
public sealed class AjustarInventarioHandler(IRegistroMovimientos registro)
{
    public async Task<Result<MovimientoDto>> HandleAsync(AjusteInventarioCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.CantidadFinal is null == command.Diferencia is null)
            return Result.Failure<MovimientoDto>(ExistenciasErrores.AjusteAmbiguo);
        if (command.CantidadFinal is < 0)
            return Result.Failure<MovimientoDto>(ExistenciasErrores.Datos(new ArgumentException("La cantidad final no puede ser negativa.")));

        var solicitud = new SolicitudMovimiento(
            command.ProductoId, command.SucursalId, TipoMovimiento.AjusteManual,
            Cantidad: command.Diferencia ?? 0, CantidadFinal: command.CantidadFinal,
            DocumentoTipo: null, Motivo: command.Motivo);

        var resultado = await registro.RegistrarAsync([solicitud], permitirNegativo: false, ct);
        if (!resultado.IsSuccess) return Result.Failure<MovimientoDto>(resultado.Error!);

        var movimiento = resultado.Value[0];
        return Result.Success(command.VerCostos ? movimiento : movimiento with { CostoUnitario = null });
    }
}

/// <summary>RF-INV-02: kardex de un producto, del más reciente al más antiguo, con filtros.</summary>
public sealed class ConsultarKardexHandler(IExistenciasDbContext db)
{
    public async Task<Result<Pagina<MovimientoDto>>> HandleAsync(KardexQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await ConsultasInventario.ProductoExisteAsync(db, query.ProductoId, ct))
            return Result.Failure<Pagina<MovimientoDto>>(ExistenciasErrores.ProductoNoEncontrado);

        var (numero, tamano) = Exportacion.Pagina(query.Pagina, query.Tamano, query.Exportar);
        var movimientos = db.Movimientos.AsNoTracking().Where(m => m.ProductoId == query.ProductoId);
        if (query.SucursalId is { } sucursalId) movimientos = movimientos.Where(m => m.SucursalId == sucursalId);
        if (query.Desde is { } desde) movimientos = movimientos.Where(m => m.Fecha >= desde);
        if (query.Hasta is { } hasta) movimientos = movimientos.Where(m => m.Fecha <= hasta);
        if (query.Tipo is { } tipo) movimientos = movimientos.Where(m => m.Tipo == tipo);

        var total = await movimientos.CountAsync(ct);
        var pagina = movimientos
            .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Id)
            .Skip((numero - 1) * tamano).Take(tamano);
        var items = await ConsultasInventario.ADto(db, pagina, query.VerCostos).ToListAsync(ct);

        return Result.Success(new Pagina<MovimientoDto>(items, numero, tamano, total));
    }
}

/// <summary>RF-INV-03: stock del producto en cada sucursal activa (cero si nunca tuvo movimientos) y el total.</summary>
public sealed class ExistenciasDeProductoHandler(IExistenciasDbContext db)
{
    public async Task<Result<ExistenciasProductoDto>> HandleAsync(Guid productoId, CancellationToken ct)
    {
        var producto = await db.Productos.AsNoTracking()
            .Where(p => p.Id == productoId)
            .Select(p => new { p.Id, p.Referencia, p.Nombre, p.UnidadMedida })
            .FirstOrDefaultAsync(ct);
        if (producto is null) return Result.Failure<ExistenciasProductoDto>(ExistenciasErrores.ProductoNoEncontrado);

        var sucursales = await db.Sucursales.AsNoTracking()
            .Where(s => s.Activa || db.Existencias.Any(e => e.SucursalId == s.Id && e.ProductoId == productoId && e.Cantidad != 0))
            .OrderByDescending(s => s.EsPrincipal).ThenBy(s => s.Nombre)
            .Select(s => new ExistenciaSucursalDto(s.Id, s.Nombre, s.EsPrincipal,
                db.Existencias.Where(e => e.SucursalId == s.Id && e.ProductoId == productoId)
                    .Select(e => (decimal?)e.Cantidad).FirstOrDefault() ?? 0))
            .ToListAsync(ct);

        return Result.Success(new ExistenciasProductoDto(
            producto.Id, producto.Referencia, producto.Nombre, producto.UnidadMedida, sucursales.Sum(s => s.Cantidad), sucursales));
    }
}
