using Inventario.SharedKernel.Domain;

namespace Inventario.Compras.Domain;

// Vistas de SOLO LECTURA de tablas de otros módulos: compras calcula faltantes y arma pedidos con
// el catálogo, el stock y los proveedores, sin poder modificarlos (eso lo hacen sus contratos).

/// <summary>Producto del Catálogo con sus límites de stock.</summary>
public sealed class ProductoCompra : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Referencia { get; private set; } = null!;
    public string? Nombre { get; private set; }
    public Guid? CategoriaId { get; private set; }
    public Guid? MarcaId { get; private set; }
    public string UnidadMedida { get; private set; } = null!;
    public decimal? PrecioVenta { get; private set; }
    public decimal? CostoPromedio { get; private set; }
    public decimal StockMinimo { get; private set; }
    public decimal? StockMaximo { get; private set; }

    /// <summary>activo, pendiente o inactivo.</summary>
    public string Estado { get; private set; } = null!;

    private ProductoCompra() { }
}

/// <summary>Stock del producto en una sucursal (Inventario).</summary>
public sealed class ExistenciaCompra : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProductoId { get; private set; }
    public Guid SucursalId { get; private set; }
    public decimal Cantidad { get; private set; }

    private ExistenciaCompra() { }
}

/// <summary>Proveedor de un producto, con su referencia y su costo (Catálogo).</summary>
public sealed class ProductoProveedorCompra : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProductoId { get; private set; }
    public Guid ProveedorId { get; private set; }
    public string? ReferenciaProveedor { get; private set; }
    public decimal? Costo { get; private set; }
    public bool EsPrincipal { get; private set; }

    private ProductoProveedorCompra() { }
}

/// <summary>Proveedor (módulo Proveedores): código o alias y días de crédito (RN-30).</summary>
public sealed class ProveedorCompra : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string? Codigo { get; private set; }
    public string Nombre { get; private set; } = null!;
    public string? Telefono { get; private set; }
    public string? Whatsapp { get; private set; }
    public int DiasCredito { get; private set; }
    public bool Activo { get; private set; }

    private ProveedorCompra() { }
}

public sealed class CategoriaCompra : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private CategoriaCompra() { }
}

public sealed class MarcaCompra : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private MarcaCompra() { }
}

public sealed class SucursalCompra : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public bool EsPrincipal { get; private set; }
    public bool Activa { get; private set; }

    private SucursalCompra() { }
}

public sealed class UsuarioCompra : ITenantOptionalEntity
{
    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private UsuarioCompra() { }
}

/// <summary>Empresa (tabla tenants): su zona horaria decide qué día es "hoy".</summary>
public sealed class EmpresaCompra
{
    public Guid Id { get; private set; }
    public string ZonaHoraria { get; private set; } = null!;

    private EmpresaCompra() { }
}
