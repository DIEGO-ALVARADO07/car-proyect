namespace Inventario.SharedKernel.Domain;

/// <summary>
/// RF-CAR-01: cada cuánto vence una cuota del crédito. La usan Ventas (solicitud de crédito) y
/// Cartera (plan de cuotas).
/// </summary>
public enum FrecuenciaCuotas
{
    /// <summary>Un solo pago en la fecha del primer vencimiento.</summary>
    Unica,
    Semanal,
    Quincenal,
    Mensual,
}

/// <summary>Fecha "de hoy" de la empresa: los vencimientos y la mora se cuentan en su zona horaria.</summary>
public static class FechaEmpresa
{
    /// <summary>Convierte el instante a la hora local de la empresa (si la zona no existe, se deja en UTC).</summary>
    public static DateTimeOffset Local(DateTimeOffset ahora, string? zonaHoraria)
    {
        if (string.IsNullOrWhiteSpace(zonaHoraria)) return ahora;
        try { return TimeZoneInfo.ConvertTime(ahora, TimeZoneInfo.FindSystemTimeZoneById(zonaHoraria)); }
        catch (TimeZoneNotFoundException) { return ahora; }
        catch (InvalidTimeZoneException) { return ahora; }
    }

    public static DateOnly Hoy(DateTimeOffset ahora, string? zonaHoraria) => DateOnly.FromDateTime(Local(ahora, zonaHoraria).DateTime);

    /// <summary>El instante en que empieza ese día en la zona horaria de la empresa.</summary>
    public static DateTimeOffset InicioDelDia(DateOnly dia, string? zonaHoraria)
    {
        var local = dia.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        if (string.IsNullOrWhiteSpace(zonaHoraria)) return new DateTimeOffset(local, TimeSpan.Zero);
        try
        {
            var zona = TimeZoneInfo.FindSystemTimeZoneById(zonaHoraria);
            return new DateTimeOffset(local, zona.GetUtcOffset(local));
        }
        catch (TimeZoneNotFoundException) { return new DateTimeOffset(local, TimeSpan.Zero); }
        catch (InvalidTimeZoneException) { return new DateTimeOffset(local, TimeSpan.Zero); }
    }

    /// <summary>El día (en la zona de la empresa) en que ocurrió un instante.</summary>
    public static DateOnly DiaDe(DateTimeOffset instante, string? zonaHoraria) => Hoy(instante, zonaHoraria);
}
