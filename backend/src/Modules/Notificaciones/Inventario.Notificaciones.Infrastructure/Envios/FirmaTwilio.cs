using System.Security.Cryptography;
using System.Text;

namespace Inventario.Notificaciones.Infrastructure.Envios;

/// <summary>
/// Firma de los webhooks de Twilio (encabezado X-Twilio-Signature): HMAC-SHA1 con el Auth Token
/// sobre la URL completa seguida de cada parámetro del formulario (nombre y valor) en orden
/// alfabético. Sin firma válida el webhook se rechaza: nadie más puede marcar mensajes ni dar de baja.
/// </summary>
public static class FirmaTwilio
{
    public static string Calcular(string url, IEnumerable<KeyValuePair<string, string>> parametros, string authToken)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        var datos = new StringBuilder(url);
        foreach (var (nombre, valor) in parametros.OrderBy(p => p.Key, StringComparer.Ordinal).ThenBy(p => p.Value, StringComparer.Ordinal))
            datos.Append(nombre).Append(valor);
#pragma warning disable CA5350 // SHA-1 lo exige el protocolo de firma de Twilio; no se usa para nada más.
        var firma = HMACSHA1.HashData(Encoding.UTF8.GetBytes(authToken), Encoding.UTF8.GetBytes(datos.ToString()));
#pragma warning restore CA5350
        return Convert.ToBase64String(firma);
    }

    public static bool EsValida(string url, IEnumerable<KeyValuePair<string, string>> parametros, string authToken, string? firma)
    {
        if (string.IsNullOrEmpty(firma)) return false;
        var esperada = Encoding.ASCII.GetBytes(Calcular(url, parametros, authToken));
        return CryptographicOperations.FixedTimeEquals(esperada, Encoding.ASCII.GetBytes(firma));
    }
}
