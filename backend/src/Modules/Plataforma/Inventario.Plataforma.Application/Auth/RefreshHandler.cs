using Inventario.Plataforma.Application.Abstractions;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Auth;

public sealed record RefreshCommand(string RefreshToken, string? Ip, string? UserAgent);

/// <summary>
/// Renueva la sesión con rotación: el token usado se revoca y se entrega uno nuevo.
/// Si alguien reutiliza un token ya revocado (posible robo), se cierran todas las sesiones del usuario.
/// </summary>
public sealed class RefreshHandler(
    IPlataformaDbContext db, ITokenService tokens, SesionService sesiones, ITenantContext tenantContext, TimeProvider clock)
{
    private static readonly AppError SesionInvalida =
        AppError.Unauthorized("auth.sesion_invalida", "La sesión expiró. Inicia sesión de nuevo.");

    public async Task<Result<AuthTokens>> HandleAsync(RefreshCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrWhiteSpace(command.RefreshToken)) return Result.Failure<AuthTokens>(SesionInvalida);

        // Sin token de acceso no hay empresa en contexto: operación elevada hasta salir del método.
        using var acceso = tenantContext.ElevarAccesoSistema();
        var hash = tokens.HashRefreshToken(command.RefreshToken);
        var actual = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (actual is null) return Result.Failure<AuthTokens>(SesionInvalida);

        var ahora = clock.GetUtcNow();
        if (!actual.EstaActivo(ahora))
        {
            if (actual.RevocadoEn is not null)
            {
                var activos = await db.RefreshTokens
                    .Where(t => t.UsuarioId == actual.UsuarioId && t.RevocadoEn == null)
                    .ToListAsync(ct);
                activos.ForEach(t => t.Revocar(ahora));
                await db.SaveChangesAsync(ct);
            }
            return Result.Failure<AuthTokens>(SesionInvalida);
        }

        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == actual.UsuarioId, ct);
        if (usuario is null || !usuario.PuedeIniciarSesion(ahora)) return Result.Failure<AuthTokens>(SesionInvalida);

        if (await sesiones.ValidarEmpresaAsync(usuario, ct) is { } errorEmpresa)
            return Result.Failure<AuthTokens>(errorEmpresa);

        var (nuevos, nuevoRefresh) = await sesiones.CrearAsync(usuario, command.Ip, command.UserAgent, ct);
        actual.Revocar(ahora, nuevoRefresh.Id);
        await db.SaveChangesAsync(ct);

        return Result.Success(nuevos);
    }
}
