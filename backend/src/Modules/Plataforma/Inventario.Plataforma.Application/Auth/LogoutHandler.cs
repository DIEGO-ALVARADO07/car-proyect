using Inventario.Plataforma.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Auth;

/// <summary>Cierra la sesión revocando el token de renovación. Si el token no existe no pasa nada.</summary>
public sealed class LogoutHandler(IPlataformaDbContext db, ITokenService tokens, TimeProvider clock)
{
    public async Task HandleAsync(string refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;

        var hash = tokens.HashRefreshToken(refreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null) return;

        token.Revocar(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
    }
}
