using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;

namespace Inventario.Existencias.Application;

/// <summary>RF-REP-01: kardex de un producto en Excel con los filtros de la consulta (costo solo con permiso).</summary>
public sealed class ExportarKardexHandler(ConsultarKardexHandler consultar, IZonaHorariaEmpresa zonaEmpresa, IGeneradorExcel excel)
{
    public async Task<Result<byte[]>> HandleAsync(KardexQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var resultado = await consultar.HandleAsync(query with { Exportar = true }, ct);
        if (!resultado.IsSuccess) return Result.Failure<byte[]>(resultado.Error!);

        var zona = await zonaEmpresa.ZonaAsync(ct);
        var costos = query.VerCostos;
        List<string> encabezados = ["Fecha", "Sucursal", "Tipo", "Cantidad"];
        if (costos) encabezados.Add("Costo unitario");
        encabezados.AddRange(["Saldo", "Documento", "Motivo"]);

        var filas = resultado.Value.Items.Select(m =>
        {
            List<object?> fila = [FechaEmpresa.Local(m.Fecha, zona).DateTime, m.SucursalNombre, Exportacion.Texto(m.Tipo), m.Cantidad];
            if (costos) fila.Add(m.CostoUnitario);
            fila.AddRange([m.SaldoResultante, m.DocumentoTipo, m.Motivo]);
            return fila.ToArray();
        }).ToList();
        return Result.Success(excel.Libro([new HojaExcel("Kardex", encabezados, filas)]));
    }
}
