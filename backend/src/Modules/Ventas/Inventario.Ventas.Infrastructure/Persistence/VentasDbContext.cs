using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Inventario.Ventas.Application;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Infrastructure.Persistence;

/// <summary>
/// Tablas del módulo Ventas: clientes, ventas, sus líneas y sus pagos. Sus migraciones van
/// después de las de Plataforma, Catálogo y Caja (la venta apunta a la sesión de caja).
/// </summary>
public sealed class VentasDbContext(DbContextOptions<VentasDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), IVentasDbContext
{
    public const string Modulo = "ventas";

    public DbSet<Venta> Ventas => Set<Venta>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public IQueryable<ProductoRef> Productos => Set<ProductoRef>().AsNoTracking();
    public IQueryable<UsuarioRef> Usuarios => Set<UsuarioRef>().AsNoTracking();
    public IQueryable<SucursalRef> Sucursales => Set<SucursalRef>().AsNoTracking();
    public IQueryable<EmpresaRef> Empresas => Set<EmpresaRef>().AsNoTracking();
    public IQueryable<ConfiguracionRef> Configuraciones => Set<ConfiguracionRef>().AsNoTracking();
    public IQueryable<ValorUvtRef> ValoresUvt => Set<ValorUvtRef>().AsNoTracking();

    public Task BloquearVentaAsync(Guid ventaId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM ventas WHERE id = {ventaId} FOR UPDATE", ct);
}
