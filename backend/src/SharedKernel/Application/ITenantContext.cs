namespace Inventario.SharedKernel.Application;

/// <summary>
/// Empresa (tenant) de la petición actual. Se llenará desde el token JWT; nunca desde datos
/// que envía el cliente. Si es null, los filtros no devuelven datos de ninguna empresa.
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }

    /// <summary>true solo para operaciones del Super Admin (desactiva el filtro por empresa).</summary>
    bool IsSuperAdmin { get; }
}
