using Inventario.Compras.Application;
using Inventario.Compras.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Compras.Infrastructure.Persistence;

/// <summary>
/// Tablas del módulo Compras: órdenes de compra y recepciones con sus líneas. Sus migraciones van
/// después de las de Plataforma, Proveedores, Catálogo y Existencias.
/// </summary>
public sealed class ComprasDbContext(DbContextOptions<ComprasDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), IComprasDbContext
{
    public const string Modulo = "compras";

    public DbSet<OrdenCompra> OrdenesCompra => Set<OrdenCompra>();
    public DbSet<Recepcion> Recepciones => Set<Recepcion>();
    public IQueryable<ProductoCompra> Productos => Set<ProductoCompra>().AsNoTracking();
    public IQueryable<ExistenciaCompra> Existencias => Set<ExistenciaCompra>().AsNoTracking();
    public IQueryable<ProductoProveedorCompra> ProductoProveedores => Set<ProductoProveedorCompra>().AsNoTracking();
    public IQueryable<ProveedorCompra> Proveedores => Set<ProveedorCompra>().AsNoTracking();
    public IQueryable<CategoriaCompra> Categorias => Set<CategoriaCompra>().AsNoTracking();
    public IQueryable<MarcaCompra> Marcas => Set<MarcaCompra>().AsNoTracking();
    public IQueryable<SucursalCompra> Sucursales => Set<SucursalCompra>().AsNoTracking();
    public IQueryable<UsuarioCompra> Usuarios => Set<UsuarioCompra>().AsNoTracking();
    public IQueryable<EmpresaCompra> Empresas => Set<EmpresaCompra>().AsNoTracking();

    public Task BloquearRecepcionAsync(Guid recepcionId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM recepciones WHERE id = {recepcionId} FOR UPDATE", ct);

    public Task BloquearOrdenAsync(Guid ordenId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM ordenes_compra WHERE id = {ordenId} FOR UPDATE", ct);
}
