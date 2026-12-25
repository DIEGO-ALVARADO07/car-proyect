using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

/// <summary>Un producto que entra con una recepción de mercancía.</summary>
/// <param name="StockAnterior">Stock total del producto (todas las sucursales) antes de esta entrada.</param>
/// <param name="PrecioVentaNuevo">Precio que validó el empleado en la revisión; null = no cambia.</param>
public sealed record EntradaCompra(
    Guid ProductoId,
    decimal Cantidad,
    decimal CostoUnitario,
    decimal StockAnterior,
    string? ReferenciaProveedor,
    decimal? PrecioVentaNuevo);

/// <summary>
/// Lo que el módulo Compras necesita del Catálogo al confirmar una recepción (RF-COM-06, RN-14,
/// RN-28): recalcula el costo promedio, deja el precio de venta que validó el empleado (con su
/// historial de origen "recepción") y actualiza el costo y la referencia de ese proveedor para el
/// producto. Guarda en el DbContext del Catálogo; quien llama lo envuelve en una
/// <see cref="IUnidadDeTrabajo"/> junto con el kardex y la recepción.
/// </summary>
public sealed class RecepcionCatalogo(ICatalogoDbContext db, IUsuarioActual usuario, TimeProvider clock)
{
    public static readonly AppError ProductoNoEncontrado =
        AppError.NotFound("producto.no_encontrado", "Uno de los productos de la recepción no existe.");

    /// <summary>Se llama antes de leer el stock: el costo promedio depende del stock y del costo que haya en ese momento.</summary>
    public Task ReservarProductosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct) => db.BloquearProductosAsync(productoIds, ct);

    public async Task<Result> AplicarAsync(Guid proveedorId, IReadOnlyList<EntradaCompra> entradas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        var ids = entradas.Select(e => e.ProductoId).Distinct().ToList();
        var productos = await db.Productos.Include(p => p.Proveedores)
            .Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (productos.Count != ids.Count) return Result.Failure(ProductoNoEncontrado);

        var ahora = clock.GetUtcNow();
        try
        {
            // Varias líneas del mismo producto se aplican una tras otra sobre el stock acumulado.
            foreach (var grupo in entradas.GroupBy(e => e.ProductoId))
            {
                var producto = productos[grupo.Key];
                var stock = grupo.First().StockAnterior;
                var costo = producto.CostoPromedio;
                decimal ultimoCosto = 0;
                foreach (var e in grupo)
                {
                    costo = CostoPromedio(stock, costo, e.Cantidad, e.CostoUnitario);
                    stock += e.Cantidad;
                    ultimoCosto = e.CostoUnitario;
                }

                var precio = grupo.LastOrDefault(e => e.PrecioVentaNuevo is not null)?.PrecioVentaNuevo ?? producto.PrecioVenta;
                var historial = producto.CambiarPrecios(precio, costo, OrigenPrecio.Recepcion, usuario.UsuarioId, ahora);
                if (historial is not null) db.HistorialPrecios.Add(historial);

                // RF-COM-06: el costo de ese proveedor es el de la factura; su referencia se recuerda
                // para reconocer el producto en las próximas facturas (RF-COM-11).
                var actual = producto.Proveedores.FirstOrDefault(p => p.ProveedorId == proveedorId);
                var referencia = grupo.LastOrDefault(e => !string.IsNullOrWhiteSpace(e.ReferenciaProveedor))?.ReferenciaProveedor
                    ?? actual?.ReferenciaProveedor;
                producto.AsignarProveedor(
                    new CondicionesProveedor(proveedorId, referencia, ultimoCosto, actual?.EsPrincipal ?? false, actual?.TiempoEntregaDias),
                    conservarCosto: false, ahora);
                await AsignacionProveedores.AsegurarMarcaAsync(db, producto, proveedorId, ahora, ct);
            }
        }
        catch (DomainException ex)
        {
            return Result.Failure(CatalogoErrores.Datos("producto", ex));
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>
    /// RN-14: (stock × costo actual + cantidad × costo de compra) / (stock + cantidad). Sin stock
    /// (o en negativo) o sin costo previo, el costo es el de la compra.
    /// </summary>
    public static decimal CostoPromedio(decimal stock, decimal? costoActual, decimal cantidad, decimal costoCompra)
    {
        if (stock <= 0 || costoActual is not { } actual) return costoCompra;
        return decimal.Round((stock * actual + cantidad * costoCompra) / (stock + cantidad), 2, MidpointRounding.AwayFromZero);
    }
}
