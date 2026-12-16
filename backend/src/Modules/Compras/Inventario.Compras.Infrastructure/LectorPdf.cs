using Inventario.Compras.Application;
using Inventario.SharedKernel.Application;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Inventario.Compras.Infrastructure;

/// <summary>
/// Saca el texto de un PDF digital con PdfPig (local, sin costo por página). Arma los renglones como se
/// ven: junta las palabras que están a la misma altura y las ordena de izquierda a derecha, así cada
/// fila de la tabla de la factura queda en un solo renglón.
/// Un PDF escaneado no trae texto: <see cref="TextoPdf.TieneTexto"/> queda en false (necesitaría OCR).
/// </summary>
public sealed class LectorPdf : ILectorPdf
{
    private const int MaxPaginas = 50;

    public Result<TextoPdf> Leer(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        try
        {
            using var documento = PdfDocument.Open(contenido, new ParsingOptions { UseLenientParsing = true });
            var renglones = new List<string>();
            foreach (var pagina in documento.GetPages().Take(MaxPaginas)) renglones.AddRange(Renglones(pagina));
            return Result.Success(new TextoPdf(documento.NumberOfPages, renglones));
        }
#pragma warning disable CA1031 // PdfPig lanza excepciones de varios tipos ante un archivo dañado o cifrado: todas significan "no se puede leer".
        catch (Exception)
#pragma warning restore CA1031
        {
            return Result.Failure<TextoPdf>(ComprasErrores.PdfIlegible);
        }
    }

    private static IEnumerable<string> Renglones(Page pagina)
    {
        // El origen del PDF está abajo a la izquierda: de arriba hacia abajo = Bottom descendente.
        var palabras = pagina.GetWords().Where(p => !string.IsNullOrWhiteSpace(p.Text))
            .OrderByDescending(p => p.BoundingBox.Bottom).ThenBy(p => p.BoundingBox.Left).ToList();

        var actual = new List<Word>();
        double linea = 0, tolerancia = 0;
        foreach (var palabra in palabras)
        {
            var abajo = palabra.BoundingBox.Bottom;
            if (actual.Count > 0 && Math.Abs(abajo - linea) > tolerancia)
            {
                yield return Unir(actual);
                actual.Clear();
            }
            if (actual.Count == 0)
            {
                linea = abajo;
                tolerancia = Math.Max(2d, palabra.BoundingBox.Height * 0.5);
            }
            actual.Add(palabra);
        }
        if (actual.Count > 0) yield return Unir(actual);
    }

    private static string Unir(List<Word> palabras) =>
        string.Join(' ', palabras.OrderBy(p => p.BoundingBox.Left).Select(p => p.Text.Trim()));
}
