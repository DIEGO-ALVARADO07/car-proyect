using System.Globalization;
using ClosedXML.Excel;
using Inventario.Importacion.Application;
using Inventario.Importacion.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Archivos;

namespace Inventario.Importacion.Infrastructure;

/// <summary>Lectura y generación de .xlsx con ClosedXML.</summary>
internal sealed class ArchivosExcel : IArchivosExcel
{
    private const int MaxColumnas = 80;
    private const string HojaDatos = "Productos";

    public Result<HojaLeida> Leer(Stream archivo, int maxFilas)
    {
        ArgumentNullException.ThrowIfNull(archivo);
        if (RevisorExcel.Problema(archivo) is { } problema) return Result.Failure<HojaLeida>(ImportacionErrores.Archivo(problema));
        XLWorkbook libro;
        try
        {
            libro = new XLWorkbook(archivo);
        }
#pragma warning disable CA1031 // Cualquier archivo dañado o que no sea .xlsx debe volver como mensaje claro, no como error 500.
        catch (Exception)
#pragma warning restore CA1031
        {
            return Result.Failure<HojaLeida>(ImportacionErrores.Archivo(
                "No se pudo leer el archivo. Verifique que sea un Excel .xlsx válido y que no tenga contraseña."));
        }

        using (libro)
        {
            // La hoja "Productos" de la plantilla; si no está, la primera con datos.
            var hoja = libro.Worksheets.FirstOrDefault(h => h.Name.Equals(HojaDatos, StringComparison.OrdinalIgnoreCase)
                    && h.FirstRowUsed() is not null)
                ?? libro.Worksheets.FirstOrDefault(h => h.FirstRowUsed() is not null);
            var rango = hoja?.RangeUsed();
            if (hoja is null || rango is null) return Result.Failure<HojaLeida>(ImportacionErrores.SinFilas);

            var filaEncabezados = rango.FirstRow().RowNumber();
            var primeraColumna = rango.FirstColumn().ColumnNumber();
            var ultimaColumna = Math.Min(rango.LastColumn().ColumnNumber(), primeraColumna + MaxColumnas - 1);
            var ultimaFila = rango.LastRow().RowNumber();

            var encabezados = Enumerable.Range(primeraColumna, ultimaColumna - primeraColumna + 1)
                .Select(c => hoja.Cell(filaEncabezados, c).GetFormattedString().Trim())
                .ToList();

            var filas = new List<(int, IReadOnlyList<Celda>)>();
            for (var numero = filaEncabezados + 1; numero <= ultimaFila; numero++)
            {
                var celdas = Enumerable.Range(primeraColumna, ultimaColumna - primeraColumna + 1)
                    .Select(c => Leer(hoja.Cell(numero, c)))
                    .ToList();
                if (celdas.All(c => string.IsNullOrWhiteSpace(c.Texto))) continue;

                if (filas.Count == maxFilas)
                    return Result.Failure<HojaLeida>(ImportacionErrores.Archivo(
                        $"El archivo tiene más de {maxFilas:N0} filas con datos. Divídalo en varios archivos."));
                filas.Add((numero, celdas));
            }

            return Result.Success(new HojaLeida(encabezados, filas));
        }
    }

