using ClosedXML.Excel;
using Inventario.Finanzas.Application;

namespace Inventario.Finanzas.Infrastructure;

/// <summary>RF-FIN-06: libro de Excel con varias hojas (ClosedXML).</summary>
internal sealed class ExcelFinanzas : IExcelFinanzas
{
    public byte[] Libro(IReadOnlyList<HojaExcel> hojas)
    {
        ArgumentNullException.ThrowIfNull(hojas);
        using var libro = new XLWorkbook();
        foreach (var hoja in hojas)
        {
            var ws = libro.AddWorksheet(hoja.Nombre.Length > 31 ? hoja.Nombre[..31] : hoja.Nombre);
            for (var c = 0; c < hoja.Encabezados.Count; c++) ws.Cell(1, c + 1).Value = hoja.Encabezados[c];
            var titulos = ws.Range(1, 1, 1, hoja.Encabezados.Count);
            titulos.Style.Font.Bold = true;
            titulos.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F1");

            for (var f = 0; f < hoja.Filas.Count; f++)
                for (var c = 0; c < hoja.Filas[f].Length; c++)
                    Escribir(ws.Cell(f + 2, c + 1), hoja.Filas[f][c]);

            if (hoja.Filas.Count > 0) ws.Range(1, 1, hoja.Filas.Count + 1, hoja.Encabezados.Count).SetAutoFilter();
            ws.SheetView.FreezeRows(1);
            ws.Columns(1, hoja.Encabezados.Count).AdjustToContents(1, hoja.Filas.Count + 1, 10.0, 60.0);
        }

        using var salida = new MemoryStream();
        libro.SaveAs(salida);
        return salida.ToArray();
    }

    private static void Escribir(IXLCell celda, object? valor)
    {
        switch (valor)
        {
            case null:
                return;
            case decimal d:
                celda.Value = d;
                celda.Style.NumberFormat.Format = "#,##0.##";
                return;
            case int i:
                celda.Value = i;
                return;
            default:
                celda.Value = valor.ToString();
                return;
        }
    }
}
