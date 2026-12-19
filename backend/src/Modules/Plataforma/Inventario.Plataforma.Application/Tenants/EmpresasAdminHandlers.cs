using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Tenants;

/// <param name="Usuarios">Invitados, activos y bloqueados (los que cuentan para el tope del plan).</param>
public sealed record EmpresaResumenDto(
    Guid Id, string NombreComercial, string? Nit, string Plan, EstadoTenant Estado, string? EmailContacto, string? TelefonoContacto,
    int Usuarios, int? MaxUsuarios, int SucursalesActivas, int? MaxSucursales, DateTimeOffset CreadoEn);

/// <summary>RF-PLT-13 (parte): empresas de la plataforma con su plan, estado, usuarios y sucursales.</summary>
public sealed class ListarEmpresasHandler(IPlataformaDbContext db, ITenantContext tenant)
{
    public async Task<List<EmpresaResumenDto>> HandleAsync(string? buscar, EstadoTenant? estado, CancellationToken ct, Guid? id = null)
    {
        using var sistema = tenant.ElevarAccesoSistema();
        var consulta = db.Tenants.AsNoTracking();
        if (id is { } empresaId) consulta = consulta.Where(t => t.Id == empresaId);
        if (estado is { } e) consulta = consulta.Where(t => t.Estado == e);
        var empresas = await consulta
            .OrderBy(t => t.NombreComercial)
            .Select(t => new EmpresaResumenDto(
                t.Id, t.NombreComercial, t.Nit,
                db.Planes.Where(p => p.Id == t.PlanId).Select(p => p.Codigo).FirstOrDefault() ?? "",
                t.Estado, t.EmailContacto, t.TelefonoContacto,
                db.Usuarios.Count(u => u.TenantId == t.Id && u.Estado != EstadoUsuario.Inactivo),
                db.Planes.Where(p => p.Id == t.PlanId).Select(p => p.MaxUsuarios).FirstOrDefault(),
                db.Sucursales.Count(s => s.TenantId == t.Id && s.Activa),
                db.Planes.Where(p => p.Id == t.PlanId).Select(p => p.MaxSucursales).FirstOrDefault(),
                t.CreadoEn))
            .ToListAsync(ct);

        // Pocas empresas: el filtro por texto (sin tildes ni mayúsculas) se hace en memoria.
        if (string.IsNullOrWhiteSpace(buscar)) return empresas;
        var texto = Texto.Clave(buscar);
        return [.. empresas.Where(e => Texto.Clave(e.NombreComercial).Contains(texto, StringComparison.Ordinal)
            || (e.Nit?.Contains(buscar.Trim(), StringComparison.Ordinal) ?? false))];
    }
}

/// <summary>
/// RF-PLT-03: suspendida, nadie de la empresa inicia sesión ni renueva la sesión (se cierran las
/// abiertas; el token de acceso vence en máximo 15 minutos) y no corren sus tareas programadas. Los
/// datos se conservan; al reactivarla todo vuelve a funcionar.
/// </summary>
public sealed class CambiarEstadoEmpresaHandler(IPlataformaDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<EmpresaResumenDto>> HandleAsync(Guid id, bool suspender, CancellationToken ct)
    {
        using var sistema = tenant.ElevarAccesoSistema();
        var empresa = await db.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (empresa is null) return Result.Failure<EmpresaResumenDto>(AppError.NotFound("empresa.no_encontrada", "La empresa no existe."));

        var ahora = clock.GetUtcNow();
        try
        {
            if (suspender) empresa.Suspender(ahora);
            else empresa.Reactivar(ahora);
        }
        catch (DomainException ex)
        {
            return Result.Failure<EmpresaResumenDto>(AppError.Conflict("empresa.estado", ex.Message));
        }

        if (suspender)
        {
            var sesiones = await db.RefreshTokens
                .Where(r => r.RevocadoEn == null && db.Usuarios.Any(u => u.Id == r.UsuarioId && u.TenantId == id)).ToListAsync(ct);
            sesiones.ForEach(r => r.Revocar(ahora));
        }
        await db.SaveChangesAsync(ct);

        return Result.Success((await new ListarEmpresasHandler(db, tenant).HandleAsync(null, null, ct, id)).Single());
    }
}
