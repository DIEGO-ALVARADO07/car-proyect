using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Seguridad;

/// <summary>
/// Conjunto de permisos. TenantId null = rol base del sistema (DUENO, VENDEDOR), visible para
/// todas las empresas. Más adelante cada empresa podrá crear roles propios.
/// </summary>
public sealed class Rol : AggregateRoot, IAuditable
{
    public const string CodigoDueno = "DUENO";
    public const string CodigoVendedor = "VENDEDOR";
    public static readonly Guid DuenoId = new("00000000-0000-7000-8003-000000000001");
    public static readonly Guid VendedorId = new("00000000-0000-7000-8003-000000000002");

    private readonly List<RolPermiso> _permisos = [];

    public Guid? TenantId { get; private set; }
    public string Codigo { get; private set; } = null!;
    public string Nombre { get; private set; } = null!;
    public string? Descripcion { get; private set; }
    public bool EsSistema { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    public IReadOnlyCollection<RolPermiso> Permisos => _permisos.AsReadOnly();

    private Rol() { }

    /// <summary>Rol base de la plataforma (solo para datos iniciales).</summary>
    public static Rol CrearDeSistema(Guid id, string codigo, string nombre, string descripcion, DateTimeOffset creadoEn) =>
        new()
        {
            Id = id,
            TenantId = null,
            Codigo = codigo,
            Nombre = nombre,
            Descripcion = descripcion,
            EsSistema = true,
            CreadoEn = creadoEn,
        };
}

/// <summary>Permiso asignado a un rol (tabla rol_permisos).</summary>
public sealed class RolPermiso : IAuditable
{
    public Guid PermisoId { get; private set; }

    private RolPermiso() { }

    public RolPermiso(Guid permisoId) => PermisoId = permisoId;
}
