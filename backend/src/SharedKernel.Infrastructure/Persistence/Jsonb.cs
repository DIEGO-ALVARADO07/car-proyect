using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>
/// Guarda un valor .NET (lista, diccionario, record) como jsonb. Usa las mismas convenciones que
/// la API: propiedades en camelCase y enums en snake_case minúscula.
/// </summary>
public static class Jsonb
{
    public static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // PostgreSQL guarda jsonb en UTF-8: no hace falta escapar tildes ni eñes.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static PropertyBuilder<T> ComoJsonb<T>(this PropertyBuilder<T> builder) where T : class
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Dos valores son iguales si su JSON es igual: así EF Core detecta cambios dentro de la colección.
        var comparador = new ValueComparer<T>(
            (a, b) => Serializar(a) == Serializar(b),
            v => StringComparer.Ordinal.GetHashCode(Serializar(v)),
            v => Deserializar<T>(Serializar(v)));

        builder.HasConversion(v => Serializar(v), s => Deserializar<T>(s), comparador).HasColumnType("jsonb");
        return builder;
    }

    private static string Serializar<T>(T? valor) => JsonSerializer.Serialize(valor, Opciones);

    private static T Deserializar<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Opciones) ?? throw new JsonException("Valor jsonb nulo.");
}
