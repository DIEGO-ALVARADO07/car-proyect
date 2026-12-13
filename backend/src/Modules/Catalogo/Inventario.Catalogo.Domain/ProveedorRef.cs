using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Domain;

/// <summary>
/// Vista de SOLO LECTURA de un proveedor (tabla del módulo Proveedores). El Catálogo la usa para
/// validar y mostrar los proveedores de un producto; nunca la crea ni la modifica.
/// </summary>
public sealed class ProveedorRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string? Codigo { get; private set; }
    public string Nombre { get; private set; } = null!;
    public bool Activo { get; private set; }

    private ProveedorRef() { }
}

/// <summary>
/// RF-PRV-05 / RN-25: marca que maneja un proveedor. Un proveedor tiene varias marcas y una
/// marca puede pertenecer a varios proveedores.
/// </summary>
public sealed class ProveedorMarca : ITenantEntity
{
    public Guid TenantId { get; private set; }
    public Guid ProveedorId { get; private set; }
    public Guid MarcaId { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private ProveedorMarca() { }

    public ProveedorMarca(Guid tenantId, Guid proveedorId, Guid marcaId, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty || proveedorId == Guid.Empty || marcaId == Guid.Empty)
            throw new DomainException("Proveedor y marca son obligatorios.");
        TenantId = tenantId;
        ProveedorId = proveedorId;
        MarcaId = marcaId;
        CreadoEn = ahora;
    }
}
