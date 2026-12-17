using System.Globalization;
using System.Security;
using System.Text;
using Inventario.Notificaciones.Infrastructure.Envios;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.Extensions.Options;

namespace Inventario.Api.Endpoints;

/// <summary>
/// Webhooks de Twilio (sin sesión; protegidos con la firma X-Twilio-Signature):
/// estado de entrega de cada WhatsApp (RF-NOT-07, RF-CAR-29) y respuestas del cliente "NO" o "BAJA" (RF-CAR-31).
/// </summary>
internal static class WebhooksEndpoints
{
    /// <summary>Respuestas con las que el cliente pide no recibir más mensajes.</summary>
    private static readonly HashSet<string> PalabrasBaja = new(StringComparer.Ordinal) { "NO", "BAJA", "STOP", "CANCELAR" };

    public static IEndpointRouteBuilder MapWebhooksEndpoints(this IEndpointRouteBuilder app)
    {
        var twilio = app.MapGroup("/api/v1/webhooks/twilio").WithTags("Webhooks").AllowAnonymous().DisableAntiforgery();

        twilio.MapPost("/estado", async (HttpRequest request, IOptions<OpcionesTwilio> opciones, IEnumerable<IEstadoWhatsApp> modulos,
                CancellationToken ct) =>
            {
                var form = await FormularioFirmadoAsync(request, opciones.Value, ct);
                if (form is null) return Results.StatusCode(StatusCodes.Status403Forbidden);

                var sid = form.GetValueOrDefault("MessageSid");
                EntregaWhatsApp? estado = form.GetValueOrDefault("MessageStatus") switch
                {
                    "sent" => EntregaWhatsApp.Enviado,
                    "delivered" => EntregaWhatsApp.Entregado,
                    "read" => EntregaWhatsApp.Leido,
                    "failed" or "undelivered" => EntregaWhatsApp.Fallido,
                    _ => null,
                };
                if (string.IsNullOrEmpty(sid) || estado is null) return Results.NoContent();

                var codigo = form.GetValueOrDefault("ErrorCode");
                var error = string.IsNullOrEmpty(codigo) ? null : $"Twilio {codigo}: {form.GetValueOrDefault("ErrorMessage")}".TrimEnd(' ', ':');
                foreach (var modulo in modulos)
                {
                    if (await modulo.ActualizarAsync(sid, estado.Value, error, ct)) break;
                }
                return Results.NoContent();
            })
            .WithSummary("Twilio informa si un WhatsApp se envió, se entregó, se leyó o falló");

        twilio.MapPost("/entrante", async (HttpRequest request, IOptions<OpcionesTwilio> opciones, IBajaWhatsApp baja, CancellationToken ct) =>
            {
                var form = await FormularioFirmadoAsync(request, opciones.Value, ct);
                if (form is null) return Results.StatusCode(StatusCodes.Status403Forbidden);

                var texto = Normalizar(form.GetValueOrDefault("Body"));
                if (!PalabrasBaja.Contains(texto) || Telefonos.E164(form.GetValueOrDefault("From")) is not { } numero)
                    return Results.Text("<Response/>", "text/xml", Encoding.UTF8);

                await baja.DarDeBajaAsync(numero, ct);
                return Results.Text(
                    $"<Response><Message>{SecurityElement.Escape("Listo. No te enviaremos más recordatorios de pago por WhatsApp.")}</Message></Response>",
                    "text/xml", Encoding.UTF8);
            })
            .WithSummary("Mensajes que responde el cliente: \"NO\" o \"BAJA\" quita su autorización de WhatsApp (RF-CAR-31)");

        return app;
    }

    /// <summary>
    /// Lee el formulario y valida la firma con el Auth Token. La URL firmada es la pública configurada
    /// (Twilio:UrlPublica) o, si no hay, la de la petición. null = no viene de Twilio.
    /// </summary>
    private static async Task<Dictionary<string, string>?> FormularioFirmadoAsync(HttpRequest request, OpcionesTwilio opciones, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(opciones.AuthToken) || !request.HasFormContentType) return null;

        var form = await request.ReadFormAsync(ct);
        var parametros = form.SelectMany(campo => campo.Value.Select(valor => new KeyValuePair<string, string>(campo.Key, valor ?? ""))).ToList();
        var baseUrl = string.IsNullOrWhiteSpace(opciones.UrlPublica)
            ? $"{request.Scheme}://{request.Host}{request.PathBase}"
            : opciones.UrlPublica.TrimEnd('/');
        var url = baseUrl + request.Path + request.QueryString;
        if (!FirmaTwilio.EsValida(url, parametros, opciones.AuthToken, request.Headers["X-Twilio-Signature"].ToString())) return null;

        return form.ToDictionary(campo => campo.Key, campo => campo.Value.ToString(), StringComparer.Ordinal);
    }

    /// <summary>"Baja.", " no " → "BAJA", "NO" (sin tildes, signos ni espacios).</summary>
    private static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var sinTildes = texto.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetter(c));
        return new string([.. sinTildes]).ToUpperInvariant();
    }
}
