using Inventario.Plataforma.Application.Auth;

namespace Inventario.Api.Seguridad;

internal static class AutorizacionExtensions
{
    /// <summary>Exige un permiso (claim "permiso"). El Super Admin pasa siempre.</summary>
    public static TBuilder RequirePermiso<TBuilder>(this TBuilder builder, string permiso)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy.RequireAssertion(ctx =>
            ctx.User.IsInRole(SesionService.RolSuperAdmin)
            || ctx.User.HasClaim(JwtTokenService.PermisoClaim, permiso)));

    /// <summary>true si el usuario tiene el permiso (o es Super Admin). Para decidir qué datos mostrar.</summary>
    public static bool TienePermiso(this System.Security.Claims.ClaimsPrincipal user, string permiso)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.IsInRole(SesionService.RolSuperAdmin) || user.HasClaim(JwtTokenService.PermisoClaim, permiso);
    }

    public static TBuilder RequireSuperAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy.RequireRole(SesionService.RolSuperAdmin));
}
