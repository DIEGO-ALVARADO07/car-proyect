using ClosedXML.Excel;
using Inventario.Compras.Application;

namespace Inventario.Compras.Infrastructure;

/// <summary>Excel de faltantes y de órdenes de compra (RF-COM-03, RF-COM-05) con ClosedXML.</summary>
internal sealed class ExcelCompras : IExcelCompras
{
    public byte[] Tabla(string hoja, IReadOnlyList<(string Dato, string Valor)> cabecera, IReadOnlyList<string> encabezados,
        IReadOnlyList<object?[]> filas)
    {
        ArgumentNullException.ThrowIfNull(cabecera);
        ArgumentNullException.ThrowIfNull(encabezados);
        ArgumentNullException.ThrowIfNull(filas);

        using var libro = new XLWorkbook();
        var ws = libro.AddWorksheet(hoja.Length > 31 ? hoja[..31] : hoja);

        var fila = 1;
        foreach (var (dato, valor) in cabecera)
        {
            ws.Cell(fila, 1).Value = dato;
            ws.Cell(fila, 1).Style.Font.Bold = true;
            ws.Cell(fila, 2).Value = valor;
            fila++;
        }
        if (cabecera.Count > 0) fila++;

        var inicio = fila;
        for (var c = 0; c < encabezados.Count; c++) ws.Cell(fila, c + 1).Value = encabezados[c];
        var titulos = ws.Range(fila, 1, fila, encabezados.Count);
        titulos.Style.Font.Bold = true;
        titulos.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F1");

        foreach (var valores in filas)
        {
            fila++;
            for (var c = 0; c < valores.Length; c++) Escribir(ws.Cell(fila, c + 1), valores[c]);
        }

        if (filas.Count > 0) ws.Range(inicio, 1, fila, encabezados.Count).SetAutoFilter();
        ws.SheetView.FreezeRows(inicio);
        ws.Columns(1, encabezados.Count).AdjustToContents(inicio, fila, 10.0, 50.0);

        using var salida = new MemoryStream();
        libro.SaveAs(salida);
        return salida.ToArray();
    }

    /// <summary>Números como números (se pueden sumar en Excel); lo demás como texto.</summary>
    private static void Escribir(IXLCell celda, object? valor)
    {
        switch (valor)
        {
            case null:
                return;
            case decimal d:
                celda.Value = d;
                celda.Style.NumberFormat.Format = d == decimal.Truncate(d) ? "#,##0" : "#,##0.###";
                return;
            case int i:
                celda.Value = i;
                return;
            default:
                // Texto literal: una referencia "00123" no debe perder sus ceros.
                celda.Value = valor.ToString();
                celda.Style.NumberFormat.Format = "@";
                return;
        }
    }
}
