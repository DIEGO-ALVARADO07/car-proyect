using System.ComponentModel.DataAnnotations;

namespace Inventario.Api.Seguridad;

/// <summary>Configuración de los tokens. SigningKey es un SECRETO (user-secrets / variable de entorno).</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required] public string Issuer { get; init; } = "inventario-api";
    [Required] public string Audience { get; init; } = "inventario-app";

    /// <summary>Llave HMAC-SHA256 de al menos 32 bytes (Base64 o texto).</summary>
    [Required, MinLength(32)] public string SigningKey { get; init; } = string.Empty;

    /// <summary>RNF-SEG-04: token de acceso corto.</summary>
    [Range(1, 60)] public int AccessTokenMinutes { get; init; } = 15;

    /// <summary>RNF-SEG-04: token de renovación rotativo.</summary>
    [Range(1, 30)] public int RefreshTokenDays { get; init; } = 7;
}
