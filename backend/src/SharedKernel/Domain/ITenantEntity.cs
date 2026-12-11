namespace Inventario.SharedKernel.Domain;

/// <summary>
/// Entidad que pertenece a una empresa (tenant). EF Core le aplica automáticamente el filtro
/// "Tenant" y PostgreSQL la protege con Row Level Security.
/// </summary>
public interface ITenantEntity
{
    Guid TenantId { get; }
}
