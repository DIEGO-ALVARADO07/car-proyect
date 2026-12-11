using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Inventario.Plataforma.Application.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Inventario.Api.Seguridad;

/// <summary>Emite los tokens JWT de acceso y los tokens de renovación.</summary>
internal sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider clock) : ITokenService
{
    public const string PermisoClaim = "permiso";

    private static readonly JsonWebTokenHandler Handler = new();
    private readonly JwtOptions _options = options.Value;

    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(_options.RefreshTokenDays);

    public static SymmetricSecurityKey CrearLlave(string signingKey) => new(Encoding.UTF8.GetBytes(signingKey));

    public AccessToken CreateAccessToken(TokenSubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, subject.UsuarioId.ToString()),
            new(JwtRegisteredClaimNames.Email, subject.Email),
            new(JwtRegisteredClaimNames.Name, subject.Nombre),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString()),
        };
        if (subject.TenantId is { } tenantId) claims.Add(new(HttpTenantContext.TenantClaim, tenantId.ToString()));
        claims.AddRange(subject.Roles.Select(r => new Claim("role", r)));
        claims.AddRange(subject.Permisos.Select(p => new Claim(PermisoClaim, p)));

        var ahora = clock.GetUtcNow();
        var expira = ahora.AddMinutes(_options.AccessTokenMinutes);
        var token = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = ahora.UtcDateTime,
            NotBefore = ahora.UtcDateTime,
            Expires = expira.UtcDateTime,
            SigningCredentials = new SigningCredentials(CrearLlave(_options.SigningKey), SecurityAlgorithms.HmacSha256),
        });

        return new AccessToken(token, expira);
    }

    public string GenerateRefreshToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(64));

    public string HashRefreshToken(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}
