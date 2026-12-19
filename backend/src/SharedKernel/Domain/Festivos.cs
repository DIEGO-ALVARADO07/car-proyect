namespace Inventario.SharedKernel.Domain;

/// <summary>
/// Festivos de Colombia calculados (Ley 51 de 1983, "Ley Emiliani"): los fijos, los que se corren al
/// lunes siguiente y los que dependen de la Pascua. Se usan cuando el Super Admin no ha cargado los
/// del año (RF-PLT-16): así los recordatorios de cobro nunca salen en festivo por olvido.
/// </summary>
public static class FestivosColombia
{
    public const string Pais = "CO";

    public static IReadOnlyList<(DateOnly Fecha, string Nombre)> Del(int anio)
    {
        if (anio is < 1984 or > 2200) throw new DomainException("El año de los festivos no es válido.");
        var pascua = DomingoDePascua(anio);
        var festivos = new List<(DateOnly Fecha, string Nombre)>
        {
            (new DateOnly(anio, 1, 1), "Año Nuevo"),
            (AlLunes(new DateOnly(anio, 1, 6)), "Día de los Reyes Magos"),
            (AlLunes(new DateOnly(anio, 3, 19)), "Día de San José"),
            (pascua.AddDays(-3), "Jueves Santo"),
            (pascua.AddDays(-2), "Viernes Santo"),
            (new DateOnly(anio, 5, 1), "Día del Trabajo"),
            (AlLunes(pascua.AddDays(39)), "Ascensión del Señor"),
            (AlLunes(pascua.AddDays(60)), "Corpus Christi"),
            (AlLunes(pascua.AddDays(68)), "Sagrado Corazón de Jesús"),
            (AlLunes(new DateOnly(anio, 6, 29)), "San Pedro y San Pablo"),
            (new DateOnly(anio, 7, 20), "Día de la Independencia"),
            (new DateOnly(anio, 8, 7), "Batalla de Boyacá"),
            (AlLunes(new DateOnly(anio, 8, 15)), "La Asunción de la Virgen"),
            (AlLunes(new DateOnly(anio, 10, 12)), "Día de la Raza"),
            (AlLunes(new DateOnly(anio, 11, 1)), "Todos los Santos"),
            (AlLunes(new DateOnly(anio, 11, 11)), "Independencia de Cartagena"),
            (new DateOnly(anio, 12, 8), "Día de la Inmaculada Concepción"),
            (new DateOnly(anio, 12, 25), "Navidad"),
        };
        return [.. festivos.OrderBy(f => f.Fecha)];
    }

    /// <summary>Algoritmo de Meeus/Jones/Butcher (calendario gregoriano).</summary>
    public static DateOnly DomingoDePascua(int anio)
    {
        var a = anio % 19;
        var b = anio / 100;
        var c = anio % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = ((19 * a) + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        var m = (a + (11 * h) + (22 * l)) / 451;
        var mes = (h + l - (7 * m) + 114) / 31;
        var dia = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateOnly(anio, mes, dia);
    }

    /// <summary>El mismo día si es lunes; si no, el lunes siguiente.</summary>
    private static DateOnly AlLunes(DateOnly fecha) =>
        fecha.AddDays(((int)DayOfWeek.Monday - (int)fecha.DayOfWeek + 7) % 7);
}

/// <summary>
/// RN-11 (Ley 2300 de 2023): gestiones de cobro de lunes a viernes de 7:00 a. m. a 7:00 p. m. y
/// sábados de 8:00 a. m. a 3:00 p. m., en la hora local; nunca domingos ni festivos.
/// </summary>
public static class HorarioCobro
{
    public static bool DiaPermitido(DateOnly dia, bool esFestivo) => !esFestivo && dia.DayOfWeek != DayOfWeek.Sunday;

    /// <param name="local">Fecha y hora en la zona horaria de la empresa.</param>
    public static bool Permitido(DateTime local, bool esFestivo)
    {
        if (!DiaPermitido(DateOnly.FromDateTime(local), esFestivo)) return false;
        var hora = TimeOnly.FromDateTime(local);
        return local.DayOfWeek == DayOfWeek.Saturday
            ? hora >= new TimeOnly(8, 0) && hora < new TimeOnly(15, 0)
            : hora >= new TimeOnly(7, 0) && hora < new TimeOnly(19, 0);
    }
}

/// <summary>Números de celular en formato internacional E.164, como los usa WhatsApp.</summary>
public static class Telefonos
{
    /// <summary>
    /// Un celular colombiano de 10 dígitos (3xx…) recibe el +57; un número que ya trae el indicativo
    /// se deja. null si no parece un celular.
    /// </summary>
    public static string? E164(string? numero)
    {
        if (string.IsNullOrWhiteSpace(numero)) return null;
        var limpio = numero.Trim();
        if (limpio.StartsWith("whatsapp:", StringComparison.OrdinalIgnoreCase)) limpio = limpio["whatsapp:".Length..];
        var digitos = new string([.. limpio.Where(char.IsAsciiDigit)]);
        if (limpio.TrimStart().StartsWith('+')) return digitos.Length is >= 8 and <= 15 ? "+" + digitos : null;
        if (digitos.Length == 10 && digitos[0] == '3') return "+57" + digitos;
        if (digitos.Length == 12 && digitos.StartsWith("57", StringComparison.Ordinal)) return "+" + digitos;
        return null;
    }
}
