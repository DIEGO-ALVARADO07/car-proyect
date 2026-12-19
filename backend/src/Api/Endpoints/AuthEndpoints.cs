using System.Security.Claims;
using Inventario.Api.Seguridad;
using Inventario.Plataforma.Application.Auth;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Inventario.Api.Endpoints;

internal static class AuthEndpoints
{
    public const string LoginRateLimitPolicy = "login";

    /// <summary>Renovar la sesión: más holgado que el login (no se puede adivinar un token de renovación).</summary>
    public const string RenovacionRateLimitPolicy = "renovacion";

    public sealed record LoginRequest(string Email, string Password);
    public sealed record RefreshRequest(string RefreshToken);
    public sealed record ActivarRequest(string? Token, string? Password);
    public sealed record RecuperarRequest(string? Email);
    public sealed record CambiarPasswordRequest(string? PasswordActual, string? PasswordNueva);
    public sealed record UsuarioActualResponse(
        Guid Id, string Nombre, string Email, Guid? TenantId, IEnumerable<string> Roles, IEnumerable<string> Permisos);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").WithTags("Autenticación");

        group.MapPost("/login", async (LoginRequest request, HttpContext http, LoginHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(
                    new LoginCommand(request.Email, request.Password, Ip(http), UserAgent(http)), ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitPolicy)
            .WithSummary("Iniciar sesión con correo y contraseña");

        group.MapPost("/refresh", async (RefreshRequest request, HttpContext http, RefreshHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(
                    new RefreshCommand(request.RefreshToken, Ip(http), UserAgent(http)), ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .AllowAnonymous()
            .RequireRateLimiting(RenovacionRateLimitPolicy)
            .WithSummary("Renovar la sesión (rota el token de renovación)");

        group.MapPost("/logout", async (RefreshRequest request, LogoutHandler handler, CancellationToken ct) =>
            {
                await handler.HandleAsync(request.RefreshToken, ct);
                return Results.NoContent();
            })
            .AllowAnonymous()
            .WithSummary("Cerrar sesión (revoca el token de renovación)");

        group.MapPost("/activar", async (ActivarRequest r, HttpContext http, ActivarCuentaHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(r.Token, r.Password, Ip(http), UserAgent(http), ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitPolicy)
            .WithSummary("El usuario invitado crea su contraseña con el enlace del correo y queda con la sesión iniciada (RF-PLT-17)");

        group.MapPost("/recuperar", async (RecuperarRequest r, SolicitarRecuperacionHandler handler, CancellationToken ct) =>
            {
                await handler.HandleAsync(r.Email, ct);
                return Results.NoContent();
            })
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitPolicy)
            .WithSummary("Olvidé mi contraseña: si el correo es de un usuario activo, le llega un enlace de 1 hora (siempre responde igual) (RF-PLT-08)");

        group.MapPost("/restablecer", async (ActivarRequest r, RestablecerPasswordHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(r.Token, r.Password, ct);
                return result.IsSuccess ? Results.NoContent() : result.Error!.ToProblem();
            })
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitPolicy)
            .WithSummary("Contraseña nueva con el enlace de recuperación; cierra todas las sesiones (RF-PLT-08)");

        group.MapPost("/cambiar-password", async (CambiarPasswordRequest r, CambiarPasswordHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(r.PasswordActual, r.PasswordNueva, ct);
                return result.IsSuccess ? Results.NoContent() : result.Error!.ToProblem();
            })
            .RequireAuthorization()
            .RequireRateLimiting(LoginRateLimitPolicy)
            .WithSummary("Cambiar mi contraseña con la actual; cierra mis sesiones");

        group.MapGet("/yo", (ClaimsPrincipal user) => Results.Ok(new UsuarioActualResponse(
                Guid.Parse(user.FindFirstValue(JwtRegisteredClaimNames.Sub)!),
                user.FindFirstValue(JwtRegisteredClaimNames.Name) ?? string.Empty,
                user.FindFirstValue(JwtRegisteredClaimNames.Email) ?? string.Empty,
                Guid.TryParse(user.FindFirstValue(HttpTenantContext.TenantClaim), out var t) ? t : null,
                user.FindAll("role").Select(c => c.Value),
                user.FindAll(JwtTokenService.PermisoClaim).Select(c => c.Value))))
            .RequireAuthorization()
            .WithSummary("Datos del usuario de la sesión actual");

        return app;
    }

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();

    private static string? UserAgent(HttpContext http) => http.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null;
}
