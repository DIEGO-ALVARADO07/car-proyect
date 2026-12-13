using Inventario.Catalogo.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface ICatalogoDbContext
{
    DbSet<Categoria> Categorias { get; }
    DbSet<Marca> Marcas { get; }
    DbSet<Producto> Productos { get; }
    DbSet<HistorialPrecio> HistorialPrecios { get; }
    DbSet<ProductoProveedor> ProductoProveedores { get; }
    DbSet<ProveedorMarca> ProveedorMarcas { get; }

    /// <summary>Proveedores del módulo Proveedores, solo para leer.</summary>
    IQueryable<ProveedorRef> Proveedores { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
