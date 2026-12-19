using System.Text.Json;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

public static class EnumComoTexto
{
    /// <summary>
    /// Guarda un enum como texto en minúsculas con guion bajo (Activo → 'activo',
    /// CargaInicial → 'carga_inicial'), legible en SQL y compatible con los CHECK del modelo de
    /// datos. Es la misma forma en que la API los escribe en JSON.
    /// </summary>
    public static PropertyBuilder<TEnum> ComoTexto<TEnum>(this PropertyBuilder<TEnum> builder, int maxLength = 20)
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .HasMaxLength(maxLength)
            .HasConversion(
                e => JsonNamingPolicy.SnakeCaseLower.ConvertName(e.ToString()),
                s => Enum.Parse<TEnum>(s.Replace("_", "", StringComparison.Ordinal), true));
    }

    /// <summary>Igual que <see cref="ComoTexto{TEnum}(PropertyBuilder{TEnum}, int)"/> para un enum opcional (null queda NULL).</summary>
    public static PropertyBuilder<TEnum?> ComoTexto<TEnum>(this PropertyBuilder<TEnum?> builder, int maxLength = 20)
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .HasMaxLength(maxLength)
            .HasConversion(new ValueConverter<TEnum, string>(
                e => JsonNamingPolicy.SnakeCaseLower.ConvertName(e.ToString()),
                s => Enum.Parse<TEnum>(s.Replace("_", "", StringComparison.Ordinal), true)));
    }
}
