using Inventario.Proveedores.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Proveedores.Application;

internal static class ProveedorErrores
{
    public static readonly AppError NoEncontrado =
        AppError.NotFound("proveedor.no_encontrado", "El proveedor no existe.");

    public static readonly AppError SinEmpresa =
        AppError.Forbidden("proveedor.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static AppError CodigoEnUso(string codigo) =>
        AppError.Conflict("proveedor.codigo_en_uso", $"Ya existe un proveedor con el código '{codigo}'.");

    public static AppError Datos(DomainException ex) => AppError.Validation("proveedor.datos", ex.Message);

    /// <summary>RN-02: el código o alias es único dentro de la empresa (si se usa).</summary>
    public static Task<bool> CodigoEnUsoAsync(
        IProveedoresDbContext db, Guid tenantId, string? codigo, Guid? excepto, CancellationToken ct) =>
        codigo is null
            ? Task.FromResult(false)
            : db.Proveedores.AnyAsync(p => p.TenantId == tenantId && p.Codigo == codigo && p.Id != excepto, ct);
}

/// <summary>RF-PRV-01: crear un proveedor en la empresa del usuario.</summary>
public sealed class CrearProveedorHandler(IProveedoresDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<ProveedorDto>> HandleAsync(DatosProveedor datos, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ProveedorDto>(ProveedorErrores.SinEmpresa);

        Proveedor proveedor;
        try { proveedor = Proveedor.Crear(tenantId, datos, clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure<ProveedorDto>(ProveedorErrores.Datos(ex)); }

        if (await ProveedorErrores.CodigoEnUsoAsync(db, tenantId, proveedor.Codigo, null, ct))
            return Result.Failure<ProveedorDto>(ProveedorErrores.CodigoEnUso(proveedor.Codigo!));

        db.Proveedores.Add(proveedor);
        await db.SaveChangesAsync(ct);
        return Result.Success(ProveedorDto.De(proveedor));
    }
}

/// <summary>RF-PRV-01: editar los datos de un proveedor.</summary>
public sealed class ActualizarProveedorHandler(IProveedoresDbContext db)
{
    public async Task<Result<ProveedorDto>> HandleAsync(Guid id, DatosProveedor datos, CancellationToken ct)
    {
        var proveedor = await db.Proveedores.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proveedor is null) return Result.Failure<ProveedorDto>(ProveedorErrores.NoEncontrado);

        try { proveedor.Actualizar(datos); }
        catch (DomainException ex) { return Result.Failure<ProveedorDto>(ProveedorErrores.Datos(ex)); }

        if (await ProveedorErrores.CodigoEnUsoAsync(db, proveedor.TenantId, proveedor.Codigo, proveedor.Id, ct))
            return Result.Failure<ProveedorDto>(ProveedorErrores.CodigoEnUso(proveedor.Codigo!));

        await db.SaveChangesAsync(ct);
        return Result.Success(ProveedorDto.De(proveedor));
    }
}

/// <summary>RF-PRV-01: inactivar o reactivar un proveedor (no se borra: conserva su historia).</summary>
public sealed class CambiarEstadoProveedorHandler(IProveedoresDbContext db)
{
    public async Task<Result<ProveedorDto>> HandleAsync(Guid id, bool activo, CancellationToken ct)
    {
        var proveedor = await db.Proveedores.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proveedor is null) return Result.Failure<ProveedorDto>(ProveedorErrores.NoEncontrado);

        if (activo) proveedor.Activar();
        else proveedor.Inactivar();

        await db.SaveChangesAsync(ct);
        return Result.Success(ProveedorDto.De(proveedor));
    }
}

public sealed class ObtenerProveedorHandler(IProveedoresDbContext db)
{
    public async Task<Result<ProveedorDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        var proveedor = await db.Proveedores.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(ProveedorDto.Desde)
            .FirstOrDefaultAsync(ct);

        return proveedor is null
            ? Result.Failure<ProveedorDto>(ProveedorErrores.NoEncontrado)
            : Result.Success(proveedor);
    }
}

/// <param name="Buscar">Texto contenido en el nombre o en el código/alias (sin distinguir mayúsculas).</param>
/// <param name="Activo">null = todos; true = solo activos; false = solo inactivos.</param>
public sealed record ListarProveedoresQuery(string? Buscar, bool? Activo, int? Pagina, int? Tamano);

/// <summary>RF-PRV-02: buscar y filtrar proveedores por nombre o código/alias.</summary>
public sealed class ListarProveedoresHandler(IProveedoresDbContext db)
{
    public async Task<Pagina<ProveedorDto>> HandleAsync(ListarProveedoresQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (numero, tamano) = Paginacion.Normalizar(query.Pagina, query.Tamano);

        var consulta = db.Proveedores.AsNoTracking();

        if (query.Activo is { } activo)
            consulta = consulta.Where(p => p.Activo == activo);

        if (!string.IsNullOrWhiteSpace(query.Buscar))
        {
            // El código ya se guarda en mayúsculas. Esta expresión no corre en .NET: EF Core la
            // traduce a SQL (upper(nombre) ... ), por eso no aplican las reglas de cultura de .NET.
            var texto = query.Buscar.Trim().ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862
            consulta = consulta.Where(p =>
                p.Nombre.ToUpper().Contains(texto) || (p.Codigo != null && p.Codigo.Contains(texto)));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await consulta.CountAsync(ct);
        var items = await consulta
            .OrderBy(p => p.Nombre).ThenBy(p => p.Id)
            .Skip((numero - 1) * tamano).Take(tamano)
            .Select(ProveedorDto.Desde)
            .ToListAsync(ct);

        return new Pagina<ProveedorDto>(items, numero, tamano, total);
    }
}

public sealed record ProveedorOpcionDto(Guid Id, string Nombre, string? Codigo);

/// <summary>Todos los proveedores activos, solo con lo que muestra una lista desplegable (sin paginar: son pocos cientos).</summary>
public sealed class OpcionesProveedorHandler(IProveedoresDbContext db)
{
    public Task<List<ProveedorOpcionDto>> HandleAsync(CancellationToken ct) =>
        db.Proveedores.AsNoTracking().Where(p => p.Activo).OrderBy(p => p.Nombre)
            .Select(p => new ProveedorOpcionDto(p.Id, p.Nombre, p.Codigo)).ToListAsync(ct);
}
