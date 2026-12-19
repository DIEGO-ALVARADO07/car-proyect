using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

public sealed record CategoriaDto(Guid Id, string Nombre, Guid? CategoriaPadreId, bool Activa);

/// <param name="CategoriaPadreId">null = categoría principal.</param>
public sealed record CategoriaCommand(string Nombre, Guid? CategoriaPadreId);

/// <summary>RF-CAT-05: todas las categorías de la empresa (principales primero, luego por nombre).</summary>
public sealed class ListarCategoriasHandler(ICatalogoDbContext db)
{
    public Task<List<CategoriaDto>> HandleAsync(bool? activa, CancellationToken ct) =>
        db.Categorias.AsNoTracking()
            .Where(c => activa == null || c.Activa == activa)
            .OrderBy(c => c.CategoriaPadreId != null).ThenBy(c => c.Nombre)
            .Select(c => new CategoriaDto(c.Id, c.Nombre, c.CategoriaPadreId, c.Activa))
            .ToListAsync(ct);
}

public sealed class CrearCategoriaHandler(ICatalogoDbContext db, ITenantContext tenant)
{
    public async Task<Result<CategoriaDto>> HandleAsync(CategoriaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<CategoriaDto>(CatalogoErrores.SinEmpresa);

        Categoria? padre = null;
        if (command.CategoriaPadreId is { } padreId)
        {
            padre = await db.Categorias.FirstOrDefaultAsync(c => c.Id == padreId && c.TenantId == tenantId, ct);
            if (padre is null) return Result.Failure<CategoriaDto>(CatalogoErrores.CategoriaNoEncontrada);
        }

        Categoria categoria;
        try { categoria = Categoria.Crear(tenantId, command.Nombre, padre); }
        catch (DomainException ex) { return Result.Failure<CategoriaDto>(CatalogoErrores.Datos("categoria", ex)); }

        if (await CategoriaRepetidaAsync(db, categoria, ct))
            return Result.Failure<CategoriaDto>(CatalogoErrores.CategoriaRepetida(categoria.Nombre));

        db.Categorias.Add(categoria);
        await db.SaveChangesAsync(ct);
        return Result.Success(new CategoriaDto(categoria.Id, categoria.Nombre, categoria.CategoriaPadreId, categoria.Activa));
    }

    /// <summary>El nombre no se repite entre hermanas (mismo padre), sin importar mayúsculas.</summary>
    internal static Task<bool> CategoriaRepetidaAsync(ICatalogoDbContext db, Categoria categoria, CancellationToken ct)
    {
        var nombre = categoria.Nombre.ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // se traduce a SQL upper()
        return db.Categorias.AnyAsync(c =>
            c.TenantId == categoria.TenantId && c.Id != categoria.Id &&
            c.CategoriaPadreId == categoria.CategoriaPadreId && c.Nombre.ToUpper() == nombre, ct);
#pragma warning restore CA1304, CA1311, CA1862
    }
}

/// <summary>Renombra la categoría o la mueve a otra categoría principal (o la vuelve principal).</summary>
public sealed class ActualizarCategoriaHandler(ICatalogoDbContext db)
{
    public async Task<Result<CategoriaDto>> HandleAsync(Guid id, CategoriaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var categoria = await db.Categorias.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (categoria is null) return Result.Failure<CategoriaDto>(CatalogoErrores.CategoriaNoEncontrada);

        Categoria? padre = null;
        if (command.CategoriaPadreId is { } padreId)
        {
            padre = await db.Categorias.FirstOrDefaultAsync(c => c.Id == padreId && c.TenantId == categoria.TenantId, ct);
            if (padre is null) return Result.Failure<CategoriaDto>(CatalogoErrores.CategoriaNoEncontrada);
        }

        var tieneHijas = await db.Categorias.AnyAsync(c => c.CategoriaPadreId == categoria.Id, ct);
        try
        {
            categoria.Renombrar(command.Nombre);
            categoria.AsignarPadre(padre, tieneHijas);
        }
        catch (DomainException ex) { return Result.Failure<CategoriaDto>(CatalogoErrores.Datos("categoria", ex)); }

        if (await CrearCategoriaHandler.CategoriaRepetidaAsync(db, categoria, ct))
            return Result.Failure<CategoriaDto>(CatalogoErrores.CategoriaRepetida(categoria.Nombre));

        await db.SaveChangesAsync(ct);
        return Result.Success(new CategoriaDto(categoria.Id, categoria.Nombre, categoria.CategoriaPadreId, categoria.Activa));
    }
}

/// <summary>Inactivar oculta la categoría para productos nuevos; los productos que ya la tienen la conservan.</summary>
public sealed class CambiarEstadoCategoriaHandler(ICatalogoDbContext db)
{
    public async Task<Result<CategoriaDto>> HandleAsync(Guid id, bool activa, CancellationToken ct)
    {
        var categoria = await db.Categorias.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (categoria is null) return Result.Failure<CategoriaDto>(CatalogoErrores.CategoriaNoEncontrada);

        if (activa) categoria.Activar();
        else categoria.Inactivar();

        await db.SaveChangesAsync(ct);
        return Result.Success(new CategoriaDto(categoria.Id, categoria.Nombre, categoria.CategoriaPadreId, categoria.Activa));
    }
}
