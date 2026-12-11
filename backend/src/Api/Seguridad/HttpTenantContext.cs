using System.Security.Claims;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Seguridad;

/// <summary>
/// Lee la empresa (tenant) de la petición desde el token del usuario autenticado.
/// Mientras no exista el login, no hay usuario: TenantId es null y los filtros no devuelven datos.
/// </summary>
internal sealed class HttpTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext
{
    public const string TenantClaim = "tenant_id";
    public const string SuperAdminRole = "SuperAdmin";

    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public Guid? TenantId =>
        Guid.TryParse(User?.FindFirstValue(TenantClaim), out var tenantId) ? tenantId : null;

    public bool IsSuperAdmin => User?.IsInRole(SuperAdminRole) ?? false;
}
