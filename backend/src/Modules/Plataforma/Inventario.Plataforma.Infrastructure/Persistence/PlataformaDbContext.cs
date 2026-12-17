using Inventario.SharedKernel.Domain;
using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Domain.Industrias;
using Inventario.Plataforma.Domain.Parametros;
using Inventario.Plataforma.Domain.Planes;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Sucursales;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Infrastructure.Persistence;

/// <summary>Tablas del módulo Plataforma: planes, plantillas, empresas, sucursales y seguridad.</summary>
public sealed class PlataformaDbContext(DbContextOptions<PlataformaDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), IPlataformaDbContext
{
    public const string Modulo = "plataforma";

    public DbSet<Plan> Planes => Set<Plan>();
    public DbSet<PlantillaIndustria> PlantillasIndustria => Set<PlantillaIndustria>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Rol> Roles => Set<Rol>();
    public DbSet<Permiso> Permisos => Set<Permiso>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<TokenCuenta> TokensCuenta => Set<TokenCuenta>();
    public DbSet<ValorUvt> ValoresUvt => Set<ValorUvt>();
    public DbSet<Festivo> Festivos => Set<Festivo>();
    public DbSet<ConfiguracionEmpresa> ConfiguracionesEmpresa => Set<ConfiguracionEmpresa>();
    public DbSet<Consecutivo> Consecutivos => Set<Consecutivo>();
    public DbSet<TasaUsura> TasasUsura => Set<TasaUsura>();
    public IQueryable<RegistroAuditoria> Auditoria => Set<RegistroAuditoria>().AsNoTracking();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Roles: los del sistema (sin empresa) los ven todos; los propios, solo su empresa.
        modelBuilder.Entity<Rol>().HasQueryFilter(TenantFilter,
            r => OmitirFiltroEmpresa || r.TenantId == null || (CurrentTenantId != null && r.TenantId == CurrentTenantId));

        // Una empresa solo puede leer su propio registro.
        modelBuilder.Entity<Tenant>().HasQueryFilter(TenantFilter,
            t => OmitirFiltroEmpresa || (CurrentTenantId != null && t.Id == CurrentTenantId));
    }
}
