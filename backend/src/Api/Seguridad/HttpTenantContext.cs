using System.Security.Claims;
using Inventario.Plataforma.Application.Auth;
using Inventario.SharedKernel.Application;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Inventario.Api.Seguridad;

/// <summary>
/// Lee la empresa (tenant) de la petición desde el token del usuario autenticado. Nunca desde
/// datos que envía el cliente (cuerpo, URL o encabezados). Sin usuario: TenantId null. También
/// dice quién hace el cambio y desde qué IP para la bitácora de auditoría (RF-AUD-01).
/// </summary>
internal sealed class HttpTenantContext(IHttpContextAccessor httpContextAccessor, ContextoTrabajo trabajo) : TenantContextBase, IContextoAuditoria
{
    public const string TenantClaim = "tenant_id";

    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    /// <summary>En una petición, la empresa del token; en un trabajo en segundo plano, la que fija el trabajo.</summary>
    public override Guid? TenantId => httpContextAccessor.HttpContext is null
        ? trabajo.TenantId
        : Guid.TryParse(User?.FindFirstValue(TenantClaim), out var tenantId) ? tenantId : null;

    public override bool IsSuperAdmin => User?.IsInRole(SesionService.RolSuperAdmin) ?? false;

    public Guid? UsuarioId => httpContextAccessor.HttpContext is null
        ? trabajo.UsuarioId
        : Guid.TryParse(User?.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;

    /// <summary>Todavía no hay modo soporte: el Super Admin actúa con su propio usuario.</summary>
    public Guid? ImpersonadoPor => null;

    public string? Ip => httpContextAccessor.HttpContext is { } http ? http.Connection.RemoteIpAddress?.ToString() : trabajo.Ip;
}
