using System.Reflection;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>
/// DbContext base de cada módulo. Aplica a toda entidad <see cref="ITenantEntity"/> el filtro
/// con nombre "Tenant": solo devuelve filas de la empresa de la petición actual
/// (o todas si es el Super Admin). Sin empresa en el contexto no devuelve nada.
/// </summary>
public abstract class ModuleDbContext : DbContext
{
    public const string TenantFilter = "Tenant";

    private readonly ITenantContext _tenantContext;

    protected ModuleDbContext(DbContextOptions options, ITenantContext tenantContext) : base(options)
    {
        _tenantContext = tenantContext;
    }

    // EF Core evalúa estas propiedades en cada consulta (no quedan fijas en el modelo).
    private Guid? CurrentTenantId => _tenantContext.TenantId;
    private bool IsSuperAdmin => _tenantContext.IsSuperAdmin;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);

        var applyFilter = typeof(ModuleDbContext)
            .GetMethod(nameof(ApplyTenantFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;

        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(ITenantEntity).IsAssignableFrom(t.ClrType)))
        {
            applyFilter.MakeGenericMethod(entityType.ClrType).Invoke(this, [modelBuilder]);
        }
    }

    private void ApplyTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ITenantEntity =>
        modelBuilder.Entity<TEntity>()
            .HasQueryFilter(TenantFilter, e => IsSuperAdmin || e.TenantId == CurrentTenantId);
}
