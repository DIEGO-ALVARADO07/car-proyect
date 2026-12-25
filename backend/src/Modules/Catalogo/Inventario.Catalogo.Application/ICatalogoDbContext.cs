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
    DbSet<CompatibilidadVehicular> Compatibilidades { get; }

    /// <summary>
    /// Reserva los productos (siempre en el mismo orden) hasta el fin de la transacción. No estorba a las
    /// ventas: solo hace esperar a quien también vaya a cambiar esos productos.
    /// </summary>
    Task BloquearProductosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct);

    /// <summary>Proveedores del módulo Proveedores, solo para leer.</summary>
    IQueryable<ProveedorRef> Proveedores { get; }

    /// <summary>Stock por sucursal (tabla del módulo Inventario), solo para leer.</summary>
    IQueryable<ExistenciaRef> Existencias { get; }

    /// <summary>Empresas (tabla de Plataforma), solo para leer qué plantilla de industria usan.</summary>
    IQueryable<EmpresaRef> Empresas { get; }

    /// <summary>Plantillas de industria (tabla de Plataforma), solo para leer.</summary>
    IQueryable<PlantillaRef> Plantillas { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
