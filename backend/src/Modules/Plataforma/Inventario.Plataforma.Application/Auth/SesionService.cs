using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Auth;

public sealed record AuthTokens(
    string AccessToken,
    DateTimeOffset AccessTokenExpiraEn,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiraEn,
    UsuarioSesionDto Usuario);

/// <summary>Quién inició sesión y qué puede hacer: la web arma el menú con esto, sin otra petición.</summary>
public sealed record UsuarioSesionDto(
    Guid Id, string Nombre, string Email, Guid? TenantId, List<string> Roles, List<string> Permisos);

/// <summary>
/// Arma la sesión de un usuario ya validado: token de acceso con roles/permisos y token de renovación.
/// Debe usarse dentro de una operación elevada (<see cref="ITenantContext.ElevarAccesoSistema"/>).
/// </summary>
public sealed class SesionService(IPlataformaDbContext db, ITokenService tokens, TimeProvider clock)
{
    public const string RolSuperAdmin = "SuperAdmin";

    /// <summary>La empresa del usuario debe estar activa (RF-PLT-03).</summary>
    public async Task<AppError?> ValidarEmpresaAsync(Usuario usuario, CancellationToken ct)
    {
        if (usuario.TenantId is null) return null;

        // Se llama dentro de una operación elevada (login / renovar sesión).
        var estado = await db.Tenants
            .Where(t => t.Id == usuario.TenantId)
            .Select(t => (EstadoTenant?)t.Estado)
            .FirstOrDefaultAsync(ct);

        return estado == EstadoTenant.Activo
            ? null
            : AppError.Forbidden("auth.empresa_inactiva", "La empresa está suspendida. Comunícate con soporte.");
    }

    public async Task<(AuthTokens Tokens, RefreshToken Entidad)> CrearAsync(
        Usuario usuario, string? ip, string? userAgent, CancellationToken ct)
    {
        var rolIds = usuario.Roles.Select(r => r.RolId).ToList();
        var roles = await db.Roles
            .Where(r => rolIds.Contains(r.Id))
            .ToListAsync(ct);

        var permisoIds = roles.SelectMany(r => r.Permisos).Select(p => p.PermisoId).Distinct().ToList();
        var permisos = await db.Permisos
            .Where(p => permisoIds.Contains(p.Id))
            .Select(p => p.Codigo)
            .ToListAsync(ct);

        var codigosRol = roles.Select(r => r.Codigo).ToList();
        if (usuario.EsSuperAdmin) codigosRol.Add(RolSuperAdmin);

        var access = tokens.CreateAccessToken(new TokenSubject(
            usuario.Id, usuario.Email, usuario.Nombre, usuario.TenantId, usuario.EsSuperAdmin, codigosRol, permisos));

        var ahora = clock.GetUtcNow();
        var refreshPlano = tokens.GenerateRefreshToken();
        var refresh = RefreshToken.Crear(
            usuario.Id, tokens.HashRefreshToken(refreshPlano), ahora, tokens.RefreshTokenLifetime, ip, userAgent);
        db.RefreshTokens.Add(refresh);

        return (new AuthTokens(access.Token, access.ExpiraEn, refreshPlano, refresh.ExpiraEn,
            new UsuarioSesionDto(usuario.Id, usuario.Nombre, usuario.Email, usuario.TenantId, codigosRol, permisos)), refresh);
    }
}
