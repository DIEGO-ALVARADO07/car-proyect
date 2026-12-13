using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

public sealed record ProductoProveedorDto(
    Guid ProveedorId, string? ProveedorCodigo, string ProveedorNombre, bool ProveedorActivo,
    string? ReferenciaProveedor, decimal? Costo, bool EsPrincipal, int? TiempoEntregaDias);

public sealed record ProveedorSugeridoDto(Guid Id, string? Codigo, string Nombre);

public sealed record ProductoDeProveedorDto(
    Guid Id, string Referencia, string? Nombre, EstadoProducto Estado, decimal? PrecioVenta,
    string? ReferenciaProveedor, decimal? Costo, bool EsPrincipal);

/// <param name="MarcaId">null = productos sin marca.</param>
public sealed record GrupoMarcaDto(Guid? MarcaId, string? MarcaNombre, List<ProductoDeProveedorDto> Productos);

/// <summary>Reglas compartidas al asignar proveedores a productos (RF-PRV-03, RN-26).</summary>
internal static class AsignacionProveedores
{
    public static readonly AppError ProveedorNoEncontrado =
        AppError.NotFound("proveedor.no_encontrado", "El proveedor no existe.");

    public static readonly AppError ProveedorInactivo =
        AppError.Validation("proveedor.inactivo", "El proveedor está inactivo; reactívelo para asignarlo a productos.");

    /// <summary>Un proveedor nuevo para el producto debe existir en la empresa y estar activo.</summary>
    public static async Task<AppError?> ValidarAsync(
        ICatalogoDbContext db, Guid tenantId, Guid proveedorId, bool esNuevo, CancellationToken ct)
    {
        var activo = await db.Proveedores
            .Where(p => p.Id == proveedorId && p.TenantId == tenantId)
            .Select(p => (bool?)p.Activo)
            .FirstOrDefaultAsync(ct);

        if (activo is null) return ProveedorNoEncontrado;
        if (esNuevo && activo == false) return ProveedorInactivo;
        return null;
    }

    /// <summary>RN-26: si el proveedor no tenía registrada la marca del producto, se le agrega.</summary>
    public static async Task AsegurarMarcaAsync(
        ICatalogoDbContext db, Producto producto, Guid proveedorId, DateTimeOffset ahora, CancellationToken ct)
    {
        if (producto.MarcaId is not { } marcaId) return;

        var yaLaTiene = db.ProveedorMarcas.Local.Any(pm => pm.ProveedorId == proveedorId && pm.MarcaId == marcaId)
            || await db.ProveedorMarcas.AnyAsync(pm => pm.ProveedorId == proveedorId && pm.MarcaId == marcaId, ct);
        if (!yaLaTiene)
            db.ProveedorMarcas.Add(new ProveedorMarca(producto.TenantId, proveedorId, marcaId, ahora));
    }

    /// <summary>Aplica las condiciones; si el usuario no ve costos, el costo que envía se ignora.</summary>
    public static async Task<AppError?> AsignarAsync(
        ICatalogoDbContext db, Producto producto, CondicionesProveedor condiciones, bool puedeVerCostos,
        DateTimeOffset ahora, CancellationToken ct)
    {
        var esNuevo = producto.Proveedores.All(p => p.ProveedorId != condiciones.ProveedorId);
        if (await ValidarAsync(db, producto.TenantId, condiciones.ProveedorId, esNuevo, ct) is { } error) return error;

        try
        {
            producto.AsignarProveedor(puedeVerCostos ? condiciones : condiciones with { Costo = null },
                conservarCosto: !puedeVerCostos, ahora);
        }
        catch (DomainException ex)
        {
            return CatalogoErrores.Datos("producto_proveedor", ex);
        }

        await AsegurarMarcaAsync(db, producto, condiciones.ProveedorId, ahora, ct);
        return null;
    }

    public static Task<List<ProductoProveedorDto>> ListarAsync(
        ICatalogoDbContext db, Guid productoId, bool verCostos, CancellationToken ct) =>
        db.ProductoProveedores.AsNoTracking()
            .Where(pp => pp.ProductoId == productoId)
            .Join(db.Proveedores, pp => pp.ProveedorId, p => p.Id, (pp, p) => new { pp, p })
            .OrderByDescending(x => x.pp.EsPrincipal).ThenBy(x => x.p.Nombre)
            .Select(x => new ProductoProveedorDto(
                x.p.Id, x.p.Codigo, x.p.Nombre, x.p.Activo, x.pp.ReferenciaProveedor,
                verCostos ? x.pp.Costo : null, x.pp.EsPrincipal, x.pp.TiempoEntregaDias))
            .ToListAsync(ct);
}

