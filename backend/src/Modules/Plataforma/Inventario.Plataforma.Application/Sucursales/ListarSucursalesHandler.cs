using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Domain.Sucursales;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Sucursales;

public sealed record SucursalDto(
    Guid Id, Guid TenantId, string Nombre, string? Ciudad, bool EsPrincipal, bool Activa, string? Direccion, string? Telefono);

public sealed record SucursalCommand(string Nombre, string? Direccion, string? Ciudad, string? Telefono);

internal static class SucursalesErrores
{
    public static readonly AppError SinEmpresa = AppError.Forbidden("sucursales.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError NoEncontrada = AppError.NotFound("sucursal.no_encontrada", "La sucursal no existe.");

    public static readonly AppError NombreEnUso = AppError.Conflict("sucursal.nombre_en_uso", "Ya hay una sucursal con ese nombre.");

    public static AppError TopePlan(int maximo) => AppError.Conflict("sucursal.tope_plan",
        $"El plan permite {maximo} sucursal(es) activa(s). Inactiva alguna o cambia de plan.");

    public static AppError Datos(DomainException ex) => AppError.Validation("sucursal.datos", ex.Message);
}

internal static class LecturaSucursales
{
    public static SucursalDto Dto(Sucursal s) => new(s.Id, s.TenantId, s.Nombre, s.Ciudad, s.EsPrincipal, s.Activa, s.Direccion, s.Telefono);

    /// <summary>RF-PLT-06: el plan limita las sucursales activas.</summary>
    public static async Task<AppError?> TopeAsync(IPlataformaDbContext db, Guid tenantId, CancellationToken ct)
    {
        var tope = await db.Tenants.Where(t => t.Id == tenantId)
            .Select(t => db.Planes.Where(p => p.Id == t.PlanId).Select(p => p.MaxSucursales).FirstOrDefault()).FirstOrDefaultAsync(ct);
        return tope is { } maximo && await db.Sucursales.CountAsync(s => s.Activa, ct) >= maximo ? SucursalesErrores.TopePlan(maximo) : null;
    }

    /// <summary>Sin distinguir mayúsculas, tildes ni espacios de más ("Sede  Norte" = "sede norte").</summary>
    public static async Task<bool> NombreEnUsoAsync(IPlataformaDbContext db, string nombre, Guid? excepto, CancellationToken ct)
    {
        var buscado = Texto.Clave(nombre);
        var nombres = await db.Sucursales.Where(s => s.Id != excepto).Select(s => s.Nombre).ToListAsync(ct);
        return nombres.Exists(n => Texto.Clave(n) == buscado);
    }
}

/// <summary>Sucursales de la empresa del usuario. El filtro por empresa lo aplica el DbContext.</summary>
public sealed class ListarSucursalesHandler(IPlataformaDbContext db)
{
    public async Task<List<SucursalDto>> HandleAsync(CancellationToken ct) =>
        [.. (await db.Sucursales.AsNoTracking().OrderByDescending(s => s.EsPrincipal).ThenBy(s => s.Nombre).ToListAsync(ct))
            .Select(LecturaSucursales.Dto)];
}

/// <summary>RF-PLT-06: el Dueño crea una sucursal (dentro del tope del plan).</summary>
public sealed class CrearSucursalHandler(IPlataformaDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<SucursalDto>> HandleAsync(SucursalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<SucursalDto>(SucursalesErrores.SinEmpresa);
        if (await LecturaSucursales.TopeAsync(db, tenantId, ct) is { } tope) return Result.Failure<SucursalDto>(tope);

        Sucursal sucursal;
        try { sucursal = Sucursal.Crear(tenantId, command.Nombre, esPrincipal: false, clock.GetUtcNow(), command.Direccion, command.Ciudad, command.Telefono); }
        catch (DomainException ex) { return Result.Failure<SucursalDto>(SucursalesErrores.Datos(ex)); }
        if (await LecturaSucursales.NombreEnUsoAsync(db, sucursal.Nombre, null, ct)) return Result.Failure<SucursalDto>(SucursalesErrores.NombreEnUso);

        db.Sucursales.Add(sucursal);
        await db.SaveChangesAsync(ct);
        return Result.Success(LecturaSucursales.Dto(sucursal));
    }
}

/// <summary>RF-PLT-06: cambia los datos de una sucursal.</summary>
public sealed class ActualizarSucursalHandler(IPlataformaDbContext db)
{
    public async Task<Result<SucursalDto>> HandleAsync(Guid id, SucursalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var sucursal = await db.Sucursales.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sucursal is null) return Result.Failure<SucursalDto>(SucursalesErrores.NoEncontrada);
        if (!string.IsNullOrWhiteSpace(command.Nombre) && await LecturaSucursales.NombreEnUsoAsync(db, command.Nombre, id, ct))
            return Result.Failure<SucursalDto>(SucursalesErrores.NombreEnUso);

        try { sucursal.Actualizar(command.Nombre, command.Direccion, command.Ciudad, command.Telefono); }
        catch (DomainException ex) { return Result.Failure<SucursalDto>(SucursalesErrores.Datos(ex)); }

        await db.SaveChangesAsync(ct);
        return Result.Success(LecturaSucursales.Dto(sucursal));
    }
}

/// <summary>
/// RF-PLT-06: inactivar retira la sucursal (conserva su historia; la principal no se inactiva);
/// reactivarla cuenta otra vez para el tope del plan.
/// </summary>
public sealed class CambiarEstadoSucursalHandler(IPlataformaDbContext db)
{
    public async Task<Result<SucursalDto>> HandleAsync(Guid id, bool activa, CancellationToken ct)
    {
        var sucursal = await db.Sucursales.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sucursal is null) return Result.Failure<SucursalDto>(SucursalesErrores.NoEncontrada);
        if (sucursal.Activa == activa) return Result.Success(LecturaSucursales.Dto(sucursal));

        if (activa)
        {
            if (await LecturaSucursales.TopeAsync(db, sucursal.TenantId, ct) is { } tope) return Result.Failure<SucursalDto>(tope);
            sucursal.Activar();
        }
        else
        {
            try { sucursal.Desactivar(); }
            catch (DomainException ex) { return Result.Failure<SucursalDto>(SucursalesErrores.Datos(ex)); }
        }

        await db.SaveChangesAsync(ct);
        return Result.Success(LecturaSucursales.Dto(sucursal));
    }
}
