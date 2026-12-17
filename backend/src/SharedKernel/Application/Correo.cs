namespace Inventario.SharedKernel.Application;

/// <summary>Correo del sistema (invitaciones, recuperación de contraseña). El HTML ya viene escapado.</summary>
public sealed record CorreoSaliente(string Para, string? NombrePara, string Asunto, string Html, string Texto);

/// <summary>Envía correos del sistema (Gmail SMTP al inicio; un proveedor transaccional más adelante).</summary>
public interface IEnviadorCorreo
{
    /// <summary>false = sin credenciales SMTP: no se envía (quien llama decide qué hacer).</summary>
    bool Configurado { get; }

    /// <returns>true si el servidor de correo lo aceptó.</returns>
    Task<bool> EnviarAsync(CorreoSaliente correo, CancellationToken ct);
}
