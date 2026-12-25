using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Compras.Application;

/// <param name="SucursalId">Stock de una sucursal; null = la suma de todas.</param>
/// <param name="Proveedor">Texto: nombre o código/alias del proveedor (RF-COM-02).</param>
/// <param name="ProductoIds">Solo estos productos (exportar los seleccionados, RF-COM-03).</param>
public sealed record FaltantesQuery(
    Guid? SucursalId,
    Guid? ProveedorId,
    string? Proveedor,
    Guid? CategoriaId,
    Guid? MarcaId,
    IReadOnlyList<Guid>? ProductoIds,
    bool VerCostos);

/// <summary>RF-COM-01 / 02: productos con stock en o por debajo del mínimo, con cantidad sugerida.</summary>
public sealed class ListarFaltantesHandler(IComprasDbContext db, ITenantContext tenant)
{
    public async Task<Result<List<FaltanteDto>>> HandleAsync(FaltantesQuery query, CancellationToken ct) =>
        tenant.TenantId is null
            ? Result.Failure<List<FaltanteDto>>(ComprasErrores.SinEmpresa)
            : Result.Success(await ConsultaFaltantes.CalcularAsync(db, query, ct));
}

/// <summary>RF-COM-02: vista agrupada por proveedor, con el costo estimado de pedir lo sugerido.</summary>
public sealed class FaltantesPorProveedorHandler(IComprasDbContext db, ITenantContext tenant)
{
    public async Task<Result<List<GrupoFaltantesDto>>> HandleAsync(FaltantesQuery query, CancellationToken ct)
    {
        if (tenant.TenantId is null) return Result.Failure<List<GrupoFaltantesDto>>(ComprasErrores.SinEmpresa);
        var faltantes = await ConsultaFaltantes.CalcularAsync(db, query, ct);
        return Result.Success(faltantes
            .GroupBy(f => f.ProveedorId)
            .Select(g => new GrupoFaltantesDto(
                g.Key, g.First().ProveedorNombre ?? "Sin proveedor", g.First().ProveedorCodigo,
                query.VerCostos ? g.Sum(f => decimal.Round(f.CantidadSugerida * (f.CostoProveedor ?? 0), 2)) : 0,
                [.. g]))
            .OrderBy(g => g.ProveedorId is null)
            .ThenBy(g => g.ProveedorNombre, StringComparer.CurrentCultureIgnoreCase)
            .ToList());
    }
}

/// <summary>
/// RF-COM-03: Excel de los faltantes filtrados o seleccionados, con el código/alias y la
/// referencia del proveedor para pasárselo tal cual.
/// </summary>
public sealed class ExportarFaltantesHandler(IComprasDbContext db, IGeneradorExcel excel, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<ArchivoDto>> HandleAsync(FaltantesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ArchivoDto>(ComprasErrores.SinEmpresa);
        var faltantes = await ConsultaFaltantes.CalcularAsync(db, query, ct);

        string[] encabezados =
        [
            "Referencia", "Producto", "Marca", "Categoría", "Unidad", "Stock actual", "Mínimo", "Máximo", "Cantidad sugerida",
            "Proveedor", "Código proveedor", "Referencia proveedor", .. (query.VerCostos ? ["Costo proveedor"] : Array.Empty<string>()),
        ];
        var filas = faltantes.Select(f => (object?[])
        [
            f.Referencia, f.Nombre, f.Marca, f.Categoria, f.UnidadMedida, f.StockActual, f.StockMinimo, f.StockMaximo,
            f.CantidadSugerida, f.ProveedorNombre, f.ProveedorCodigo, f.ReferenciaProveedor,
            .. (query.VerCostos ? new object?[] { f.CostoProveedor } : []),
        ]).ToList();

        var hoy = await ContextoCompras.HoyAsync(db, tenantId, clock, ct);
        var contenido = excel.Libro([new HojaExcel("Faltantes", encabezados, filas,
            [("Faltantes al", hoy.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))])]);
        return Result.Success(new ArchivoDto(contenido, $"faltantes-{hoy:yyyyMMdd}.xlsx"));
    }
}

internal static class ConsultaFaltantes
{
    /// <summary>Máximo − actual; sin máximo, el objetivo es el doble del mínimo. Nunca menos que el mínimo.</summary>
    public static decimal Sugerida(decimal actual, decimal minimo, decimal? maximo)
    {
        var objetivo = maximo ?? minimo * 2;
        var sugerida = objetivo - actual;
        return sugerida > 0 ? sugerida : minimo;
    }

