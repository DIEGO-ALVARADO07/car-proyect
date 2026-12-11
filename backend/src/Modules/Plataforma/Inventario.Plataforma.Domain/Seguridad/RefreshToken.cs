using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Seguridad;

/// <summary>
/// Token de renovación de sesión. Solo se guarda su hash (SHA-256): si alguien roba la base
/// de datos no puede usar los tokens. Cada uso lo reemplaza por uno nuevo (rotación).
/// </summary>
public sealed class RefreshToken : Entity
{
    public Guid UsuarioId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTimeOffset ExpiraEn { get; private set; }
    public DateTimeOffset? RevocadoEn { get; private set; }
    public Guid? ReemplazadoPorId { get; private set; }
    public string? Ip { get; private set; }
    public string? UserAgent { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private RefreshToken() { }

    public static RefreshToken Crear(
        Guid usuarioId, string tokenHash, DateTimeOffset ahora, TimeSpan duracion, string? ip, string? userAgent) =>
        new()
        {
            UsuarioId = usuarioId,
            TokenHash = tokenHash,
            ExpiraEn = ahora.Add(duracion),
            Ip = ip,
            UserAgent = userAgent is { Length: > 300 } ? userAgent[..300] : userAgent,
            CreadoEn = ahora,
        };

    public bool EstaActivo(DateTimeOffset ahora) => RevocadoEn is null && ExpiraEn > ahora;

    public void Revocar(DateTimeOffset ahora, Guid? reemplazadoPorId = null)
    {
        if (RevocadoEn is not null) return;
        RevocadoEn = ahora;
        ReemplazadoPorId = reemplazadoPorId;
    }
}
