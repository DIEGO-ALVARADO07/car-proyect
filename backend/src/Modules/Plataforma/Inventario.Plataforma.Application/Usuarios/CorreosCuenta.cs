using System.Globalization;
using System.Net;
using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Usuarios;

/// <summary>Dirección de la aplicación web, donde están las pantallas "activar cuenta" y "restablecer contraseña".</summary>
public sealed record EnlacesCuenta(string UrlWeb)
{
    public string Activar(string token) => $"{UrlWeb.TrimEnd('/')}/activar-cuenta?token={Uri.EscapeDataString(token)}";

    public string Restablecer(string token) => $"{UrlWeb.TrimEnd('/')}/restablecer-contrasena?token={Uri.EscapeDataString(token)}";
}

/// <summary>Crea un enlace de un solo uso: guarda su hash, anula los anteriores del mismo tipo y devuelve el token plano.</summary>
public sealed class EmisorTokensCuenta(IPlataformaDbContext db, ITokenService tokens)
{
    public async Task<string> EmitirAsync(Guid usuarioId, TipoTokenCuenta tipo, DateTimeOffset ahora, CancellationToken ct)
    {
        var anteriores = await db.TokensCuenta
            .Where(t => t.UsuarioId == usuarioId && t.Tipo == tipo && t.UsadoEn == null).ToListAsync(ct);
        anteriores.ForEach(t => t.Usar(ahora));

        var plano = tokens.GenerateRefreshToken();
        db.TokensCuenta.Add(TokenCuenta.Crear(usuarioId, tipo, tokens.HashRefreshToken(plano), ahora));
        return plano;
    }

    /// <summary>El token vigente de ese tipo (sin usar ni vencido), o null.</summary>
    public Task<TokenCuenta?> BuscarValidoAsync(string? plano, TipoTokenCuenta tipo, DateTimeOffset ahora, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(plano)) return Task.FromResult<TokenCuenta?>(null);
        var hash = tokens.HashRefreshToken(plano);
        return db.TokensCuenta.FirstOrDefaultAsync(t => t.TokenHash == hash && t.Tipo == tipo && t.UsadoEn == null && t.ExpiraEn > ahora, ct);
    }
}

/// <summary>Textos de los correos de la cuenta (RF-PLT-08 y 17). Todo lo que viene del usuario se escapa.</summary>
public static class CorreosCuenta
{
    public static CorreoSaliente Invitacion(string para, string nombre, string empresa, string enlace)
    {
        var horas = TokenCuenta.DuracionInvitacion.TotalHours.ToString("0", CultureInfo.InvariantCulture);
        var texto = $"Hola, {nombre}.\n\n{empresa} te invitó al sistema de inventario y ventas. Para entrar, crea tu contraseña aquí "
            + $"(el enlace vence en {horas} horas y sirve una sola vez):\n\n{enlace}\n\nSi no esperabas este correo, ignóralo.";
        var html = Plantilla(
            $"Hola, {WebUtility.HtmlEncode(nombre)}.",
            $"<strong>{WebUtility.HtmlEncode(empresa)}</strong> te invitó al sistema de inventario y ventas. Para entrar, crea tu contraseña.",
            "Crear mi contraseña", enlace,
            $"El enlace vence en {horas} horas y sirve una sola vez. Si no esperabas este correo, ignóralo.");
        return new CorreoSaliente(para, nombre, $"{empresa} te invitó: crea tu contraseña", html, texto);
    }

    public static CorreoSaliente Recuperacion(string para, string nombre, string enlace)
    {
        var minutos = TokenCuenta.DuracionRecuperacion.TotalMinutes.ToString("0", CultureInfo.InvariantCulture);
        var texto = $"Hola, {nombre}.\n\nPediste restablecer tu contraseña. Crea una nueva aquí (el enlace vence en {minutos} minutos "
            + $"y sirve una sola vez):\n\n{enlace}\n\nSi no fuiste tú, ignora este correo: tu contraseña no cambia.";
        var html = Plantilla(
            $"Hola, {WebUtility.HtmlEncode(nombre)}.",
            "Pediste restablecer tu contraseña.",
            "Crear una contraseña nueva", enlace,
            $"El enlace vence en {minutos} minutos y sirve una sola vez. Si no fuiste tú, ignora este correo: tu contraseña no cambia.");
        return new CorreoSaliente(para, nombre, "Restablece tu contraseña", html, texto);
    }

    private static string Plantilla(string saludo, string cuerpo, string boton, string enlace, string nota)
    {
        var url = WebUtility.HtmlEncode(enlace);
        return $"""
            <!doctype html>
            <html lang="es"><body style="margin:0;padding:24px;background:#f5f5f5;font-family:Arial,sans-serif;color:#1f2937">
            <div style="max-width:520px;margin:auto;background:#ffffff;border-radius:8px;padding:28px">
            <p style="font-size:16px;margin:0 0 12px">{saludo}</p>
            <p style="font-size:15px;line-height:1.5;margin:0 0 24px">{cuerpo}</p>
            <p style="margin:0 0 24px"><a href="{url}" style="background:#3f51b5;color:#ffffff;padding:12px 20px;border-radius:6px;text-decoration:none;font-weight:bold">{boton}</a></p>
            <p style="font-size:13px;color:#6b7280;line-height:1.5;margin:0 0 8px">{nota}</p>
            <p style="font-size:12px;color:#9ca3af;word-break:break-all;margin:0">{url}</p>
            </div></body></html>
            """;
    }
}
