using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Inventario.Notificaciones.Application;
using Microsoft.Extensions.Options;

namespace Inventario.Notificaciones.Infrastructure.Envios;

/// <summary>
/// Cuenta de servicio de Firebase (secreto): el JSON completo que se descarga de la consola, en
/// <see cref="CuentaServicioJson"/> o en un archivo (<see cref="CuentaServicioRuta"/>).
/// </summary>
public sealed class OpcionesFirebase
{
    public const string Seccion = "Firebase";

    public string? CuentaServicioJson { get; set; }
    public string? CuentaServicioRuta { get; set; }

    /// <summary>Configuración de la app web de Firebase, para el push en el navegador (no es secreta).</summary>
    public OpcionesFirebaseWeb Web { get; set; } = new();
}

/// <summary>
/// Datos de la app web registrada en Firebase y la clave pública Web Push (VAPID). Los recibe cualquier
/// navegador, así que no son secretos; van junto a la cuenta de servicio para configurarlos en un solo lugar.
/// </summary>
public sealed class OpcionesFirebaseWeb
{
    public string? ApiKey { get; set; }
    public string? AuthDomain { get; set; }
    public string? ProjectId { get; set; }
    public string? MessagingSenderId { get; set; }
    public string? AppId { get; set; }
    public string? VapidKey { get; set; }
}

/// <summary>
/// Lo que la web necesita para pedir el token de push. <see cref="Activo"/> = false si falta la
/// configuración web o la cuenta de servicio (sin ella la API no podría enviar): la web no lo ofrece.
/// </summary>
public sealed record ConfiguracionPushWeb(
    bool Activo, string? ApiKey, string? AuthDomain, string? ProjectId, string? MessagingSenderId, string? AppId, string? VapidKey)
{
    public static ConfiguracionPushWeb Desde(OpcionesFirebaseWeb? web, bool envioConfigurado)
    {
        var completa = web is not null
            && !string.IsNullOrWhiteSpace(web.ApiKey) && !string.IsNullOrWhiteSpace(web.ProjectId)
            && !string.IsNullOrWhiteSpace(web.MessagingSenderId) && !string.IsNullOrWhiteSpace(web.AppId)
            && !string.IsNullOrWhiteSpace(web.VapidKey);
        return completa && envioConfigurado
            ? new(true, web!.ApiKey, web.AuthDomain, web.ProjectId, web.MessagingSenderId, web.AppId, web.VapidKey)
            : new(false, null, null, null, null, null, null);
    }
}

/// <summary>Datos de la cuenta de servicio que se usan para pedir el token de acceso.</summary>
internal sealed record CuentaServicio(string ProjectId, string ClientEmail, string PrivateKey, string TokenUri)
{
    public static CuentaServicio? Leer(OpcionesFirebase opciones)
    {
        var json = !string.IsNullOrWhiteSpace(opciones.CuentaServicioJson) ? opciones.CuentaServicioJson
            : !string.IsNullOrWhiteSpace(opciones.CuentaServicioRuta) && File.Exists(opciones.CuentaServicioRuta)
                ? File.ReadAllText(opciones.CuentaServicioRuta)
                : null;
        if (json is null) return null;

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        string? Texto(string nombre) => raiz.TryGetProperty(nombre, out var v) ? v.GetString() : null;
        return Texto("project_id") is { } proyecto && Texto("client_email") is { } email && Texto("private_key") is { } llave
            ? new CuentaServicio(proyecto, email, llave, Texto("token_uri") ?? "https://oauth2.googleapis.com/token")
            : null;
    }
}

/// <summary>
/// Token OAuth 2.0 de la cuenta de servicio (dura una hora): se firma un JWT RS256 con la llave
/// privada y se cambia en Google por un token de acceso. Se reutiliza hasta un minuto antes de vencer.
/// </summary>
public sealed class CredencialFirebase(IHttpClientFactory fabrica, IOptions<OpcionesFirebase> opciones, TimeProvider clock) : IDisposable
{
    private const string Alcance = "https://www.googleapis.com/auth/firebase.messaging";

    private readonly Lazy<CuentaServicio?> _cuenta = new(() => CuentaServicio.Leer(opciones.Value));
    private readonly SemaphoreSlim _candado = new(1, 1);
    private string? _token;
    private DateTimeOffset _vence;

