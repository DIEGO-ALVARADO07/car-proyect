using System.Globalization;
using System.Text;

namespace Inventario.SharedKernel.Domain;

/// <summary>Limpieza y validación de textos de entrada comunes a todos los módulos.</summary>
public static class Texto
{
    /// <summary>Quita espacios a los lados; vacío = null. Lanza si supera el máximo.</summary>
    public static string? Opcional(string? valor, int maximo, string campo)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpio = valor.Trim();
        if (limpio.Length > maximo) throw new DomainException($"{campo} admite máximo {maximo} caracteres.");
        return limpio;
    }

    /// <summary>Como <see cref="Opcional"/>, pero vacío no se acepta.</summary>
    public static string Obligatorio(string? valor, int maximo, string campo) =>
        Opcional(valor, maximo, campo) ?? throw new DomainException($"{campo} es obligatorio.");

    /// <summary>Código o alias: sin espacios a los lados y en mayúsculas, para comparar sin importar cómo se escribió.</summary>
    public static string? Codigo(string? valor, int maximo, string campo) =>
        Opcional(valor, maximo, campo)?.ToUpperInvariant();

    /// <summary>
    /// Clave para comparar nombres escritos por personas: sin tildes, en mayúsculas y con un solo
    /// espacio entre palabras ("Bujías  ngk" = "BUJIAS NGK").
    /// </summary>
    public static string Clave(string valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        var sb = new StringBuilder(valor.Length);
        var espacio = false;
        foreach (var c in valor.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c))
            {
                espacio = true;
                continue;
            }
            if (espacio && sb.Length > 0) sb.Append(' ');
            espacio = false;
            sb.Append(char.ToUpperInvariant(c));
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
