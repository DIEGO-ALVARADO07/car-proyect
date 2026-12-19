using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Inventario.Notificaciones.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.Extensions.Options;

namespace Inventario.Notificaciones.Infrastructure.Envios;

/// <summary>
/// Credenciales de Twilio (secretos: user-secrets en desarrollo, variables de entorno en producción).
/// Plantillas: Content SID (HX…) aprobado por Meta para cada evento; la plantilla recibe la variable
/// {{1}} = título y {{2}} = mensaje (P-06: texto exacto pendiente).
/// </summary>
public sealed class OpcionesTwilio
{
    public const string Seccion = "Twilio";

    public string? AccountSid { get; set; }
    public string? AuthToken { get; set; }

    /// <summary>Remitente aprobado: "whatsapp:+57…".</summary>
    public string? NumeroWhatsapp { get; set; }

    public Dictionary<string, string> Plantillas { get; set; } = [];

    /// <summary>
    /// Dirección pública de la API (https://api.ejemplo.com). Con ella Twilio informa el estado de
    /// entrega (StatusCallback) y se valida la firma de sus webhooks.
    /// </summary>
    public string? UrlPublica { get; set; }

    public const string RutaEstado = "/api/v1/webhooks/twilio/estado";
    public const string RutaEntrante = "/api/v1/webhooks/twilio/entrante";
}

/// <summary>WhatsApp por la API REST de Twilio (Messages) con Content Templates.</summary>
public sealed class EnviadorWhatsAppTwilio(HttpClient http, IOptions<OpcionesTwilio> opciones) : IEnviadorWhatsApp
{
    private readonly OpcionesTwilio _opciones = opciones.Value;

    public bool Configurado =>
        !string.IsNullOrWhiteSpace(_opciones.AccountSid) && !string.IsNullOrWhiteSpace(_opciones.AuthToken)
        && !string.IsNullOrWhiteSpace(_opciones.NumeroWhatsapp);

    public bool TienePlantilla(string evento) =>
        _opciones.Plantillas.TryGetValue(evento, out var sid) && !string.IsNullOrWhiteSpace(sid);

    public async Task<ResultadoEnvio> EnviarAsync(string numero, MensajeSaliente mensaje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        if (NumeroWhatsapp(numero) is not { } destino) return ResultadoEnvio.Definitivo($"El número '{numero}' no es un celular válido.", true);

        var remitente = _opciones.NumeroWhatsapp!.StartsWith("whatsapp:", StringComparison.Ordinal)
            ? _opciones.NumeroWhatsapp
            : "whatsapp:" + _opciones.NumeroWhatsapp;
        var variables = JsonSerializer.Serialize(new Dictionary<string, string> { ["1"] = mensaje.Titulo, ["2"] = mensaje.Mensaje });
        var campos = new Dictionary<string, string>
        {
            ["To"] = "whatsapp:" + destino,
            ["From"] = remitente,
            ["ContentSid"] = _opciones.Plantillas[mensaje.Evento],
            ["ContentVariables"] = variables,
        };
        if (!string.IsNullOrWhiteSpace(_opciones.UrlPublica))
            campos["StatusCallback"] = _opciones.UrlPublica.TrimEnd('/') + OpcionesTwilio.RutaEstado;
        using var cuerpo = new FormUrlEncodedContent(campos);
        using var solicitud = new HttpRequestMessage(HttpMethod.Post,
            new Uri($"https://api.twilio.com/2010-04-01/Accounts/{_opciones.AccountSid}/Messages.json"))
        {
            Content = cuerpo,
        };
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_opciones.AccountSid}:{_opciones.AuthToken}")));

        HttpResponseMessage respuesta;
        try
        {
            respuesta = await http.SendAsync(solicitud, ct);
        }
        catch (HttpRequestException ex)
        {
            return ResultadoEnvio.Temporal($"Twilio no respondió: {ex.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return ResultadoEnvio.Temporal("Twilio no respondió a tiempo.");
        }

        using (respuesta)
        {
            var json = await respuesta.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (respuesta.IsSuccessStatusCode)
                return ResultadoEnvio.Ok(json.TryGetProperty("sid", out var sid) ? sid.GetString() : null);

            var detalle = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("message", out var m) ? m.GetString() : null;
            var codigo = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number
                ? c.GetInt32()
                : 0;
            var error = $"Twilio {(int)respuesta.StatusCode} ({codigo}): {detalle}";
            if (respuesta.StatusCode == HttpStatusCode.TooManyRequests || (int)respuesta.StatusCode >= 500) return ResultadoEnvio.Temporal(error);
            // 21211 / 21614 / 63003: el número no existe o no tiene WhatsApp.
            return ResultadoEnvio.Definitivo(error, codigo is 21211 or 21614 or 63003);
        }
    }

    /// <summary>Formato internacional E.164 (ver <see cref="Telefonos.E164"/>).</summary>
    public static string? NumeroWhatsapp(string? numero) => Telefonos.E164(numero);
}
