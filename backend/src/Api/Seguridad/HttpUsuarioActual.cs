using System.Security.Claims;
using Inventario.SharedKernel.Application;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Inventario.Api.Seguridad;

/// <summary>Lee el usuario de la petición desde el claim "sub" del token.</summary>
internal sealed class HttpUsuarioActual(IHttpContextAccessor httpContextAccessor) : IUsuarioActual
{
    public Guid? UsuarioId =>
        Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id)
            ? id
            : null;
}
