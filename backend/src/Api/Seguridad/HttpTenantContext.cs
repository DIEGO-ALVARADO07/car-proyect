using System.Security.Claims;
using Inventario.Plataforma.Application.Auth;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Seguridad;

/// <summary>
/// Lee la empresa (tenant) de la petición desde el token del usuario autenticado. Nunca desde
/// datos que envía el cliente (cuerpo, URL o encabezados). Sin usuario: TenantId null.
/// </summary>
internal sealed class HttpTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext
{
    public const string TenantClaim = "tenant_id";

    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public Guid? TenantId =>
        Guid.TryParse(User?.FindFirstValue(TenantClaim), out var tenantId) ? tenantId : null;

    public bool IsSuperAdmin => User?.IsInRole(SesionService.RolSuperAdmin) ?? false;
}
