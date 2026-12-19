using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

public sealed record MarcaDto(Guid Id, string Nombre);

/// <summary>RF-CAT-05: marcas de la empresa, opcionalmente filtradas por texto.</summary>
public sealed class ListarMarcasHandler(ICatalogoDbContext db)
{
    public Task<List<MarcaDto>> HandleAsync(string? buscar, CancellationToken ct)
    {
        var consulta = db.Marcas.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var texto = buscar.Trim().ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // se traduce a SQL upper()
            consulta = consulta.Where(m => m.Nombre.ToUpper().Contains(texto));
#pragma warning restore CA1304, CA1311, CA1862
        }

        return consulta.OrderBy(m => m.Nombre).Select(m => new MarcaDto(m.Id, m.Nombre)).ToListAsync(ct);
    }
}

public sealed class CrearMarcaHandler(ICatalogoDbContext db, ITenantContext tenant)
{
    public async Task<Result<MarcaDto>> HandleAsync(string nombre, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Result.Failure<MarcaDto>(CatalogoErrores.SinEmpresa);

        Marca marca;
        try { marca = Marca.Crear(tenantId, nombre); }
        catch (DomainException ex) { return Result.Failure<MarcaDto>(CatalogoErrores.Datos("marca", ex)); }

        if (await MarcaRepetidaAsync(db, marca, ct))
            return Result.Failure<MarcaDto>(CatalogoErrores.MarcaRepetida(marca.Nombre));

        db.Marcas.Add(marca);
        await db.SaveChangesAsync(ct);
        return Result.Success(new MarcaDto(marca.Id, marca.Nombre));
    }

    /// <summary>"Bosch" y "BOSCH" son la misma marca.</summary>
    internal static Task<bool> MarcaRepetidaAsync(ICatalogoDbContext db, Marca marca, CancellationToken ct)
    {
        var nombre = marca.Nombre.ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // se traduce a SQL upper()
        return db.Marcas.AnyAsync(m => m.TenantId == marca.TenantId && m.Id != marca.Id && m.Nombre.ToUpper() == nombre, ct);
#pragma warning restore CA1304, CA1311, CA1862
    }
}

public sealed class RenombrarMarcaHandler(ICatalogoDbContext db)
{
    public async Task<Result<MarcaDto>> HandleAsync(Guid id, string nombre, CancellationToken ct)
    {
        var marca = await db.Marcas.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (marca is null) return Result.Failure<MarcaDto>(CatalogoErrores.MarcaNoEncontrada);

        try { marca.Renombrar(nombre); }
        catch (DomainException ex) { return Result.Failure<MarcaDto>(CatalogoErrores.Datos("marca", ex)); }

        if (await CrearMarcaHandler.MarcaRepetidaAsync(db, marca, ct))
            return Result.Failure<MarcaDto>(CatalogoErrores.MarcaRepetida(marca.Nombre));

        await db.SaveChangesAsync(ct);
        return Result.Success(new MarcaDto(marca.Id, marca.Nombre));
    }
}
