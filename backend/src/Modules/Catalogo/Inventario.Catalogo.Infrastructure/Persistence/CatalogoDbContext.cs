using Inventario.Catalogo.Application;
using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Infrastructure.Persistence;

/// <summary>
/// Tablas del módulo Catálogo. Sus migraciones dependen de las de Plataforma (tenants, usuarios
/// y funciones de RLS), así que se aplican después.
/// </summary>
public sealed class CatalogoDbContext(DbContextOptions<CatalogoDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), ICatalogoDbContext
{
    public const string Modulo = "catalogo";

    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Marca> Marcas => Set<Marca>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<HistorialPrecio> HistorialPrecios => Set<HistorialPrecio>();
    public DbSet<ProductoProveedor> ProductoProveedores => Set<ProductoProveedor>();
    public DbSet<ProveedorMarca> ProveedorMarcas => Set<ProveedorMarca>();
    public DbSet<CompatibilidadVehicular> Compatibilidades => Set<CompatibilidadVehicular>();

    // NO KEY: una venta que inserta líneas de estos productos (llave foránea) no tiene que esperar.
    public Task BloquearProductosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct)
    {
        var ids = productoIds.ToArray();
        return Database.ExecuteSqlAsync($"SELECT 1 FROM productos WHERE id = ANY({ids}) ORDER BY id FOR NO KEY UPDATE", ct);
    }

    public IQueryable<ProveedorRef> Proveedores => Set<ProveedorRef>().AsNoTracking();
    public IQueryable<ExistenciaRef> Existencias => Set<ExistenciaRef>().AsNoTracking();
    public IQueryable<EmpresaRef> Empresas => Set<EmpresaRef>().AsNoTracking();
    public IQueryable<PlantillaRef> Plantillas => Set<PlantillaRef>().AsNoTracking();
}
