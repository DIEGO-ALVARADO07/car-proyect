using Inventario.Plataforma.Domain.Industrias;
using Inventario.Plataforma.Domain.Planes;
using Inventario.Plataforma.Domain.Sucursales;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Infrastructure.Persistence;

/// <summary>Tablas del módulo Plataforma: planes, plantillas de industria, empresas y sucursales.</summary>
public sealed class PlataformaDbContext(DbContextOptions<PlataformaDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext)
{
    public const string Modulo = "plataforma";

    public DbSet<Plan> Planes => Set<Plan>();
    public DbSet<PlantillaIndustria> PlantillasIndustria => Set<PlantillaIndustria>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
}
