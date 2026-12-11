using System.Reflection;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>
/// DbContext base de cada módulo. Primera capa de aislamiento: aplica a toda entidad
/// <see cref="ITenantEntity"/> o <see cref="ITenantOptionalEntity"/> el filtro "Tenant".
/// Segunda capa: <see cref="RlsSessionInterceptor"/> le informa la empresa a PostgreSQL, que
/// aplica Row Level Security aunque una consulta olvide el filtro.
/// </summary>
public abstract class ModuleDbContext : DbContext
{
    public const string TenantFilter = QueryFilters.Tenant;

    protected ModuleDbContext(DbContextOptions options, ITenantContext tenantContext) : base(options)
    {
        TenantContext = tenantContext;
    }

    /// <summary>Contexto de empresa de esta petición (lo usa también el interceptor de RLS).</summary>
    internal ITenantContext TenantContext { get; }

    // EF Core evalúa estas propiedades en cada consulta (no quedan fijas en el modelo).
    protected Guid? CurrentTenantId => TenantContext.TenantId;
    protected bool OmitirFiltroEmpresa => TenantContext.OmitirFiltroEmpresa;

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
            e => OmitirFiltroEmpresa || (CurrentTenantId != null && e.TenantId == CurrentTenantId));

    private void ApplyOptionalTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ITenantOptionalEntity =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(TenantFilter,
            e => OmitirFiltroEmpresa || (CurrentTenantId != null && e.TenantId == CurrentTenantId));
}
