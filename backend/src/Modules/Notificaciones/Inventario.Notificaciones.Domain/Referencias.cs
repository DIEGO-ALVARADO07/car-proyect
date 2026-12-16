using Inventario.SharedKernel.Domain;

namespace Inventario.Notificaciones.Domain;

// Vistas de SOLO LECTURA de tablas de Plataforma: a quién avisar, su teléfono y el tope del plan.

/// <summary>Usuario (Plataforma): destinatario de avisos; el teléfono es su WhatsApp.</summary>
public sealed class UsuarioRef : ITenantOptionalEntity
{
    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public string? Telefono { get; private set; }
    public bool EsSuperAdmin { get; private set; }

    /// <summary>invitado, activo, bloqueado o inactivo.</summary>
    public string Estado { get; private set; } = null!;

    private UsuarioRef() { }
}

/// <summary>Rol de un usuario (usuario_roles): Dueño o Vendedor.</summary>
public sealed class UsuarioRolRef
{
    public Guid UsuarioId { get; private set; }
    public Guid RolId { get; private set; }

    private UsuarioRolRef() { }
}

/// <summary>Empresa (Plataforma): zona horaria, estado y plan.</summary>
public sealed class EmpresaRef
{
    public Guid Id { get; private set; }
    public string NombreComercial { get; private set; } = null!;
    public string ZonaHoraria { get; private set; } = null!;

    /// <summary>activo, suspendido o cancelado.</summary>
    public string Estado { get; private set; } = null!;
    public Guid PlanId { get; private set; }

    private EmpresaRef() { }
}

/// <summary>Plan (Plataforma): tope de mensajes de WhatsApp al mes (null = sin tope).</summary>
public sealed class PlanRef
{
    public Guid Id { get; private set; }
    public int? MaxWhatsappMes { get; private set; }

    private PlanRef() { }
}

/// <summary>Rol (Plataforma): por su código se sabe quién es Dueño y quién Vendedor.</summary>
public sealed class RolRef
{
    public const string Dueno = "DUENO";
    public const string Vendedor = "VENDEDOR";

    public Guid Id { get; private set; }
    public string Codigo { get; private set; } = null!;

    private RolRef() { }
}
