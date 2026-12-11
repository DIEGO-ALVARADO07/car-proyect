namespace Inventario.Plataforma.Application.Abstractions;

/// <summary>Datos que viajan dentro del token de acceso.</summary>
public sealed record TokenSubject(
    Guid UsuarioId,
    string Email,
    string Nombre,
    Guid? TenantId,
    bool EsSuperAdmin,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<string> Permisos);

public sealed record AccessToken(string Token, DateTimeOffset ExpiraEn);

public interface ITokenService
{
    AccessToken CreateAccessToken(TokenSubject subject);

    /// <summary>Duración del token de renovación.</summary>
    TimeSpan RefreshTokenLifetime { get; }

    /// <summary>Token de renovación aleatorio (se entrega al cliente una sola vez).</summary>
    string GenerateRefreshToken();

    /// <summary>Hash SHA-256 del token de renovación (es lo único que se guarda).</summary>
    string HashRefreshToken(string refreshToken);
}
