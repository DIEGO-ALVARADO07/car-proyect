using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Existencias.Application;

/// <param name="UltimaVenta">Null = nunca se ha vendido.</param>
/// <param name="ValorInmovilizado">Stock × costo promedio (solo con permiso de ver costos).</param>
public sealed record SinMovimientoDto(
    Guid ProductoId, string Referencia, string? Nombre, string? Ubicacion, decimal Stock, decimal? CostoPromedio, decimal? ValorInmovilizado,
    DateTimeOffset? UltimaVenta, int? DiasSinVender);

/// <summary>
/// Inventario quieto: cuántos productos y cuánto dinero (al costo) hay en ellos, y una página de la lista.
/// Los totales son de todos los productos, no solo de la página.
/// </summary>
public sealed record InventarioQuietoDto(
    int Dias, int Productos, decimal Unidades, decimal? ValorInmovilizado, IReadOnlyList<SinMovimientoDto> Items, int Numero, int Tamano);

public sealed record SinMovimientoQuery(int? Dias, Guid? SucursalId, int? Pagina, int? Tamano, bool VerCostos, bool Exportar = false);

/// <summary>
/// RF-REP-02: productos con stock que no se han vendido en los últimos N días (o nunca), para detectar
/// inventario quieto. Por sucursal o en total. Primero los que nunca se han vendido, de mayor a menor valor;
/// luego, los que llevan más tiempo sin venderse.
/// </summary>
public sealed class ProductosSinMovimientoHandler(IExistenciasDbContext db, TimeProvider clock)
{
    public const int MaxDias = 730;

    public async Task<Result<InventarioQuietoDto>> HandleAsync(SinMovimientoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (dias, sucursalId, verCostos) = (query.Dias ?? 90, query.SucursalId, query.VerCostos);
        if (dias is < 1 or > MaxDias) return Result.Failure<InventarioQuietoDto>(AppError.Validation("inventario.dias", $"Los días deben estar entre 1 y {MaxDias}."));
        var (numero, tamano) = Exportacion.Pagina(query.Pagina, query.Tamano, query.Exportar);
        var ahora = clock.GetUtcNow();
        var limite = ahora.AddDays(-dias);

        // Una fila corta por producto. El stock y la última venta se buscan por índice, uno a uno: unir los totales
        // de cada tabla en la base era más frágil (sin estadísticas al día, tras una importación grande, pasaba de 30 segundos).
        var productos = await db.Productos.Where(p => p.Estado != "inactivo")
            .Select(p => new
            {
                p.Id,
                p.Referencia,
                p.CostoPromedio,
                Stock = db.Existencias.Where(e => e.ProductoId == p.Id && (sucursalId == null || e.SucursalId == sucursalId)).Sum(e => (decimal?)e.Cantidad) ?? 0,
                UltimaVenta = db.Movimientos
                    .Where(m => m.ProductoId == p.Id && m.Tipo == TipoMovimiento.Venta && (sucursalId == null || m.SucursalId == sucursalId))
                    .Max(m => (DateTimeOffset?)m.Fecha),
            })
            .ToListAsync(ct);
        var quietos = productos
            .Where(p => p.Stock > 0 && (p.UltimaVenta is null || p.UltimaVenta < limite))
            .Select(p => new
            {
                p.Id, p.Referencia, p.CostoPromedio, p.Stock, p.UltimaVenta,
                Dias = p.UltimaVenta is { } ultima ? (int)(ahora - ultima).TotalDays : (int?)null,
                // Sin permiso de costos tampoco se ordena por valor: el orden los dejaría ver.
                Valor = verCostos ? decimal.Round(p.Stock * (p.CostoPromedio ?? 0), 2) : (decimal?)null,
            })
            .OrderByDescending(q => q.Dias is null).ThenByDescending(q => q.Dias).ThenByDescending(q => q.Valor)
            .ThenBy(q => q.Referencia, StringComparer.Ordinal)
            .ToList();

        var pagina = quietos.Skip((numero - 1) * tamano).Take(tamano).ToList();
        var ids = pagina.Select(q => q.Id).ToList();
        var datos = await db.Productos.Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Nombre, p.Ubicacion }).ToDictionaryAsync(p => p.Id, ct);
        var items = pagina.Select(q => new SinMovimientoDto(
            q.Id, q.Referencia, datos.GetValueOrDefault(q.Id)?.Nombre, datos.GetValueOrDefault(q.Id)?.Ubicacion, q.Stock,
            verCostos ? q.CostoPromedio : null, q.Valor, q.UltimaVenta, q.Dias)).ToList();
        return Result.Success(new InventarioQuietoDto(
            dias, quietos.Count, quietos.Sum(q => q.Stock), verCostos ? quietos.Sum(q => q.Valor ?? 0) : null, items, numero, tamano));
    }
}

/// <summary>RF-REP-01/02: el inventario quieto en Excel.</summary>
public sealed class ExportarSinMovimientoHandler(ProductosSinMovimientoHandler consultar, IZonaHorariaEmpresa zonaEmpresa, IGeneradorExcel excel)
{
    public async Task<Result<byte[]>> HandleAsync(int? dias, Guid? sucursalId, bool verCostos, CancellationToken ct)
    {
        var resultado = await consultar.HandleAsync(new SinMovimientoQuery(dias, sucursalId, null, null, verCostos, Exportar: true), ct);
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
