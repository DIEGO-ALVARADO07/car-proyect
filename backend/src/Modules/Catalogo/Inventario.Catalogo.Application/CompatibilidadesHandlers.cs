using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

/// <summary>
/// Lo que la pantalla de productos necesita saber de la plantilla de industria de la empresa:
/// qué atributos extra pedir (RF-CAT-02) y si muestra compatibilidades vehiculares (RF-CAT-03).
/// </summary>
public sealed record PlantillaCatalogoDto(
    string Codigo, string Nombre, bool UsaCompatibilidad, IReadOnlyList<DefinicionAtributo> Atributos);

public sealed record CompatibilidadDto(
    Guid Id, string MarcaVehiculo, string? LineaModelo, int? AnioDesde, int? AnioHasta, string? Motor, string? Nota);

internal static class PlantillaEmpresa
{
    public static Task<PlantillaCatalogoDto?> ObtenerAsync(ICatalogoDbContext db, Guid tenantId, CancellationToken ct) =>
        db.Empresas.Where(e => e.Id == tenantId)
            .Join(db.Plantillas, e => e.PlantillaIndustriaId, p => p.Id,
                (e, p) => new PlantillaCatalogoDto(p.Codigo, p.Nombre, p.UsaCompatibilidad, p.EsquemaAtributos))
            .FirstOrDefaultAsync(ct);

    /// <summary>Esquema de atributos de la empresa del producto (vacío si la plantilla no define atributos).</summary>
    public static async Task<IReadOnlyList<DefinicionAtributo>> EsquemaAsync(
        ICatalogoDbContext db, Guid tenantId, CancellationToken ct) =>
        (await ObtenerAsync(db, tenantId, ct))?.Atributos ?? [];
}

public sealed class ObtenerPlantillaCatalogoHandler(ICatalogoDbContext db, ITenantContext tenant)
{
    public async Task<Result<PlantillaCatalogoDto>> HandleAsync(CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Result.Failure<PlantillaCatalogoDto>(CatalogoErrores.SinEmpresa);

        var plantilla = await PlantillaEmpresa.ObtenerAsync(db, tenantId, ct);
        return plantilla is null
            ? Result.Failure<PlantillaCatalogoDto>(CatalogoErrores.SinEmpresa)
            : Result.Success(plantilla);
    }
}

internal static class Compatibilidades
{
    public static IQueryable<CompatibilidadDto> DelProducto(ICatalogoDbContext db, Guid productoId) =>
        db.Compatibilidades.AsNoTracking()
            .Where(c => c.ProductoId == productoId)
            .OrderBy(c => c.MarcaVehiculo).ThenBy(c => c.LineaModelo).ThenBy(c => c.AnioDesde).ThenBy(c => c.Id)
            .Select(c => new CompatibilidadDto(c.Id, c.MarcaVehiculo, c.LineaModelo, c.AnioDesde, c.AnioHasta, c.Motor, c.Nota));

    public static CompatibilidadDto ADto(CompatibilidadVehicular c) =>
        new(c.Id, c.MarcaVehiculo, c.LineaModelo, c.AnioDesde, c.AnioHasta, c.Motor, c.Nota);

    /// <summary>Carga el producto con sus compatibilidades y revisa que la plantilla de la empresa las use.</summary>
    public static async Task<(Producto? Producto, AppError? Error)> CargarAsync(
        ICatalogoDbContext db, Guid productoId, CancellationToken ct)
    {
        var producto = await db.Productos.Include(p => p.Compatibilidades).FirstOrDefaultAsync(p => p.Id == productoId, ct);
        if (producto is null) return (null, CatalogoErrores.ProductoNoEncontrado);

        var plantilla = await PlantillaEmpresa.ObtenerAsync(db, producto.TenantId, ct);
        return plantilla is { UsaCompatibilidad: true }
            ? (producto, null)
            : (null, CatalogoErrores.CompatibilidadNoAplica);
    }
}

/// <summary>RF-CAT-03: vehículos compatibles con un producto.</summary>
public sealed class ListarCompatibilidadesHandler(ICatalogoDbContext db)
{
    public async Task<Result<List<CompatibilidadDto>>> HandleAsync(Guid productoId, CancellationToken ct)
    {
        if (!await db.Productos.AnyAsync(p => p.Id == productoId, ct))
            return Result.Failure<List<CompatibilidadDto>>(CatalogoErrores.ProductoNoEncontrado);

        return Result.Success(await Compatibilidades.DelProducto(db, productoId).ToListAsync(ct));
    }
}

public sealed class AgregarCompatibilidadHandler(ICatalogoDbContext db, TimeProvider clock)
{
    public async Task<Result<CompatibilidadDto>> HandleAsync(Guid productoId, DatosCompatibilidad datos, CancellationToken ct)
    {
        var (producto, error) = await Compatibilidades.CargarAsync(db, productoId, ct);
        if (error is not null) return Result.Failure<CompatibilidadDto>(error);

        try
        {
            var compatibilidad = producto!.AgregarCompatibilidad(datos, clock.GetUtcNow());
            db.Compatibilidades.Add(compatibilidad);
            await db.SaveChangesAsync(ct);
            return Result.Success(Compatibilidades.ADto(compatibilidad));
        }
        catch (DomainException ex)
        {
            return Result.Failure<CompatibilidadDto>(CatalogoErrores.Datos("compatibilidad", ex));
        }
    }
}

public sealed class ActualizarCompatibilidadHandler(ICatalogoDbContext db, TimeProvider clock)
{
    public async Task<Result<CompatibilidadDto>> HandleAsync(
        Guid productoId, Guid compatibilidadId, DatosCompatibilidad datos, CancellationToken ct)
    {
        var (producto, error) = await Compatibilidades.CargarAsync(db, productoId, ct);
        if (error is not null) return Result.Failure<CompatibilidadDto>(error);

        try
        {
            var compatibilidad = producto!.ActualizarCompatibilidad(compatibilidadId, datos, clock.GetUtcNow());
            if (compatibilidad is null) return Result.Failure<CompatibilidadDto>(CatalogoErrores.CompatibilidadNoEncontrada);

            await db.SaveChangesAsync(ct);
            return Result.Success(Compatibilidades.ADto(compatibilidad));
        }
        catch (DomainException ex)
        {
            return Result.Failure<CompatibilidadDto>(CatalogoErrores.Datos("compatibilidad", ex));
        }
    }
}

public sealed class QuitarCompatibilidadHandler(ICatalogoDbContext db, TimeProvider clock)
{
    public async Task<Result<List<CompatibilidadDto>>> HandleAsync(Guid productoId, Guid compatibilidadId, CancellationToken ct)
    {
        var (producto, error) = await Compatibilidades.CargarAsync(db, productoId, ct);
        if (error is not null) return Result.Failure<List<CompatibilidadDto>>(error);

        if (!producto!.QuitarCompatibilidad(compatibilidadId, clock.GetUtcNow()))
            return Result.Failure<List<CompatibilidadDto>>(CatalogoErrores.CompatibilidadNoEncontrada);

        await db.SaveChangesAsync(ct);
        return Result.Success(await Compatibilidades.DelProducto(db, productoId).ToListAsync(ct));
    }
}
