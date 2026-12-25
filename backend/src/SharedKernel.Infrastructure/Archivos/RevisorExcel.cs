using System.IO.Compression;

namespace Inventario.SharedKernel.Infrastructure.Archivos;

/// <summary>
/// RNF-SEG-09: comprueba que el contenido sea de verdad un libro .xlsx antes de leerlo. Un .xlsx es un
/// ZIP: se revisan la firma, el tipo declarado del libro, que solo traiga piezas de un Excel normal (sin
/// macros ni objetos incrustados) y cuánto ocupa descomprimido (un ZIP pequeño puede inflarse a gigas).
/// </summary>
public static class RevisorExcel
{
    private const int MaxPiezas = 2_000;
    private const long MaxDescomprimido = 100L * 1024 * 1024;
    private const int MaxTipos = 1024 * 1024;
    private const string TipoLibro = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private static readonly HashSet<string> Permitidas = new(StringComparer.OrdinalIgnoreCase)
    {
        ".xml", ".rels", ".vml", ".psmdcp", ".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".tif", ".tiff", ".emf", ".wmf", ".wdp", ".svg",
    };

    /// <summary>Carpetas de objetos incrustados, controles ActiveX y macros antiguas.</summary>
    private static readonly string[] CarpetasProhibidas = ["xl/embeddings/", "xl/activex/", "xl/macrosheets/", "xl/dialogsheets/"];

    /// <returns>Mensaje para el usuario, o null si el libro sirve. Deja el archivo al inicio.</returns>
    public static string? Problema(Stream archivo)
    {
        ArgumentNullException.ThrowIfNull(archivo);
        const string noEsExcel = "No se pudo leer el archivo. Verifique que sea un Excel .xlsx válido y que no tenga contraseña.";
        try
        {
            archivo.Position = 0;
            Span<byte> firma = stackalloc byte[4];
            if (archivo.ReadAtLeast(firma, 4, throwOnEndOfStream: false) < 4 || !firma.SequenceEqual("PK\u0003\u0004"u8)) return noEsExcel;

            archivo.Position = 0;
            using var zip = new ZipArchive(archivo, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > MaxPiezas) return "El archivo de Excel trae demasiadas partes.";

            long total = 0;
            foreach (var pieza in zip.Entries)
            {
                total += pieza.Length;
                if (total > MaxDescomprimido) return "El archivo de Excel es demasiado grande por dentro. Divídalo en varios archivos.";
                if (!PiezaPermitida(pieza.FullName))
                    return "El Excel trae macros, objetos incrustados o partes no permitidas. Guárdelo como \"Libro de Excel (.xlsx)\" y vuelva a subirlo.";
            }

            return zip.GetEntry("[Content_Types].xml") is { Length: <= MaxTipos } tipos && Texto(tipos).Contains(TipoLibro, StringComparison.OrdinalIgnoreCase)
                ? null
                : noEsExcel;
        }
        catch (InvalidDataException)
        {
            return noEsExcel;
        }
        finally
        {
            archivo.Position = 0;
        }
    }

    private static bool PiezaPermitida(string nombre)
    {
        if (nombre.StartsWith('/') || nombre.Contains('\\', StringComparison.Ordinal) || nombre.Split('/').Contains("..")) return false;
        if (CarpetasProhibidas.Any(c => nombre.StartsWith(c, StringComparison.OrdinalIgnoreCase))) return false;
        if (nombre.EndsWith('/')) return true;
        var extension = Path.GetExtension(nombre);
        // La configuración de la impresora es el único .bin de un Excel normal (las macros van en vbaProject.bin).
        return Permitidas.Contains(extension)
            || (extension.Equals(".bin", StringComparison.OrdinalIgnoreCase) && nombre.StartsWith("xl/printerSettings/", StringComparison.OrdinalIgnoreCase));
    }

    private static string Texto(ZipArchiveEntry pieza)
    {
        using var lector = new StreamReader(pieza.Open());
        return lector.ReadToEnd();
    }
}
