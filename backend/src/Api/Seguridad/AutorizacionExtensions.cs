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

    public static TBuilder RequireSuperAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy.RequireRole(SesionService.RolSuperAdmin));
}
