using System.Text.RegularExpressions;

namespace Inventario.SharedKernel.Domain;

/// <summary>Tipo de valor de un atributo extra del producto.</summary>
public enum TipoAtributo
{
    /// <summary>Texto libre (ej. referencia OEM).</summary>
    Texto,
    /// <summary>Número (ej. garantía en meses).</summary>
    Numero,
    /// <summary>Una de las <see cref="DefinicionAtributo.Opciones"/> (ej. lado: Izquierdo, Derecho...).</summary>
    Opcion,
    /// <summary>Varios textos (ej. referencias alternas).</summary>
    Lista,
    /// <summary>Sí o no.</summary>
    SiNo,
}

/// <summary>
/// RF-CAT-02: un atributo extra que la plantilla de industria agrega a los productos. Lo define
/// Plataforma (plantillas_industria.esquema_atributos) y lo usa Catálogo para validar valores.
/// </summary>
/// <param name="Clave">Nombre técnico en minúsculas y con guion bajo (ej. referencia_oem).</param>
/// <param name="Etiqueta">Texto que ve el usuario (ej. "Referencia OEM").</param>
public sealed partial record DefinicionAtributo(
    string Clave, string Etiqueta, TipoAtributo Tipo, IReadOnlyList<string>? Opciones = null)
{
    public const int MaxClave = 40;
    public const int MaxEtiqueta = 60;

    /// <summary>Revisa que el esquema de una plantilla sea coherente (claves únicas, opciones donde aplica).</summary>
    public static IReadOnlyList<DefinicionAtributo> ValidarEsquema(IReadOnlyList<DefinicionAtributo>? esquema)
    {
        if (esquema is null || esquema.Count == 0) return [];

        var claves = new HashSet<string>(StringComparer.Ordinal);
        foreach (var d in esquema)
        {
            ArgumentNullException.ThrowIfNull(d);
            if (string.IsNullOrWhiteSpace(d.Clave) || d.Clave.Length > MaxClave || !FormatoClave().IsMatch(d.Clave))
                throw new DomainException($"La clave de atributo '{d.Clave}' no es válida: use minúsculas, números y guion bajo.");
            if (!claves.Add(d.Clave))
                throw new DomainException($"La clave de atributo '{d.Clave}' está repetida.");
            if (string.IsNullOrWhiteSpace(d.Etiqueta) || d.Etiqueta.Length > MaxEtiqueta)
                throw new DomainException($"La etiqueta del atributo '{d.Clave}' es obligatoria (máximo {MaxEtiqueta} caracteres).");
            if (!Enum.IsDefined(d.Tipo))
                throw new DomainException($"El tipo del atributo '{d.Clave}' no es válido.");

            var tieneOpciones = d.Opciones is { Count: > 0 };
            if (d.Tipo == TipoAtributo.Opcion && !tieneOpciones)
                throw new DomainException($"El atributo '{d.Clave}' es de tipo opción y necesita opciones.");
            if (d.Tipo != TipoAtributo.Opcion && tieneOpciones)
                throw new DomainException($"Solo los atributos de tipo opción llevan opciones ('{d.Clave}').");
            if (tieneOpciones && d.Opciones!.Any(string.IsNullOrWhiteSpace))
                throw new DomainException($"El atributo '{d.Clave}' tiene una opción vacía.");
        }

        return esquema;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex FormatoClave();
}