    internal CuentaServicio? Cuenta => _cuenta.Value;

    public async Task<string> TokenAsync(CancellationToken ct)
    {
        var cuenta = Cuenta ?? throw new InvalidOperationException("Firebase no está configurado.");
        await _candado.WaitAsync(ct);
        try
        {
            var ahora = clock.GetUtcNow();
            if (_token is not null && ahora < _vence.AddMinutes(-1)) return _token;

            using var http = fabrica.CreateClient(nameof(CredencialFirebase));
            using var cuerpo = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = Jwt(cuenta, ahora),
            });
            using var respuesta = await http.PostAsync(new Uri(cuenta.TokenUri), cuerpo, ct);
            var json = await respuesta.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (!respuesta.IsSuccessStatusCode || !json.TryGetProperty("access_token", out var token))
                throw new HttpRequestException($"Google no entregó el token de Firebase ({(int)respuesta.StatusCode}).");

            _token = token.GetString();
            _vence = ahora.AddSeconds(json.TryGetProperty("expires_in", out var segundos) ? segundos.GetInt32() : 3600);
            return _token!;
        }
        finally
        {
            _candado.Release();
        }
    }

    public void Dispose() => _candado.Dispose();

    private static string Jwt(CuentaServicio cuenta, DateTimeOffset ahora)
    {
        var encabezado = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
        var emitido = ahora.ToUnixTimeSeconds();
        var datos = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = cuenta.ClientEmail, scope = Alcance, aud = cuenta.TokenUri, iat = emitido, exp = emitido + 3600,
        }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(cuenta.PrivateKey);
        var firma = rsa.SignData(Encoding.ASCII.GetBytes($"{encabezado}.{datos}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{encabezado}.{datos}.{Base64Url(firma)}";
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>Push por la API HTTP v1 de Firebase Cloud Messaging (Android y navegador).</summary>
public sealed class EnviadorPushFcm(HttpClient http, CredencialFirebase credencial) : IEnviadorPush
{
    public bool Configurado => credencial.Cuenta is not null;

    public async Task<ResultadoEnvio> EnviarAsync(string token, MensajeSaliente mensaje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        var cuenta = credencial.Cuenta!;
        HttpResponseMessage respuesta;
        try
        {
            using var solicitud = new HttpRequestMessage(HttpMethod.Post,
                new Uri($"https://fcm.googleapis.com/v1/projects/{cuenta.ProjectId}/messages:send"))
            {
                Content = JsonContent.Create(new
                {
                    message = new
                    {
                        token,
                        notification = new { title = mensaje.Titulo, body = mensaje.Mensaje },
                        data = mensaje.Datos,
                        android = new { priority = "high" },
                    },
                }),
            };
            solicitud.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", await credencial.TokenAsync(ct));
            respuesta = await http.SendAsync(solicitud, ct);
        }
        catch (HttpRequestException ex)
        {
            return ResultadoEnvio.Temporal($"Firebase no respondió: {ex.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return ResultadoEnvio.Temporal("Firebase no respondió a tiempo.");
        }

        using (respuesta)
        {
            var texto = await respuesta.Content.ReadAsStringAsync(ct);
            if (respuesta.IsSuccessStatusCode)
            {
                using var ok = JsonDocument.Parse(texto);
                return ResultadoEnvio.Ok(ok.RootElement.TryGetProperty("name", out var nombre) ? nombre.GetString() : null);
            }

            var error = $"Firebase {(int)respuesta.StatusCode}: {(texto.Length > 300 ? texto[..300] : texto)}";
            if (respuesta.StatusCode == HttpStatusCode.TooManyRequests || (int)respuesta.StatusCode >= 500) return ResultadoEnvio.Temporal(error);
            // UNREGISTERED (404) o token mal formado: la app se desinstaló o el token cambió.
            var tokenInvalido = respuesta.StatusCode == HttpStatusCode.NotFound
                || texto.Contains("UNREGISTERED", StringComparison.Ordinal)
                || (respuesta.StatusCode == HttpStatusCode.BadRequest && texto.Contains("registration token", StringComparison.OrdinalIgnoreCase));
            return ResultadoEnvio.Definitivo(error, tokenInvalido);
        }
    }
}
