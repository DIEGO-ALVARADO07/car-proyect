using Inventario.SharedKernel.Application;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace Inventario.SharedKernel.Infrastructure.Correo;

/// <summary>
/// Credenciales SMTP (sección "Email"). Con Gmail: cuenta con verificación en dos pasos y una
/// contraseña de aplicación de 16 caracteres. SmtpUser y SmtpPassword son SECRETOS.
/// </summary>
public sealed class OpcionesCorreo
{
    public const string Seccion = "Email";

    public string SmtpHost { get; set; } = "smtp.gmail.com";

    /// <summary>587 = STARTTLS; 465 = SSL directo.</summary>
    public int SmtpPort { get; set; } = 587;
    public string? SmtpUser { get; set; }
    public string? SmtpPassword { get; set; }

    /// <summary>Dirección que aparece como remitente; por defecto, la cuenta SMTP.</summary>
    public string? Remitente { get; set; }
    public string NombreRemitente { get; set; } = "Inventario";
}

/// <summary>Correo por SMTP con MailKit. Un error se registra y devuelve false: nunca tumba la operación.</summary>
public sealed partial class EnviadorCorreoSmtp(OpcionesCorreo opciones, ILogger<EnviadorCorreoSmtp> log) : IEnviadorCorreo
{
    public bool Configurado => !string.IsNullOrWhiteSpace(opciones.SmtpUser) && !string.IsNullOrWhiteSpace(opciones.SmtpPassword);

    public async Task<bool> EnviarAsync(CorreoSaliente correo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(correo);
        if (!Configurado) return false;
        var usuario = opciones.SmtpUser!;

        using var mensaje = new MimeMessage();
        mensaje.From.Add(new MailboxAddress(opciones.NombreRemitente, opciones.Remitente ?? usuario));
        mensaje.To.Add(new MailboxAddress(correo.NombrePara ?? correo.Para, correo.Para));
        mensaje.Subject = correo.Asunto;
        mensaje.Body = new BodyBuilder { HtmlBody = correo.Html, TextBody = correo.Texto }.ToMessageBody();

        try
        {
            using var smtp = new SmtpClient { Timeout = 20_000 };
            var seguridad = opciones.SmtpPort == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
            await smtp.ConnectAsync(opciones.SmtpHost, opciones.SmtpPort, seguridad, ct);
            await smtp.AuthenticateAsync(usuario, opciones.SmtpPassword!, ct);
            await smtp.SendAsync(new SendRequest(mensaje), ct);
            await smtp.DisconnectAsync(true, ct);
            return true;
        }
#pragma warning disable CA1031 // Un correo que no sale se informa a quien llama; la operación sigue.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            CorreoFallido(log, ex, correo.Asunto);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo enviar el correo \"{Asunto}\"")]
    private static partial void CorreoFallido(ILogger logger, Exception ex, string asunto);
}
