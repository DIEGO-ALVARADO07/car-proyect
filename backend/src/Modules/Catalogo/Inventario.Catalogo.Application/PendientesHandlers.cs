using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

/// <summary>
/// RF-IMP-10/11: completar productos pendientes, uno (edición en línea) o varios a la vez (en
/// lote). Solo se aplican los campos que llegan; lo demás queda igual.
/// </summary>
/// <param name="Nombre">Solo cuando es un producto (no tiene sentido poner el mismo nombre a varios).</param>
/// <param name="Version">Con un solo producto: la que se leyó. Si cambió desde entonces, no se guarda (D-39).</param>
/// <param name="ProveedorId">Se agrega como proveedor; si el producto no tenía, queda como principal.</param>
public sealed record CompletarProductosCommand(
    IReadOnlyList<Guid> ProductoIds,
    string? Nombre,
    Guid? CategoriaId,
    Guid? MarcaId,
    Guid? ProveedorId,
    decimal? PrecioVenta,
    decimal? Costo,
    bool PuedeVerCostos,
    DateTimeOffset? Version = null);

/// <summary>RF-IMP-13: cuántos productos siguen pendientes y qué les falta.</summary>
public sealed record ResumenPendientesDto(int Total, Dictionary<string, int> PorCampo);

public sealed class CompletarProductosHandler(
    ICatalogoDbContext db, ITenantContext tenant, IUsuarioActual usuario, IUnidadDeTrabajo unidad, TimeProvider clock)
{
    public const int MaxProductos = 500;

    public async Task<Result<List<ProductoDto>>> HandleAsync(CompletarProductosCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Falla(CatalogoErrores.SinEmpresa);

        var ids = command.ProductoIds.Distinct().ToList();
        if (ids.Count is 0 or > MaxProductos)
            return Falla(AppError.Validation("producto.lote", $"Seleccione entre 1 y {MaxProductos} productos."));
        if (command.Nombre is not null && ids.Count > 1)
            return Falla(AppError.Validation("producto.lote", "El nombre se completa de a un producto."));
        if (command.Version is not null && ids.Count > 1)
            return Falla(AppError.Validation("producto.lote", "La versión se envía con un solo producto."));

        if (command.CategoriaId is { } categoriaId &&
            !await db.Categorias.AnyAsync(c => c.Id == categoriaId && c.TenantId == tenantId, ct))
            return Falla(CatalogoErrores.CategoriaNoEncontrada);
        if (command.MarcaId is { } marcaId &&
            !await db.Marcas.AnyAsync(m => m.Id == marcaId && m.TenantId == tenantId, ct))
            return Falla(CatalogoErrores.MarcaNoEncontrada);

        return await unidad.EjecutarAsync(ct2 => AplicarAsync(command, ids, ct2), ct);
    }

    private async Task<Result<List<ProductoDto>>> AplicarAsync(CompletarProductosCommand command, List<Guid> ids, CancellationToken ct)
    {
        // Se bloquean antes de leer: lo que le falta a cada uno se calcula con el último cambio (por ejemplo, el
        // costo que acaba de dejar una recepción).
        await db.BloquearProductosAsync(ids, ct);
        var productos = await db.Productos.Include(p => p.Proveedores).Where(p => ids.Contains(p.Id)).ToListAsync(ct);
        if (productos.Count != ids.Count) return Falla(CatalogoErrores.ProductoNoEncontrado);
        if (command.Version is { } version && version != productos[0].Version) return Falla(CatalogoErrores.ProductoCambiado);

        var ahora = clock.GetUtcNow();
        try
        {
            foreach (var producto in productos)
            {
                producto.Actualizar(new DatosProducto(
                    producto.Referencia,
                    command.Nombre ?? producto.Nombre,
                    producto.Descripcion,
                    command.CategoriaId ?? producto.CategoriaId,
                    command.MarcaId ?? producto.MarcaId,
                    producto.UnidadMedida,
                    producto.StockMinimo,
                    producto.StockMaximo,
                    producto.Ubicacion), ahora);

                var costo = command.PuedeVerCostos ? command.Costo ?? producto.CostoPromedio : producto.CostoPromedio;
                var historial = producto.CambiarPrecios(command.PrecioVenta ?? producto.PrecioVenta, costo,
                    OrigenPrecio.Manual, usuario.UsuarioId, ahora);
                if (historial is not null) db.HistorialPrecios.Add(historial);

                if (command.ProveedorId is { } proveedorId && producto.Proveedores.All(p => p.ProveedorId != proveedorId) &&
                    await AsignacionProveedores.AsignarAsync(db, producto, new CondicionesProveedor(proveedorId),
                        command.PuedeVerCostos, ahora, ct) is { } error)
                    return Falla(error);
            }
        }
        catch (DomainException ex)
        {
            return Falla(CatalogoErrores.Datos("producto", ex));
        }

        await db.SaveChangesAsync(ct);

        var actualizados = await db.Productos.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .OrderBy(p => p.Referencia)
            .Select(ProductoConsultas.ADto(db, command.PuedeVerCostos))
            .ToListAsync(ct);
        return Result.Success(actualizados);
    }

    private static Result<List<ProductoDto>> Falla(AppError error) => Result.Failure<List<ProductoDto>>(error);
}

public sealed class ResumenPendientesHandler(ICatalogoDbContext db)
{
    public async Task<ResumenPendientesDto> HandleAsync(CancellationToken ct)
    {
        var faltantes = await db.Productos.AsNoTracking()
            .Where(p => p.Estado == EstadoProducto.Pendiente)
            .Select(p => p.CamposFaltantes)
            .ToListAsync(ct);

        var porCampo = faltantes.SelectMany(f => f)
            .GroupBy(c => c, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        return new ResumenPendientesDto(faltantes.Count, porCampo);
    }
}
