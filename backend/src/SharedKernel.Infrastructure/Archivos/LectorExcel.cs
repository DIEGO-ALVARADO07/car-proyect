using System.Globalization;
using ClosedXML.Excel;
using Inventario.SharedKernel.Application;

namespace Inventario.SharedKernel.Infrastructure.Archivos;

/// <summary>Lee la primera hoja con datos: la primera fila son los encabezados; se saltan las filas vacías.</summary>
public sealed class LectorExcel : ILectorExcel
{
    private const int MaxColumnas = 40;

    public Result<TablaExcel> Leer(Stream archivo, int maxFilas)
    {
        ArgumentNullException.ThrowIfNull(archivo);
        if (RevisorExcel.Problema(archivo) is { } problema) return Result.Failure<TablaExcel>(AppError.Validation("excel.archivo", problema));
        XLWorkbook libro;
        try
        {
            libro = new XLWorkbook(archivo);
        }
#pragma warning disable CA1031 // Un archivo dañado o que no es .xlsx vuelve como mensaje claro, no como error 500.
        catch (Exception)
#pragma warning restore CA1031
        {
            return Result.Failure<TablaExcel>(AppError.Validation("excel.archivo",
                "No se pudo leer el archivo. Verifique que sea un Excel .xlsx válido y que no tenga contraseña."));
        }

        using (libro)
        {
            var hoja = libro.Worksheets.FirstOrDefault(h => h.FirstRowUsed() is not null);
            var rango = hoja?.RangeUsed();
            if (hoja is null || rango is null) return Result.Failure<TablaExcel>(AppError.Validation("excel.vacio", "El archivo no tiene datos."));

            var filaEncabezados = rango.FirstRow().RowNumber();
            var primera = rango.FirstColumn().ColumnNumber();
            var ultima = Math.Min(rango.LastColumn().ColumnNumber(), primera + MaxColumnas - 1);
            var encabezados = Enumerable.Range(primera, ultima - primera + 1)
                .Select(c => hoja.Cell(filaEncabezados, c).GetFormattedString().Trim()).ToList();

            var filas = new List<(int, IReadOnlyList<string>)>();
            for (var numero = filaEncabezados + 1; numero <= rango.LastRow().RowNumber(); numero++)
            {
                var celdas = Enumerable.Range(primera, ultima - primera + 1).Select(c => Texto(hoja.Cell(numero, c))).ToList();
                if (celdas.All(string.IsNullOrWhiteSpace)) continue;
                if (filas.Count == maxFilas)
                    return Result.Failure<TablaExcel>(AppError.Validation("excel.filas", $"El archivo tiene más de {maxFilas:N0} filas con datos."));
                filas.Add((numero, celdas));
            }
            return Result.Success(new TablaExcel(encabezados, filas));
        }
    }

    /// <summary>Los números se leen sin formato regional (12,5 en la celda → "12.5").</summary>
    private static string Texto(IXLCell celda) => celda.DataType == XLDataType.Number
        ? celda.GetDouble().ToString(CultureInfo.InvariantCulture)
        : celda.GetFormattedString().Trim();
}
