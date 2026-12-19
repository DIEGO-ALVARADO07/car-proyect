using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Existencias.Application;

/// <param name="UltimaVenta">Null = nunca se ha vendido.</param>
/// <param name="ValorInmovilizado">Stock × costo promedio (solo con permiso de ver costos).</param>
public sealed record SinMovimientoDto(
    Guid ProductoId, string Referencia, string? Nombre, string? Ubicacion, decimal Stock, decimal? CostoPromedio, decimal? ValorInmovilizado,
    DateTimeOffset? UltimaVenta, int? DiasSinVender);

/// <summary>Resumen del inventario quieto: cuántos productos y cuánto dinero (al costo) hay en ellos.</summary>
public sealed record InventarioQuietoDto(int Dias, int Productos, decimal Unidades, decimal? ValorInmovilizado, List<SinMovimientoDto> Items);

/// <summary>
/// RF-REP-02: productos con stock que no se han vendido en los últimos N días (o nunca), para detectar
/// inventario quieto. Por sucursal o en total; los que llevan más tiempo quietos primero.
/// </summary>
public sealed class ProductosSinMovimientoHandler(IExistenciasDbContext db, TimeProvider clock)
{
    public const int MaxDias = 730;

    public async Task<Result<InventarioQuietoDto>> HandleAsync(int? dias, Guid? sucursalId, bool verCostos, CancellationToken ct)
    {
        var n = dias ?? 90;
        if (n is < 1 or > MaxDias) return Result.Failure<InventarioQuietoDto>(AppError.Validation("inventario.dias", $"Los días deben estar entre 1 y {MaxDias}."));
        var ahora = clock.GetUtcNow();
        var limite = ahora.AddDays(-n);

        var stock = await db.Existencias
            .Where(e => sucursalId == null || e.SucursalId == sucursalId)
            .GroupBy(e => e.ProductoId)
            .Select(g => new { ProductoId = g.Key, Cantidad = g.Sum(e => e.Cantidad) })
            .Where(g => g.Cantidad > 0)
            .ToListAsync(ct);
        var ids = stock.Select(s => s.ProductoId).ToList();

        var ultimas = await db.Movimientos
            .Where(m => m.Tipo == TipoMovimiento.Venta && ids.Contains(m.ProductoId) && (sucursalId == null || m.SucursalId == sucursalId))
            .GroupBy(m => m.ProductoId)
            .Select(g => new { ProductoId = g.Key, Fecha = g.Max(m => m.Fecha) })
            .ToDictionaryAsync(g => g.ProductoId, g => g.Fecha, ct);
        var quietos = stock.Where(s => !ultimas.TryGetValue(s.ProductoId, out var fecha) || fecha < limite).ToList();
        var quietosIds = quietos.Select(q => q.ProductoId).ToList();

        var productos = await db.Productos.Where(p => quietosIds.Contains(p.Id) && p.Estado != "inactivo")
            .Select(p => new { p.Id, p.Referencia, p.Nombre, p.Ubicacion, p.CostoPromedio }).ToDictionaryAsync(p => p.Id, ct);
        var items = quietos
            .Where(q => productos.ContainsKey(q.ProductoId))
            .Select(q =>
            {
                var p = productos[q.ProductoId];
                DateTimeOffset? ultima = ultimas.TryGetValue(q.ProductoId, out var f) ? f : null;
                return new SinMovimientoDto(p.Id, p.Referencia, p.Nombre, p.Ubicacion, q.Cantidad, verCostos ? p.CostoPromedio : null,
                    verCostos ? decimal.Round(q.Cantidad * (p.CostoPromedio ?? 0), 2) : null, ultima,
                    ultima is { } u ? (int)(ahora - u).TotalDays : null);
            })
            .OrderByDescending(i => i.UltimaVenta is null).ThenByDescending(i => i.DiasSinVender).ThenByDescending(i => i.ValorInmovilizado)
            .ToList();

        return Result.Success(new InventarioQuietoDto(n, items.Count, items.Sum(i => i.Stock),
            verCostos ? items.Sum(i => i.ValorInmovilizado ?? 0) : null, items));
    }
}

/// <summary>RF-REP-01/02: el inventario quieto en Excel.</summary>
public sealed class ExportarSinMovimientoHandler(ProductosSinMovimientoHandler consultar, IZonaHorariaEmpresa zonaEmpresa, IGeneradorExcel excel)
{
    public async Task<Result<byte[]>> HandleAsync(int? dias, Guid? sucursalId, bool verCostos, CancellationToken ct)
    {
        var resultado = await consultar.HandleAsync(dias, sucursalId, verCostos, ct);
        if (!resultado.IsSuccess) return Result.Failure<byte[]>(resultado.Error!);
        var zona = await zonaEmpresa.ZonaAsync(ct);

        List<string> encabezados = ["Referencia", "Nombre", "Ubicación", "Stock"];
        if (verCostos) encabezados.AddRange(["Costo promedio", "Valor inmovilizado"]);
        encabezados.AddRange(["Última venta", "Días sin vender"]);
        var filas = resultado.Value.Items.Select(i =>
        {
            List<object?> fila = [i.Referencia, i.Nombre, i.Ubicacion, i.Stock];
            if (verCostos) fila.AddRange([i.CostoPromedio, i.ValorInmovilizado]);
            fila.AddRange([i.UltimaVenta is { } u ? SharedKernel.Domain.FechaEmpresa.Local(u, zona).DateTime : "Nunca", i.DiasSinVender]);
            return fila.ToArray();
        }).ToList();
        return Result.Success(excel.Libro([new HojaExcel($"Sin ventas en {resultado.Value.Dias} días", encabezados, filas)]));
    }
}
