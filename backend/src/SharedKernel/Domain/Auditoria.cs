namespace Inventario.SharedKernel.Domain;

public enum CambioAuditado
{
    Creado,
    Modificado,
    Eliminado,
}

/// <summary>
/// RF-AUD-01: la entidad deja rastro en la bitácora de auditoría (quién, cuándo, desde qué IP, con
/// los valores antes y después) cada vez que se guarda un cambio. Las contraseñas, hashes y
/// tokens nunca se copian a la bitácora.
/// </summary>
public interface IAuditable
{
    /// <summary>
    /// Permite omitir cambios que no aportan (por ejemplo, la fecha del último acceso al iniciar
    /// sesión). Por defecto se audita todo.
    /// </summary>
    /// <param name="propiedadesModificadas">Nombres de las propiedades que cambiaron (solo en Modificado).</param>
    bool DebeAuditar(CambioAuditado cambio, IReadOnlyCollection<string> propiedadesModificadas) => true;
}

/// <summary>
/// Una línea de la bitácora: quién hizo qué, cuándo y desde qué IP. No se edita ni se borra.
/// <see cref="ImpersonadoPor"/> marca lo que hace el Super Admin en modo soporte.
/// </summary>
public sealed class RegistroAuditoria : ITenantOptionalEntity
{
    public const int MaxAccion = 40;
    public const int MaxEntidad = 50;

    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid? UsuarioId { get; private set; }
    public Guid? ImpersonadoPor { get; private set; }

    /// <summary>crear, modificar, eliminar, reactivar o estado_[nuevo estado] (anulada, cerrada, confirmada...).</summary>
    public string Accion { get; private set; } = null!;

    /// <summary>Tabla afectada (productos, ventas, usuarios...).</summary>
    public string Entidad { get; private set; } = null!;
    public Guid? EntidadId { get; private set; }

    /// <summary>JSON con los valores antes del cambio (solo lo que cambió, al modificar).</summary>
    public string? ValoresAnteriores { get; private set; }

    /// <summary>JSON con los valores después del cambio.</summary>
    public string? ValoresNuevos { get; private set; }
    public string? Ip { get; private set; }
    public DateTimeOffset Fecha { get; private set; }

    private RegistroAuditoria() { }

    public RegistroAuditoria(
        Guid? tenantId, Guid? usuarioId, Guid? impersonadoPor, string accion, string entidad, Guid? entidadId,
        string? valoresAnteriores, string? valoresNuevos, string? ip, DateTimeOffset fecha)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        UsuarioId = usuarioId;
        ImpersonadoPor = impersonadoPor;
        Accion = accion.Length > MaxAccion ? accion[..MaxAccion] : accion;
        Entidad = entidad.Length > MaxEntidad ? entidad[..MaxEntidad] : entidad;
        EntidadId = entidadId;
        ValoresAnteriores = valoresAnteriores;
        ValoresNuevos = valoresNuevos;
        Ip = ip is { Length: > 45 } ? ip[..45] : ip;
        Fecha = fecha;
    }
}
