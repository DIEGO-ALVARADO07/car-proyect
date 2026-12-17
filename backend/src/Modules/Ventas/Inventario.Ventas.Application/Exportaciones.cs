using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;

namespace Inventario.Ventas.Application;

/// <summary>RF-REP-01: ventas en Excel con los filtros del historial (el vendedor, solo las suyas).</summary>
public sealed class ExportarVentasHandler(ListarVentasHandler listar, IZonaHorariaEmpresa zonaEmpresa, IGeneradorExcel excel)
{
    public async Task<Result<byte[]>> HandleAsync(VentasQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var resultado = await listar.HandleAsync(query with { Exportar = true }, ct);
        if (!resultado.IsSuccess) return Result.Failure<byte[]>(resultado.Error!);

        var zona = await zonaEmpresa.ZonaAsync(ct);
        var filas = resultado.Value.Items.Select(v => new object?[]
        {
            v.Numero, FechaEmpresa.Local(v.Fecha, zona).DateTime, Exportacion.Texto(v.Tipo), Exportacion.Texto(v.Estado), v.VendedorNombre,
            v.ClienteNombre, v.Total, v.RequiereFacturaElectronica, Exportacion.Texto(v.EstadoFacturacion), v.NumeroFacturaExterna,
        }).ToList();
        return Result.Success(excel.Libro([new HojaExcel("Ventas",
            ["Número", "Fecha", "Tipo", "Estado", "Vendedor", "Cliente", "Total", "Requiere factura electrónica", "Facturación", "N.º factura"],
            filas)]));
    }
}
