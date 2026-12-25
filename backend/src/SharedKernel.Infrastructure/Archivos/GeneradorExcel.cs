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
            var cabecera = hoja.Cabecera ?? [];
            for (var i = 0; i < cabecera.Count; i++)
            {
                ws.Cell(i + 1, 1).Value = cabecera[i].Dato;
                ws.Cell(i + 1, 1).Style.Font.Bold = true;
                ws.Cell(i + 1, 2).Value = cabecera[i].Valor;
            }

            // La tabla empieza en la primera fila o, si hay cabecera, después de ella y de una fila en blanco.
            var inicio = cabecera.Count == 0 ? 1 : cabecera.Count + 2;
            var ultima = inicio + hoja.Filas.Count;
            for (var c = 0; c < hoja.Encabezados.Count; c++) ws.Cell(inicio, c + 1).Value = hoja.Encabezados[c];
            var titulos = ws.Range(inicio, 1, inicio, hoja.Encabezados.Count);
            titulos.Style.Font.Bold = true;
            titulos.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F1");

            for (var f = 0; f < hoja.Filas.Count; f++)
                for (var c = 0; c < hoja.Filas[f].Length; c++)
                    Escribir(ws.Cell(inicio + 1 + f, c + 1), hoja.Filas[f][c]);

            if (hoja.Filas.Count > 0) ws.Range(inicio, 1, ultima, hoja.Encabezados.Count).SetAutoFilter();
            ws.SheetView.FreezeRows(inicio);
            ws.Columns(1, hoja.Encabezados.Count).AdjustToContents(inicio, ultima, 10.0, 60.0);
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
                // Con un solo formato, Excel muestra el entero 120000 como "120.000," (separador sin decimales).
                celda.Style.NumberFormat.Format = d == decimal.Truncate(d) ? "#,##0" : "#,##0.###";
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
                // Texto literal: si se edita la celda, una referencia "00123" no pierde sus ceros.
                celda.Value = valor.ToString();
                celda.Style.NumberFormat.Format = "@";
                return;
        }
    }
}
