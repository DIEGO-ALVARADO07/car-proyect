using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Domain.Seguridad;
using Microsoft.AspNetCore.Identity;

namespace Inventario.Plataforma.Infrastructure.Seguridad;

/// <summary>Usa el PasswordHasher de ASP.NET Identity (PBKDF2 con sal, iteraciones actualizables).</summary>
internal sealed class PasswordHasherService : IPasswordHasher
{
    private static readonly PasswordHasher<Usuario> Hasher = new();

    public string Hash(string password) => Hasher.HashPassword(null!, password);

    public PasswordVerification Verify(string passwordHash, string password) =>
        Hasher.VerifyHashedPassword(null!, passwordHash, password) switch
        {
            PasswordVerificationResult.Success => PasswordVerification.Success,
            PasswordVerificationResult.SuccessRehashNeeded => PasswordVerification.SuccessRehashNeeded,
            _ => PasswordVerification.Failed,
        };
}
