using Inventario.Existencias.Application;
using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Existencias.Infrastructure.Persistence;

/// <summary>
/// Tablas del módulo Inventario (kardex y existencias). Sus migraciones van después de las de
/// Plataforma (tenants, sucursales, usuarios) y Catálogo (productos).
/// </summary>
public sealed class ExistenciasDbContext(DbContextOptions<ExistenciasDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), IExistenciasDbContext
{
    public const string Modulo = "inventario";

    public DbSet<MovimientoInventario> Movimientos => Set<MovimientoInventario>();
    public DbSet<Existencia> Existencias => Set<Existencia>();

    IQueryable<MovimientoInventario> IExistenciasDbContext.Movimientos => Movimientos;
    IQueryable<Existencia> IExistenciasDbContext.Existencias => Existencias;
    public IQueryable<ProductoRef> Productos => Set<ProductoRef>().AsNoTracking();
    public IQueryable<SucursalRef> Sucursales => Set<SucursalRef>().AsNoTracking();
    public IQueryable<CategoriaRef> Categorias => Set<CategoriaRef>().AsNoTracking();
    public IQueryable<UsuarioRef> Usuarios => Set<UsuarioRef>().AsNoTracking();
    public DbSet<ConteoInventario> Conteos => Set<ConteoInventario>();

    public Task BloquearConteoAsync(Guid conteoId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM conteos_inventario WHERE id = {conteoId} FOR UPDATE", ct);
}
