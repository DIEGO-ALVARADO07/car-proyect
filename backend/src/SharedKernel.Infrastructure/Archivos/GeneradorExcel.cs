using ClosedXML.Excel;
using Inventario.SharedKernel.Application;

namespace Inventario.SharedKernel.Infrastructure.Archivos;

/// <summary>RF-REP-01 y RF-FIN-06: libro de Excel con una o varias hojas (ClosedXML), con filtros y encabezado fijo.</summary>
public sealed class GeneradorExcel : IGeneradorExcel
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
            case DateOnly fecha:
                celda.Value = fecha.ToDateTime(TimeOnly.MinValue);
                celda.Style.DateFormat.Format = "yyyy-mm-dd";
                return;
            case DateTime fechaHora:
                celda.Value = fechaHora;
                celda.Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
                return;
            case bool b:
                celda.Value = b ? "Sí" : "No";
                return;
            default:
                celda.Value = valor.ToString();
                return;
        }
    }
}
