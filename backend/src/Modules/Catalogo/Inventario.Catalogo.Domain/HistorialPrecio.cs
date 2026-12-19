using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Domain;

/// <summary>De dónde viene un cambio de precio o costo.</summary>
public enum OrigenPrecio
{
    /// <summary>Lo cambió un usuario en el catálogo.</summary>
    Manual,
    /// <summary>Lo trajo la importación desde Excel.</summary>
    Importacion,
    /// <summary>Lo recalculó la recepción de mercancía (costo promedio).</summary>
    Recepcion,
    /// <summary>Ajuste de inventario.</summary>
    Ajuste,
}

/// <summary>
/// RF-CAT-07: registro inmutable de un cambio de precio de venta o de costo
/// (quién, cuándo, antes y después). Nunca se edita ni se borra.
/// </summary>
public sealed class HistorialPrecio : Entity, ITenantEntity
{
    public Guid TenantId { get; private set; }
    public Guid ProductoId { get; private set; }
    public decimal? PrecioAnterior { get; private set; }
    public decimal? PrecioNuevo { get; private set; }
    public decimal? CostoAnterior { get; private set; }
    public decimal? CostoNuevo { get; private set; }
    public OrigenPrecio Origen { get; private set; }
    public Guid? UsuarioId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }

    private HistorialPrecio() { }

    internal HistorialPrecio(
        Producto producto, decimal? precioAnterior, decimal? costoAnterior,
        OrigenPrecio origen, Guid? usuarioId, DateTimeOffset fecha)
    {
        TenantId = producto.TenantId;
        ProductoId = producto.Id;
        PrecioAnterior = precioAnterior;
        PrecioNuevo = producto.PrecioVenta;
        CostoAnterior = costoAnterior;
        CostoNuevo = producto.CostoPromedio;
        Origen = origen;
        UsuarioId = usuarioId;
        Fecha = fecha;
    }
}
