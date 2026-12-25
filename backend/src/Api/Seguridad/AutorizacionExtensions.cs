using Inventario.Plataforma.Application.Auth;
using Inventario.Plataforma.Domain.Seguridad;

namespace Inventario.Api.Seguridad;

internal static class AutorizacionExtensions
{
    /// <summary>Exige un permiso (claim "permiso"). El Super Admin pasa siempre.</summary>
    public static TBuilder RequirePermiso<TBuilder>(this TBuilder builder, string permiso)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy.RequireAssertion(ctx =>
            ctx.User.IsInRole(SesionService.RolSuperAdmin)
            || ctx.User.HasClaim(JwtTokenService.PermisoClaim, permiso)));

    /// <summary>Basta con uno de los permisos. El endpoint decide con <see cref="TienePermiso"/> qué parte entrega.</summary>
    public static TBuilder RequireAlgunPermiso<TBuilder>(this TBuilder builder, params string[] permisos)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy.RequireAssertion(ctx => permisos.Any(ctx.User.TienePermiso)));

    /// <summary>true si el usuario tiene el permiso (o es Super Admin). Para decidir qué datos mostrar.</summary>
    public static bool TienePermiso(this System.Security.Claims.ClaimsPrincipal user, string permiso)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.IsInRole(SesionService.RolSuperAdmin) || user.HasClaim(JwtTokenService.PermisoClaim, permiso);
    }

    /// <summary>Costo, margen y valor del inventario: solo con permiso; a los demás les llegan vacíos.</summary>
    public static bool VerCostos(this System.Security.Claims.ClaimsPrincipal user) => user.TienePermiso(Permisos.ProductosVerCostos);

    /// <summary>Ve las ventas, cajas y gastos de todos; sin el permiso, cada quien ve solo lo suyo.</summary>
    public static bool VeLoDeTodos(this System.Security.Claims.ClaimsPrincipal user) => user.TienePermiso(Permisos.CajaSupervisar);

    public static TBuilder RequireSuperAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy.RequireRole(SesionService.RolSuperAdmin));
}
