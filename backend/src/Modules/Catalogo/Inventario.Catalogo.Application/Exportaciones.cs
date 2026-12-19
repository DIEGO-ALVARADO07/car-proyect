using Inventario.SharedKernel.Application;

namespace Inventario.Catalogo.Application;

/// <summary>RF-REP-01: productos en Excel con los filtros del listado (costo y margen solo con permiso).</summary>
public sealed class ExportarProductosHandler(ListarProductosHandler listar, IGeneradorExcel excel)
{
    public async Task<byte[]> HandleAsync(ListarProductosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var productos = (await listar.HandleAsync(query with { Exportar = true }, ct)).Items;
        var costos = query.VerCostos;

        List<string> encabezados = ["Referencia", "Nombre", "Categoría", "Marca", "Unidad", "Precio de venta"];
        if (costos) encabezados.AddRange(["Costo promedio", "Margen %"]);
        encabezados.AddRange(["Stock", "Stock mínimo", "Stock máximo", "Ubicación", "Proveedor principal", "Estado", "Datos que faltan"]);

        var filas = productos.Select(p =>
        {
            List<object?> fila = [p.Referencia, p.Nombre, p.CategoriaNombre, p.MarcaNombre, p.UnidadMedida, p.PrecioVenta];
            if (costos) fila.AddRange([p.Costo, p.MargenPct]);
            fila.AddRange([p.Stock, p.StockMinimo, p.StockMaximo, p.Ubicacion, p.ProveedorPrincipalNombre, Exportacion.Texto(p.Estado),
                string.Join(", ", p.CamposFaltantes)]);
            return fila.ToArray();
        }).ToList();
        return excel.Libro([new HojaExcel("Productos", encabezados, filas)]);
    }
}

/// <summary>
/// RF-REP-01: inventario valorizado (stock total × costo promedio y a precio de venta), con los
/// filtros del listado de productos. Solo productos con stock distinto de cero; al final, los totales.
/// </summary>
public sealed class ExportarInventarioValorizadoHandler(ListarProductosHandler listar, IGeneradorExcel excel)
{
    public async Task<byte[]> HandleAsync(ListarProductosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var productos = (await listar.HandleAsync(query with { Exportar = true, VerCostos = true }, ct)).Items.Where(p => p.Stock != 0).ToList();

        var filas = productos.Select(p => new object?[]
        {
            p.Referencia, p.Nombre, p.CategoriaNombre, p.MarcaNombre, p.Stock, p.Costo, p.Stock * (p.Costo ?? 0),
            p.PrecioVenta, p.Stock * (p.PrecioVenta ?? 0),
        }).ToList();
        filas.Add(["TOTAL", null, null, null, productos.Sum(p => p.Stock), null, productos.Sum(p => p.Stock * (p.Costo ?? 0)), null,
            productos.Sum(p => p.Stock * (p.PrecioVenta ?? 0))]);

        return excel.Libro([new HojaExcel("Inventario valorizado",
            ["Referencia", "Nombre", "Categoría", "Marca", "Stock", "Costo promedio", "Valor al costo", "Precio de venta", "Valor a precio de venta"],
            filas)]);
    }
}