    /// <summary>Texto como se ve; si la celda es numérica, también el número exacto (sin redondeo de formato).</summary>
    private static Celda Leer(IXLCell celda)
    {
        var valor = celda.CachedValue;
        return valor.Type switch
        {
            XLDataType.Number => new Celda(((decimal)valor.GetNumber()).ToString(CultureInfo.InvariantCulture), (decimal)valor.GetNumber()),
            XLDataType.Boolean => new Celda(valor.GetBoolean() ? "Sí" : "No"),
            XLDataType.DateTime => new Celda(valor.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            XLDataType.Blank or XLDataType.Error => new Celda(""),
            _ => new Celda(celda.GetFormattedString()),
        };
    }

    public byte[] Plantilla(IReadOnlyList<Columna> columnas, IReadOnlyList<IReadOnlyDictionary<string, string>> ejemplos,
        IReadOnlyList<string> instrucciones)
    {
        ArgumentNullException.ThrowIfNull(columnas);
        ArgumentNullException.ThrowIfNull(ejemplos);
        ArgumentNullException.ThrowIfNull(instrucciones);

        using var libro = new XLWorkbook();
        var datos = libro.AddWorksheet(HojaDatos);
        EscribirEncabezados(datos, columnas.Select(c => c.Titulo).ToList());
        for (var i = 0; i < columnas.Count; i++)
        {
            var celda = datos.Cell(1, i + 1);
            celda.CreateComment().AddText(columnas[i].Ayuda);
            if (columnas[i].Opciones is { Count: > 0 } opciones)
            {
                // Lista desplegable para atributos de tipo opción (lado, origen...).
                var validacion = datos.Range(2, i + 1, 5000, i + 1).CreateDataValidation();
                validacion.List("\"" + string.Join(",", opciones) + "\"", true);
                validacion.IgnoreBlanks = true;
            }
        }
        datos.Columns(1, columnas.Count).Width = 18;
        datos.SheetView.FreezeRows(1);

        var ayuda = libro.AddWorksheet("Instrucciones");
        ayuda.Cell(1, 1).Value = "Cómo llenar la plantilla";
        ayuda.Cell(1, 1).Style.Font.Bold = true;
        ayuda.Cell(1, 1).Style.Font.FontSize = 14;
        for (var i = 0; i < instrucciones.Count; i++) ayuda.Cell(i + 3, 1).Value = $"{i + 1}. {instrucciones[i]}";

        var filaColumnas = instrucciones.Count + 5;
        ayuda.Cell(filaColumnas, 1).Value = "Columna";
        ayuda.Cell(filaColumnas, 2).Value = "Para qué sirve";
        ayuda.Range(filaColumnas, 1, filaColumnas, 2).Style.Font.Bold = true;
        for (var i = 0; i < columnas.Count; i++)
        {
            ayuda.Cell(filaColumnas + 1 + i, 1).Value = columnas[i].Titulo;
            ayuda.Cell(filaColumnas + 1 + i, 2).Value = columnas[i].Ayuda +
                (columnas[i].Opciones is { Count: > 0 } o ? $" Opciones: {string.Join(", ", o)}." : "");
        }
        ayuda.Column(1).Width = 24;
        ayuda.Column(2).Width = 110;

        var hojaEjemplos = libro.AddWorksheet("Ejemplos");
        EscribirEncabezados(hojaEjemplos, columnas.Select(c => c.Titulo).ToList());
        for (var f = 0; f < ejemplos.Count; f++)
        {
            for (var c = 0; c < columnas.Count; c++)
            {
                if (ejemplos[f].TryGetValue(columnas[c].Clave, out var valor)) hojaEjemplos.Cell(f + 2, c + 1).Value = valor;
            }
        }
        hojaEjemplos.Columns(1, columnas.Count).Width = 18;

        return Guardar(libro);
    }

    public byte[] Reporte(IReadOnlyList<string> encabezados, IReadOnlyList<IReadOnlyList<string>> filas)
    {
        ArgumentNullException.ThrowIfNull(encabezados);
        ArgumentNullException.ThrowIfNull(filas);

        using var libro = new XLWorkbook();
        var hoja = libro.AddWorksheet("Filas con problemas");
        EscribirEncabezados(hoja, encabezados);
        for (var f = 0; f < filas.Count; f++)
        {
            for (var c = 0; c < filas[f].Count; c++)
            {
                // La primera columna es el número de fila: como número, para poder ordenar.
                hoja.Cell(f + 2, c + 1).Value = c == 0 && int.TryParse(filas[f][c], CultureInfo.InvariantCulture, out var numero)
                    ? numero
                    : filas[f][c];
            }
        }
        hoja.Columns().AdjustToContents(1, Math.Min(filas.Count + 1, 200));
        hoja.Column(5).Width = 80;
        hoja.SheetView.FreezeRows(1);
        return Guardar(libro);
    }

    private static void EscribirEncabezados(IXLWorksheet hoja, IReadOnlyList<string> encabezados)
    {
        for (var i = 0; i < encabezados.Count; i++) hoja.Cell(1, i + 1).Value = encabezados[i];
        var fila = hoja.Range(1, 1, 1, Math.Max(encabezados.Count, 1));
        fila.Style.Font.Bold = true;
        fila.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F0FE");
    }

    private static byte[] Guardar(XLWorkbook libro)
    {
        using var memoria = new MemoryStream();
        libro.SaveAs(memoria);
        return memoria.ToArray();
    }
}
