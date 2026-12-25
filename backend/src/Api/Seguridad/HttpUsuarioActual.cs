using System.Security.Claims;
using Inventario.SharedKernel.Application;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Inventario.Api.Seguridad;

/// <summary>
/// El usuario de la petición, desde el claim "sub" del token; en un trabajo en segundo plano, quien lo pidió.
/// </summary>
internal sealed class HttpUsuarioActual(IHttpContextAccessor httpContextAccessor, ContextoTrabajo trabajo) : IUsuarioActual
{
    public Guid? UsuarioId => httpContextAccessor.HttpContext is not { } http
        ? trabajo.UsuarioId
        : Guid.TryParse(http.User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;
}
