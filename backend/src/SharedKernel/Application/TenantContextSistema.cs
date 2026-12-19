namespace Inventario.SharedKernel.Application;

/// <summary>
/// Contexto sin usuario ni empresa: para herramientas (migraciones) y pruebas. No ve datos de
/// ninguna empresa salvo que se eleve el acceso de forma explícita.
/// </summary>
public sealed class TenantContextSistema : TenantContextBase
{
    private readonly Guid? _tenantId;

    public TenantContextSistema(Guid? tenantId = null) => _tenantId = tenantId;

    public override Guid? TenantId => _tenantId;
    public override bool IsSuperAdmin => false;
}
