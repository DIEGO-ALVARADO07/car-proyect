namespace Inventario.SharedKernel.Domain;

/// <summary>
/// Entidad que normalmente pertenece a una empresa, pero que también puede ser de la
/// plataforma (TenantId null), como el usuario Super Admin. Se filtra igual que
/// <see cref="ITenantEntity"/>: las filas de la plataforma solo las ve el Super Admin.
/// </summary>
public interface ITenantOptionalEntity
{
    Guid? TenantId { get; }
}
