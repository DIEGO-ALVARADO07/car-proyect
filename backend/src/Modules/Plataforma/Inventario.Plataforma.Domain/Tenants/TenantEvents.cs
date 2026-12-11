using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Tenants;

/// <summary>Se creó una empresa. Otros módulos reaccionan creando su configuración inicial (caja, categorías de gasto...).</summary>
public sealed record TenantCreado(Guid TenantId, string NombreComercial, DateTimeOffset OcurridoEn) : IDomainEvent;

public sealed record TenantSuspendido(Guid TenantId, DateTimeOffset OcurridoEn) : IDomainEvent;

public sealed record TenantReactivado(Guid TenantId, DateTimeOffset OcurridoEn) : IDomainEvent;
