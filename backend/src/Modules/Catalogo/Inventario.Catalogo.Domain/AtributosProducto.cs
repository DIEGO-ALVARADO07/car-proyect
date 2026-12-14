using System.Globalization;
using System.Text.Json;
using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Domain;

/// <summary>
/// RF-CAT-02: valida los atributos extra de un producto contra el esquema de la plantilla de
/// industria de la empresa y los deja en forma normal (textos sin espacios sobrantes, opciones
/// escritas como en la plantilla, listas sin repetidos). Un valor vacío quita el atributo.
/// </summary>
public static class AtributosProducto
{
    public const int MaxTexto = 200;
    public const int MaxElementosLista = 30;
    public const int MaxTextoLista = 80;

    public static Dictionary<string, JsonElement> Normalizar(
        IReadOnlyList<DefinicionAtributo> esquema, IReadOnlyDictionary<string, JsonElement>? valores)
    {
        ArgumentNullException.ThrowIfNull(esquema);
        var resultado = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (valores is null) return resultado;

        foreach (var (clave, valor) in valores)
        {
            var definicion = esquema.FirstOrDefault(d => string.Equals(d.Clave, clave, StringComparison.OrdinalIgnoreCase))
                ?? throw new DomainException($"El atributo '{clave}' no existe en la plantilla de la empresa.");

            if (EsVacio(valor)) continue;

            resultado[definicion.Clave] = definicion.Tipo switch
            {
                TipoAtributo.Texto => Elemento(Texto.Obligatorio(ComoTexto(valor, definicion), MaxTexto, definicion.Etiqueta)),
                TipoAtributo.Numero => Elemento(ComoNumero(valor, definicion)),
                TipoAtributo.Opcion => Elemento(ComoOpcion(valor, definicion)),
                TipoAtributo.Lista => Elemento(ComoLista(valor, definicion)),
                TipoAtributo.SiNo => Elemento(ComoSiNo(valor, definicion)),
                _ => throw new DomainException($"El tipo del atributo '{definicion.Clave}' no es válido."),
            };
        }

        return resultado;
    }

    private static bool EsVacio(JsonElement valor) => valor.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => true,
        JsonValueKind.String => string.IsNullOrWhiteSpace(valor.GetString()),
        JsonValueKind.Array => valor.GetArrayLength() == 0,
        _ => false,
    };

    private static string ComoTexto(JsonElement valor, DefinicionAtributo d) => valor.ValueKind switch
    {
        JsonValueKind.String => valor.GetString()!,
        JsonValueKind.Number => valor.GetRawText(),
        _ => throw Invalido(d, "un texto"),
    };

    /// <summary>Acepta número o texto numérico (así llega a veces desde Excel), con punto o coma decimal.</summary>
    private static decimal ComoNumero(JsonElement valor, DefinicionAtributo d)
    {
        if (valor.ValueKind == JsonValueKind.Number && valor.TryGetDecimal(out var numero)) return numero;
        if (valor.ValueKind == JsonValueKind.String &&
            decimal.TryParse(valor.GetString()!.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out numero))
            return numero;
        throw Invalido(d, "un número");
    }

    private static string ComoOpcion(JsonElement valor, DefinicionAtributo d)
    {
        var texto = ComoTexto(valor, d).Trim();
        return d.Opciones?.FirstOrDefault(o => string.Equals(o, texto, StringComparison.OrdinalIgnoreCase))
            ?? throw new DomainException(
                $"'{texto}' no es una opción de {d.Etiqueta}. Opciones: {string.Join(", ", d.Opciones ?? [])}.");
    }

    /// <summary>Acepta una lista JSON o un texto separado por comas (como se escribe en una celda de Excel).</summary>
    private static string[] ComoLista(JsonElement valor, DefinicionAtributo d)
    {
        IEnumerable<string> elementos = valor.ValueKind switch
        {
            JsonValueKind.Array => valor.EnumerateArray().Select(e => ComoTexto(e, d)),
            JsonValueKind.String => valor.GetString()!.Split(',', ';'),
            _ => throw Invalido(d, "una lista de textos"),
        };

        var lista = elementos
            .Select(e => Texto.Opcional(e, MaxTextoLista, d.Etiqueta))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (lista.Length > MaxElementosLista)
            throw new DomainException($"{d.Etiqueta} admite máximo {MaxElementosLista} elementos.");
        return lista;
    }

    private static bool ComoSiNo(JsonElement valor, DefinicionAtributo d)
    {
        if (valor.ValueKind is JsonValueKind.True or JsonValueKind.False) return valor.GetBoolean();
        if (valor.ValueKind == JsonValueKind.String)
        {
            switch (valor.GetString()!.Trim().ToUpperInvariant())
            {
                case "SI" or "SÍ" or "S" or "TRUE": return true;
                case "NO" or "N" or "FALSE": return false;
            }
        }
        throw Invalido(d, "sí o no");
    }

    private static JsonElement Elemento<T>(T valor) => JsonSerializer.SerializeToElement(valor);

    private static DomainException Invalido(DefinicionAtributo d, string esperado) =>
        new($"{d.Etiqueta} debe ser {esperado}.");
}
