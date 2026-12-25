using System.Text.Json;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Endpoints;

/// <summary>Lectura de filtros de la URL que son enums ("por_facturar", "ingreso_otro"...).</summary>
internal static class Filtros
{
    /// <summary>
    /// Vacío = sin filtro (null). Acepta el mismo texto del JSON, sin distinguir mayúsculas. Si el
    /// texto no es válido devuelve un 400 en <paramref name="error"/>.
    /// </summary>
    public static TEnum? Enum<TEnum>(string? texto, string codigo, out IResult? error) where TEnum : struct, System.Enum
    {
        error = null;
        if (string.IsNullOrWhiteSpace(texto)) return null;
        if (System.Enum.TryParse<TEnum>(texto.Replace("_", "", StringComparison.Ordinal), ignoreCase: true, out var valor)
            && System.Enum.IsDefined(valor))
            return valor;

        var validos = System.Enum.GetNames<TEnum>().Select(JsonNamingPolicy.SnakeCaseLower.ConvertName);
        error = AppError.Validation(codigo, $"El valor '{texto}' no es válido. Use: {string.Join(", ", validos)}.").ToProblem();
        return null;
    }
}
