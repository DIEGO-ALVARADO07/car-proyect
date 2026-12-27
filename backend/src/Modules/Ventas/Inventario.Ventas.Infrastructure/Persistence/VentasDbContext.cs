using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Inventario.Ventas.Application;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Infrastructure.Persistence;

/// <summary>
/// Tablas del módulo Ventas: clientes, ventas, sus líneas y pagos, y solicitudes de crédito. Sus migraciones van
/// después de las de Plataforma, Catálogo y Caja (la venta apunta a la sesión de caja).
/// </summary>
public sealed class VentasDbContext(DbContextOptions<VentasDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), IVentasDbContext
{
    public const string Modulo = "ventas";

    public DbSet<Venta> Ventas => Set<Venta>();
    public DbSet<Devolucion> Devoluciones => Set<Devolucion>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public IQueryable<AutorizacionCliente> AutorizacionesClientes => Set<AutorizacionCliente>().AsNoTracking();
    public DbSet<SolicitudCredito> SolicitudesCredito => Set<SolicitudCredito>();
    public IQueryable<ProductoRef> Productos => Set<ProductoRef>().AsNoTracking();
    public IQueryable<UsuarioRef> Usuarios => Set<UsuarioRef>().AsNoTracking();
    public IQueryable<SucursalRef> Sucursales => Set<SucursalRef>().AsNoTracking();
    public IQueryable<EmpresaRef> Empresas => Set<EmpresaRef>().AsNoTracking();
    public IQueryable<ConfiguracionRef> Configuraciones => Set<ConfiguracionRef>().AsNoTracking();
    public IQueryable<ValorUvtRef> ValoresUvt => Set<ValorUvtRef>().AsNoTracking();
    public IQueryable<CreditoRef> Creditos => Set<CreditoRef>().AsNoTracking();

    public Task BloquearVentaAsync(Guid ventaId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM ventas WHERE id = {ventaId} FOR UPDATE", ct);

    public Task BloquearSolicitudAsync(Guid solicitudId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM solicitudes_credito WHERE id = {solicitudId} FOR UPDATE", ct);
}
