namespace Inventario.Plataforma.Domain.Seguridad;

public enum EstadoUsuario
{
    /// <summary>Creado pero todavía sin contraseña (pendiente de aceptar la invitación).</summary>
    Invitado,
    Activo,
    /// <summary>Bloqueado por el Dueño o el Super Admin (distinto del bloqueo temporal por intentos fallidos).</summary>
    Bloqueado,
    Inactivo,
}
