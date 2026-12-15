using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Domain;

/// <summary>Condiciones de un proveedor para un producto (lo que envía el usuario).</summary>
public sealed record CondicionesProveedor(
    Guid ProveedorId,
    string? ReferenciaProveedor = null,
    decimal? Costo = null,
    bool EsPrincipal = false,
    int? TiempoEntregaDias = null);

/// <summary>
/// RF-PRV-03 / RN-25: un proveedor de un producto, con la referencia que ese proveedor usa y lo
/// que cobra (el precio varía según el proveedor). Pertenece al agregado <see cref="Producto"/>.
/// </summary>
public sealed class ProductoProveedor : Entity, ITenantEntity, IAuditable
{
    public const int MaxReferencia = 60;
    public const int MaxTiempoEntrega = 365;

    public Guid TenantId { get; private set; }
    public Guid ProductoId { get; private set; }
    public Guid ProveedorId { get; private set; }
    public string? ReferenciaProveedor { get; private set; }
    public decimal? Costo { get; private set; }
    public bool EsPrincipal { get; internal set; }
    public int? TiempoEntregaDias { get; private set; }

    private ProductoProveedor() { }

    internal ProductoProveedor(Producto producto, Guid proveedorId)
    {
        if (proveedorId == Guid.Empty) throw new DomainException("El proveedor es obligatorio.");
        TenantId = producto.TenantId;
        ProductoId = producto.Id;
        ProveedorId = proveedorId;
    }

    /// <param name="conservarCosto">true si el usuario no puede ver costos: el costo actual no se toca.</param>
    internal void Aplicar(CondicionesProveedor condiciones, bool conservarCosto)
    {
        if (condiciones.Costo is < 0) throw new DomainException("El costo del proveedor no puede ser negativo.");
        if (condiciones.Costo is { } c && decimal.Round(c, 2) != c)
            throw new DomainException("El costo del proveedor admite máximo 2 decimales.");
        if (condiciones.TiempoEntregaDias is < 0 or > MaxTiempoEntrega)
            throw new DomainException($"El tiempo de entrega debe estar entre 0 y {MaxTiempoEntrega} días.");

        ReferenciaProveedor = Texto.Codigo(condiciones.ReferenciaProveedor, MaxReferencia, "La referencia del proveedor");
        if (!conservarCosto) Costo = condiciones.Costo;
        TiempoEntregaDias = condiciones.TiempoEntregaDias;
    }
}
