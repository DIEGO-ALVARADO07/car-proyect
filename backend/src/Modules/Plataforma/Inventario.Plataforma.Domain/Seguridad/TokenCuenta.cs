using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Seguridad;

public enum TipoTokenCuenta
{
    /// <summary>RF-PLT-17: crear la contraseña la primera vez.</summary>
    Invitacion,
    /// <summary>RF-PLT-08: olvidó la contraseña.</summary>
    Recuperacion,
}

/// <summary>
/// Enlace de un solo uso que se envía por correo. Solo se guarda el hash (SHA-256): con la base de
/// datos no se puede usar el enlace. Un enlace nuevo del mismo tipo anula los anteriores.
/// </summary>
public sealed class TokenCuenta : Entity
{
    public static readonly TimeSpan DuracionInvitacion = TimeSpan.FromHours(72);
    public static readonly TimeSpan DuracionRecuperacion = TimeSpan.FromHours(1);

    public Guid UsuarioId { get; private set; }
    public TipoTokenCuenta Tipo { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTimeOffset ExpiraEn { get; private set; }
    public DateTimeOffset? UsadoEn { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private TokenCuenta() { }

    public static TokenCuenta Crear(Guid usuarioId, TipoTokenCuenta tipo, string tokenHash, DateTimeOffset ahora) => new()
    {
        UsuarioId = usuarioId,
        Tipo = tipo,
        TokenHash = !string.IsNullOrWhiteSpace(tokenHash) ? tokenHash : throw new DomainException("Falta el token."),
        ExpiraEn = ahora + (tipo == TipoTokenCuenta.Invitacion ? DuracionInvitacion : DuracionRecuperacion),
        CreadoEn = ahora,
    };

    public bool EsValido(DateTimeOffset ahora) => UsadoEn is null && ExpiraEn > ahora;

    /// <summary>Usado o anulado: ya no sirve.</summary>
    public void Usar(DateTimeOffset ahora) => UsadoEn ??= ahora;
}