    public static async Task<List<FaltanteDto>> CalcularAsync(IComprasDbContext db, FaltantesQuery q, CancellationToken ct)
    {
        // Solo productos con mínimo configurado; los inactivos no se piden.
        var productos = db.Productos.Where(p => p.StockMinimo > 0 && p.Estado != "inactivo");
        if (q.CategoriaId is { } categoriaId) productos = productos.Where(p => p.CategoriaId == categoriaId);
        if (q.MarcaId is { } marcaId) productos = productos.Where(p => p.MarcaId == marcaId);
        if (q.ProductoIds is { Count: > 0 } seleccion) productos = productos.Where(p => seleccion.Contains(p.Id));
        if (q.ProveedorId is { } proveedorId)
            productos = productos.Where(p => db.ProductoProveedores.Any(pp => pp.ProductoId == p.Id && pp.ProveedorId == proveedorId));

        var proveedoresTexto = await ProveedoresPorTextoAsync(db, q.Proveedor, ct);
        if (proveedoresTexto is not null)
            productos = productos.Where(p => db.ProductoProveedores.Any(pp => pp.ProductoId == p.Id && proveedoresTexto.Contains(pp.ProveedorId)));

        var sucursalId = q.SucursalId;
        var filas = await productos
            .Select(p => new
            {
                Producto = p,
                Actual = db.Existencias.Where(e => e.ProductoId == p.Id && (sucursalId == null || e.SucursalId == sucursalId))
                    .Sum(e => (decimal?)e.Cantidad) ?? 0,
                Categoria = db.Categorias.Where(c => c.Id == p.CategoriaId).Select(c => c.Nombre).FirstOrDefault(),
                Marca = db.Marcas.Where(m => m.Id == p.MarcaId).Select(m => m.Nombre).FirstOrDefault(),
            })
            .Where(x => x.Actual <= x.Producto.StockMinimo)
            .OrderBy(x => x.Producto.Referencia)
            .ToListAsync(ct);

        var ids = filas.Select(f => f.Producto.Id).ToList();
        var vinculos = await db.ProductoProveedores.Where(pp => ids.Contains(pp.ProductoId)).ToListAsync(ct);
        var proveedorIds = vinculos.Select(v => v.ProveedorId).Distinct().ToList();
        var proveedores = await db.Proveedores.Where(p => proveedorIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        return [.. filas.Select(f =>
        {
            var propios = vinculos.Where(v => v.ProductoId == f.Producto.Id).ToList();
            // El proveedor de la fila: el filtrado; si no, el principal (o el único que tenga).
            var vinculo = propios.FirstOrDefault(v => v.ProveedorId == q.ProveedorId)
                ?? (proveedoresTexto is not null ? propios.FirstOrDefault(v => proveedoresTexto.Contains(v.ProveedorId)) : null)
                ?? propios.FirstOrDefault(v => v.EsPrincipal)
                ?? propios.FirstOrDefault();
            var proveedor = vinculo is not null ? proveedores.GetValueOrDefault(vinculo.ProveedorId) : null;
            return new FaltanteDto(
                f.Producto.Id, f.Producto.Referencia, f.Producto.Nombre, f.Categoria, f.Marca, f.Producto.UnidadMedida, f.Actual,
                f.Producto.StockMinimo, f.Producto.StockMaximo, Sugerida(f.Actual, f.Producto.StockMinimo, f.Producto.StockMaximo),
                proveedor?.Id, proveedor?.Nombre, proveedor?.Codigo, vinculo?.ReferenciaProveedor,
                q.VerCostos ? vinculo?.Costo : null, Math.Max(0, propios.Count - 1));
        })];
    }

    /// <summary>Proveedores cuyo nombre o código/alias contiene el texto (null = sin filtro).</summary>
    private static async Task<List<Guid>?> ProveedoresPorTextoAsync(IComprasDbContext db, string? texto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var buscado = texto.Trim().ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // ToUpper se traduce a SQL (upper), no corre en .NET
        return await db.Proveedores
            .Where(p => p.Nombre.ToUpper().Contains(buscado) || (p.Codigo != null && p.Codigo.ToUpper().Contains(buscado)))
            .Select(p => p.Id)
            .ToListAsync(ct);
#pragma warning restore CA1304, CA1311, CA1862
    }
}
