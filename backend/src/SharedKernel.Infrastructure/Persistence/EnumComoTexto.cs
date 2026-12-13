using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

public static class EnumComoTexto
{
    /// <summary>
    /// Guarda un enum como texto en minúsculas (Activo → 'activo'), legible en SQL y compatible
    /// con los CHECK del modelo de datos. Los valores del enum deben ser una sola palabra.
    /// </summary>
    public static PropertyBuilder<TEnum> ComoTexto<TEnum>(this PropertyBuilder<TEnum> builder, int maxLength = 20)
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .HasMaxLength(maxLength)
            .HasConversion(e => e.ToString().ToLowerInvariant(), s => Enum.Parse<TEnum>(s, true));
    }
}
