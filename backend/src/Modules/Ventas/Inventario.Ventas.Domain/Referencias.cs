using Inventario.SharedKernel.Domain;

namespace Inventario.Ventas.Domain;

// Vistas de SOLO LECTURA de tablas de otros módulos: la venta toma de ellas precio, costo,
// tope de descuento, reglas del negocio y UVT, sin poder modificarlas.

/// <summary>Producto del Catálogo.</summary>
public sealed class ProductoRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Referencia { get; private set; } = null!;
    public string? Nombre { get; private set; }
    public string UnidadMedida { get; private set; } = null!;
    public decimal? PrecioVenta { get; private set; }
    public decimal? CostoPromedio { get; private set; }

    /// <summary>activo, pendiente o inactivo.</summary>
    public string Estado { get; private set; } = null!;

    private ProductoRef() { }
}

/// <summary>Usuario de Plataforma (vendedor), con su tope de descuento (RF-VEN-03).</summary>
public sealed class UsuarioRef : ITenantOptionalEntity
{
    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public decimal DescuentoMaximoPct { get; private set; }

    private UsuarioRef() { }
}

/// <summary>Sucursal de Plataforma.</summary>
public sealed class SucursalRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private SucursalRef() { }
}

/// <summary>Empresa (tabla tenants): su zona horaria decide el año de la UVT.</summary>
public sealed class EmpresaRef
{
    public Guid Id { get; private set; }
    public string NombreComercial { get; private set; } = null!;
    public string? Nit { get; private set; }
    public string ZonaHoraria { get; private set; } = null!;

    private EmpresaRef() { }
}

/// <summary>Reglas del negocio que fija el Dueño (sin fila = valores por defecto).</summary>
public sealed class ConfiguracionRef : ITenantEntity
{
    public Guid TenantId { get; private set; }
    public bool PermitirStockNegativo { get; private set; }

    private ConfiguracionRef() { }
}

/// <summary>Valor de la UVT de un año (global, lo carga el Super Admin).</summary>
public sealed class ValorUvtRef
{
    public int Anio { get; private set; }
    public decimal Valor { get; private set; }

    private ValorUvtRef() { }
}

/// <summary>Crédito de la Cartera creado por una venta a crédito (1 a 1).</summary>
public sealed class CreditoRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid VentaId { get; private set; }

    private CreditoRef() { }
}
