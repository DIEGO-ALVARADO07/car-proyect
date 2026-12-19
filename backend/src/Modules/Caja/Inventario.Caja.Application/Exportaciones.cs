using Inventario.SharedKernel.Application;

namespace Inventario.Caja.Application;

/// <summary>RF-REP-01: gastos en Excel con los filtros del listado (el vendedor, solo los suyos), con el total.</summary>
public sealed class ExportarGastosHandler(ListarGastosHandler listar, IGeneradorExcel excel)
{
    public async Task<Result<byte[]>> HandleAsync(GastosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var resultado = await listar.HandleAsync(query with { Exportar = true }, ct);
        if (!resultado.IsSuccess) return Result.Failure<byte[]>(resultado.Error!);

        var filas = resultado.Value.Items.Select(g => new object?[]
        {
            g.Fecha, g.CategoriaNombre, g.Descripcion, g.Valor, Exportacion.Texto(g.MetodoPago), g.SesionCajaId is not null,
            g.RegistradoPorNombre, Exportacion.Texto(g.Estado),
        }).ToList();
        filas.Add(["TOTAL", null, null, resultado.Value.Total, null, null, null, null]);
        return Result.Success(excel.Libro([new HojaExcel("Gastos",
            ["Fecha", "Categoría", "Descripción", "Valor", "Método de pago", "Salió de la caja", "Registró", "Estado"], filas)]));
    }
}
