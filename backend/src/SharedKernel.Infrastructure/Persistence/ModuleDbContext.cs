using System.Reflection;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>
/// DbContext base de cada módulo. Aplica a toda entidad <see cref="ITenantEntity"/> o
/// <see cref="ITenantOptionalEntity"/> el filtro con nombre "Tenant": solo devuelve filas de la
/// empresa de la petición actual (o todas si es el Super Admin). Sin empresa en el contexto
/// no devuelve nada.
/// </summary>
public abstract class ModuleDbContext : DbContext
{
    public const string TenantFilter = QueryFilters.Tenant;

    private readonly ITenantContext _tenantContext;

    protected ModuleDbContext(DbContextOptions options, ITenantContext tenantContext) : base(options)
    {
        _tenantContext = tenantContext;
    }

    // EF Core evalúa estas propiedades en cada consulta (no quedan fijas en el modelo).
    protected Guid? CurrentTenantId => _tenantContext.TenantId;
    protected bool IsSuperAdmin => _tenantContext.IsSuperAdmin;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);

        foreach (var clrType in modelBuilder.Model.GetEntityTypes().Select(t => t.ClrType).ToList())
        {
            var method = typeof(ITenantEntity).IsAssignableFrom(clrType) ? nameof(ApplyTenantFilter)
                : typeof(ITenantOptionalEntity).IsAssignableFrom(clrType) ? nameof(ApplyOptionalTenantFilter)
                : null;
            if (method is null) continue;

            typeof(ModuleDbContext)
                .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
                .MakeGenericMethod(clrType)
                .Invoke(this, [modelBuilder]);
        }
    }

    private void ApplyTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ITenantEntity =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(TenantFilter,
            e => IsSuperAdmin || (CurrentTenantId != null && e.TenantId == CurrentTenantId));

    private void ApplyOptionalTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ITenantOptionalEntity =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(TenantFilter,
            e => IsSuperAdmin || (CurrentTenantId != null && e.TenantId == CurrentTenantId));
}
