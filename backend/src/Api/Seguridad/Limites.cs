using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Inventario.Api.Seguridad;

/// <summary>RNF-SEG-06: a quién se le cuentan las peticiones.</summary>
internal static class Limites
{
    /// <summary>Endpoints que reciben o generan archivos (Excel de hasta 50.000 filas): cuestan mucho más que una consulta.</summary>
    public const string Archivos = "archivos";

    /// <summary>El usuario de la sesión o, sin sesión, la IP.</summary>
    public static string Quien(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return http.User.FindFirstValue(JwtRegisteredClaimNames.Sub) is { } usuario
            ? $"usuario:{usuario}"
            : $"ip:{http.Connection.RemoteIpAddress}";
    }
}