/// <summary>RF-PRV-03: proveedores de un producto (principal primero). El costo solo con permiso.</summary>
public sealed class ListarProveedoresDeProductoHandler(ICatalogoDbContext db)
{
    public async Task<Result<List<ProductoProveedorDto>>> HandleAsync(Guid productoId, bool verCostos, CancellationToken ct)
    {
        if (!await db.Productos.AnyAsync(p => p.Id == productoId, ct))
            return Result.Failure<List<ProductoProveedorDto>>(CatalogoErrores.ProductoNoEncontrado);

        return Result.Success(await AsignacionProveedores.ListarAsync(db, productoId, verCostos, ct));
    }
}

/// <summary>RF-PRV-03 y RN-26: agrega o actualiza un proveedor del producto.</summary>
public sealed class AsignarProveedorAProductoHandler(ICatalogoDbContext db, TimeProvider clock)
{
    public async Task<Result<List<ProductoProveedorDto>>> HandleAsync(
        Guid productoId, CondicionesProveedor condiciones, bool puedeVerCostos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(condiciones);
        var producto = await db.Productos.Include(p => p.Proveedores).FirstOrDefaultAsync(p => p.Id == productoId, ct);
        if (producto is null) return Result.Failure<List<ProductoProveedorDto>>(CatalogoErrores.ProductoNoEncontrado);

        if (await AsignacionProveedores.AsignarAsync(db, producto, condiciones, puedeVerCostos, clock.GetUtcNow(), ct) is { } error)
            return Result.Failure<List<ProductoProveedorDto>>(error);

        await db.SaveChangesAsync(ct);
        return Result.Success(await AsignacionProveedores.ListarAsync(db, productoId, puedeVerCostos, ct));
    }
}

public sealed class QuitarProveedorDeProductoHandler(ICatalogoDbContext db, TimeProvider clock)
{
    public async Task<Result<List<ProductoProveedorDto>>> HandleAsync(
        Guid productoId, Guid proveedorId, bool verCostos, CancellationToken ct)
    {
        var producto = await db.Productos.Include(p => p.Proveedores).FirstOrDefaultAsync(p => p.Id == productoId, ct);
        if (producto is null) return Result.Failure<List<ProductoProveedorDto>>(CatalogoErrores.ProductoNoEncontrado);

        if (!producto.QuitarProveedor(proveedorId, clock.GetUtcNow()))
            return Result.Failure<List<ProductoProveedorDto>>(AsignacionProveedores.ProveedorNoEncontrado);

        await db.SaveChangesAsync(ct);
        return Result.Success(await AsignacionProveedores.ListarAsync(db, productoId, verCostos, ct));
    }
}

/// <summary>
/// RN-26: proveedores activos que manejan la marca del producto y todavía no lo surten. Es una
/// sugerencia: se puede asignar cualquier otro proveedor activo.
/// </summary>
public sealed class SugerirProveedoresHandler(ICatalogoDbContext db)
{
    public async Task<Result<List<ProveedorSugeridoDto>>> HandleAsync(Guid productoId, CancellationToken ct)
    {
        var producto = await db.Productos.AsNoTracking()
            .Where(p => p.Id == productoId)
            .Select(p => new { p.MarcaId })
            .FirstOrDefaultAsync(ct);
        if (producto is null) return Result.Failure<List<ProveedorSugeridoDto>>(CatalogoErrores.ProductoNoEncontrado);
        if (producto.MarcaId is not { } marcaId) return Result.Success(new List<ProveedorSugeridoDto>());

        var sugeridos = await db.Proveedores
            .Where(p => p.Activo
                && db.ProveedorMarcas.Any(pm => pm.ProveedorId == p.Id && pm.MarcaId == marcaId)
                && !db.ProductoProveedores.Any(pp => pp.ProductoId == productoId && pp.ProveedorId == p.Id))
            .OrderBy(p => p.Nombre)
            .Select(p => new ProveedorSugeridoDto(p.Id, p.Codigo, p.Nombre))
            .ToListAsync(ct);

        return Result.Success(sugeridos);
    }
}

/// <summary>RF-PRV-05: marcas que maneja un proveedor.</summary>
public sealed class ListarMarcasDeProveedorHandler(ICatalogoDbContext db)
{
    public async Task<Result<List<MarcaDto>>> HandleAsync(Guid proveedorId, CancellationToken ct)
    {
        if (!await db.Proveedores.AnyAsync(p => p.Id == proveedorId, ct))
            return Result.Failure<List<MarcaDto>>(AsignacionProveedores.ProveedorNoEncontrado);

        var marcas = await db.Marcas.AsNoTracking()
            .Where(m => db.ProveedorMarcas.Any(pm => pm.ProveedorId == proveedorId && pm.MarcaId == m.Id))
            .OrderBy(m => m.Nombre)
            .Select(m => new MarcaDto(m.Id, m.Nombre))
            .ToListAsync(ct);

        return Result.Success(marcas);
    }
}

