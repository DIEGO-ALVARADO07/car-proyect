using System.Globalization;
using System.Text.RegularExpressions;

namespace Inventario.SharedKernel.Application;

/// <summary>
/// RNF-SEG-09: revisa el nombre de un archivo que sube el usuario. El nombre no prueba nada sobre el
/// contenido (eso se revisa aparte), pero uno disfrazado ("archivo.php.xlsx") no tiene por qué entrar.
/// </summary>
public static partial class NombreArchivoSubido
{
    public const int MaxLargo = 200;

    /// <param name="extension">La única permitida, con punto: ".xlsx".</param>
    /// <returns>Mensaje para el usuario, o null si el nombre sirve.</returns>
    public static string? Problema(string? nombre, string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);
        var limpio = nombre?.Trim() ?? "";
        if (limpio.Length <= extension.Length || !limpio.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            return $"El nombre del archivo debe terminar en {extension}.";
        if (limpio.Length > MaxLargo) return $"El nombre del archivo es muy largo (máximo {MaxLargo} caracteres).";
        // Los de control cortan el nombre; los de formato (invisibles) pueden mostrar la extensión al revés.
        if (limpio.Any(c => c is '/' or '\\' || char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format))
            return "El nombre del archivo tiene caracteres no permitidos.";
        // "lista v1.2.xlsx" sirve; "archivo.php.xlsx" no.
        if (limpio[..^extension.Length].Split('.').Skip(1).Any(parte => ExtensionPeligrosa().IsMatch(parte.Trim())))
            return $"El nombre del archivo tiene otra extensión antes de {extension}. Cámbiele el nombre y vuelva a subirlo.";
        return null;
    }

    /// <summary>Programas, scripts, páginas, comprimidos y Office con macros.</summary>
    [GeneratedRegex(
        "^(php\\d*|phtml|phar|aspx?|ashx|asmx|cshtml|jspx?|cgi|p[ly]|rb|sh|bash|exe|dll|msi|scr|pif|bat|cmd|cpl|ps1|vb[se]?|jse?|mjs|ws[fh]|hta|jar|lnk|reg|iso|html?|[xs]html|svg|htaccess|config|zip|rar|7z|xls[mb]|xltm|xlam|docm|pptm)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionPeligrosa();
}
