namespace Inventario.Cartera.Domain;

/// <summary>Un contacto directo ya hecho con el cliente, en el día de la empresa.</summary>
public sealed record ContactoPrevio(CanalGestion Canal, DateOnly Dia);

/// <summary>Por qué todavía no conviene volver a contactar al cliente.</summary>
public enum LimiteContacto
{
    Ninguno,
    /// <summary>Ley 2300, art. 3: máximo un contacto por día.</summary>
    YaHoy,
    /// <summary>Ley 2300, art. 3: en la misma semana no se usan varios canales.</summary>
    OtroCanalEstaSemana,
    /// <summary>Regla del sistema (RN-11), más estricta que la ley: uno por semana por el mismo canal.</summary>
    MismoCanalEstaSemana,
}

/// <summary>
/// RN-11 (Ley 2300 de 2023, art. 3). Se cuenta por persona: suman todos sus créditos en la empresa y
/// todos los canales. La semana son los últimos 7 días.
/// </summary>
public static class LimiteContactos
{
    public const int DiasSemana = 7;

    /// <summary>
    /// Lo que no llegó a la persona (no contesta, número errado) no es un contacto directo, y atenderla
    /// en la tienda tampoco cuenta: es ella quien viene.
    /// </summary>
    public static readonly IReadOnlyList<ResultadoGestion> SinContacto = [ResultadoGestion.NoContesta, ResultadoGestion.NumeroErrado];

    public static LimiteContacto Evaluar(IEnumerable<ContactoPrevio> previos, CanalGestion canal, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(previos);
        var semana = previos.Where(p => p.Canal != CanalGestion.PresencialTienda && p.Dia > hoy.AddDays(-DiasSemana) && p.Dia <= hoy).ToList();
        if (semana.Any(p => p.Dia == hoy)) return LimiteContacto.YaHoy;
        if (semana.Any(p => p.Canal != canal)) return LimiteContacto.OtroCanalEstaSemana;
        return semana.Count > 0 ? LimiteContacto.MismoCanalEstaSemana : LimiteContacto.Ninguno;
    }
}