/// <summary>RF-PRV-05 / RN-25: reemplaza la lista de marcas del proveedor (varios proveedores pueden compartir marca).</summary>
public sealed class DefinirMarcasDeProveedorHandler(ICatalogoDbContext db, TimeProvider clock)
{
    public async Task<Result<List<MarcaDto>>> HandleAsync(Guid proveedorId, IReadOnlyCollection<Guid> marcaIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(marcaIds);
        var tenantId = await db.Proveedores.Where(p => p.Id == proveedorId).Select(p => (Guid?)p.TenantId).FirstOrDefaultAsync(ct);
        if (tenantId is null) return Result.Failure<List<MarcaDto>>(AsignacionProveedores.ProveedorNoEncontrado);

        var pedidas = marcaIds.Distinct().ToList();
        var validas = await db.Marcas.Where(m => pedidas.Contains(m.Id) && m.TenantId == tenantId).Select(m => m.Id).ToListAsync(ct);
        if (validas.Count != pedidas.Count) return Result.Failure<List<MarcaDto>>(CatalogoErrores.MarcaNoEncontrada);

        var actuales = await db.ProveedorMarcas.Where(pm => pm.ProveedorId == proveedorId).ToListAsync(ct);
        db.ProveedorMarcas.RemoveRange(actuales.Where(pm => !pedidas.Contains(pm.MarcaId)));
        var ahora = clock.GetUtcNow();
        foreach (var marcaId in pedidas.Where(id => actuales.TrueForAll(pm => pm.MarcaId != id)))
            db.ProveedorMarcas.Add(new ProveedorMarca(tenantId.Value, proveedorId, marcaId, ahora));

        await db.SaveChangesAsync(ct);
        return await new ListarMarcasDeProveedorHandler(db).HandleAsync(proveedorId, ct);
    }
}

/// <summary>
/// RF-PRV-04: productos que surte un proveedor, agrupados por marca. Incluye las marcas que el
/// proveedor maneja aunque todavía no tengan productos asignados.
/// </summary>
public sealed class ProductosDeProveedorHandler(ICatalogoDbContext db)
{
    public async Task<Result<List<GrupoMarcaDto>>> HandleAsync(Guid proveedorId, bool verCostos, CancellationToken ct)
    {
        if (!await db.Proveedores.AnyAsync(p => p.Id == proveedorId, ct))
            return Result.Failure<List<GrupoMarcaDto>>(AsignacionProveedores.ProveedorNoEncontrado);

        var filas = await db.ProductoProveedores.AsNoTracking()
            .Where(pp => pp.ProveedorId == proveedorId)
            .Join(db.Productos, pp => pp.ProductoId, p => p.Id, (pp, p) => new { pp, p })
            .Select(x => new
            {
                x.p.MarcaId,
                Producto = new ProductoDeProveedorDto(
                    x.p.Id, x.p.Referencia, x.p.Nombre, x.p.Estado, x.p.PrecioVenta,
                    x.pp.ReferenciaProveedor, verCostos ? x.pp.Costo : null, x.pp.EsPrincipal),
            })
            .ToListAsync(ct);

        var marcasDelProveedor = await db.ProveedorMarcas.Where(pm => pm.ProveedorId == proveedorId)
            .Select(pm => pm.MarcaId).ToListAsync(ct);
        var marcaIds = filas.Where(f => f.MarcaId != null).Select(f => f.MarcaId!.Value)
            .Concat(marcasDelProveedor).Distinct().ToList();
        var nombres = await db.Marcas.Where(m => marcaIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Nombre, ct);

        var grupos = marcaIds
            .Select(id => new GrupoMarcaDto(id, nombres.GetValueOrDefault(id), Productos(filas.Where(f => f.MarcaId == id).Select(f => f.Producto))))
            .OrderBy(g => g.MarcaNombre, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var sinMarca = filas.Where(f => f.MarcaId == null).Select(f => f.Producto).ToList();
        if (sinMarca.Count > 0) grupos.Add(new GrupoMarcaDto(null, null, Productos(sinMarca)));

        return Result.Success(grupos);

        static List<ProductoDeProveedorDto> Productos(IEnumerable<ProductoDeProveedorDto> productos) =>
            productos.OrderBy(p => p.Nombre ?? p.Referencia, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
