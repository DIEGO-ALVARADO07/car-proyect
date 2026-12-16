using System.Globalization;
using Inventario.SharedKernel.Application;

namespace Inventario.Finanzas.Application;

/// <summary>
/// RF-FIN-04: DIA_SIN_GANANCIA si el día anterior, con movimiento, cerró con utilidad ≤ 0 o con margen
/// bajo el umbral (umbral_margen_pct de la regla, 0 por defecto). RF-FIN-05: RESUMEN_PERIODICO el lunes
/// (semana anterior) y/o el día 1 (mes anterior), según la frecuencia de la regla (semanal por defecto).
/// Los números salen del mismo panel del Dueño (D-13).
/// </summary>
public sealed class AvisosFinancieros(PanelFinanzasHandler panel, INotificador notificador) : ITareaProgramada
{
    public string Nombre => "finanzas.avisos";

    public async Task EjecutarAsync(DateOnly hoy, CancellationToken ct)
    {
        await DiaSinGananciaAsync(hoy.AddDays(-1), ct);

        var regla = await notificador.ReglaAsync(EventosNotificacion.ResumenPeriodico, ct);
        if (!regla.Activa) return;
        var frecuencia = regla.Texto("frecuencia", "semanal");
        if (hoy.DayOfWeek == DayOfWeek.Monday && frecuencia is "semanal" or "ambas")
            await ResumenAsync(Periodo.Semana, hoy.AddDays(-7), "La semana", ct);
        if (hoy.Day == 1 && frecuencia is "mensual" or "ambas")
            await ResumenAsync(Periodo.Mes, hoy.AddDays(-1), "El mes", ct);
    }

    private async Task DiaSinGananciaAsync(DateOnly dia, CancellationToken ct)
    {
        var regla = await notificador.ReglaAsync(EventosNotificacion.DiaSinGanancia, ct);
        if (!regla.Activa) return;
        var resultado = await panel.HandleAsync(new PanelQuery(Periodo.Dia, dia, null, null, null), ct);
        if (!resultado.IsSuccess) return;

        var d = resultado.Value.Actual;
        var umbral = regla.Numero("umbral_margen_pct", 0);
        var huboMovimiento = d.NumeroVentas > 0 || d.Gastos > 0;
        if (!huboMovimiento || (d.Utilidad > 0 && (d.TotalVentas == 0 || d.MargenPct >= umbral))) return;

        await notificador.NotificarAsync(new Aviso(EventosNotificacion.DiaSinGanancia, "Día sin ganancia",
            $"El {Formato.Fecha(dia)}: ventas {Formato.Pesos(d.TotalVentas)}, margen {d.MargenPct.ToString("0.#", CultureInfo.InvariantCulture)} %, "
            + $"gastos {Formato.Pesos(d.Gastos)}, utilidad {Formato.Pesos(d.Utilidad)}.")
        {
            EntidadTipo = "finanzas", Clave = $"dia:{dia:yyyyMMdd}",
        }, ct);
    }

    private async Task ResumenAsync(Periodo periodo, DateOnly fecha, string nombre, CancellationToken ct)
    {
        var resultado = await panel.HandleAsync(new PanelQuery(periodo, fecha, null, null, null), ct);
        if (!resultado.IsSuccess) return;

        var p = resultado.Value;
        var variacion = p.Variacion.TotalVentas is { } v
            ? $" ({(v >= 0 ? "+" : "")}{v.ToString("0.#", CultureInfo.InvariantCulture)} % en ventas frente al periodo anterior)"
            : "";
        await notificador.NotificarAsync(new Aviso(EventosNotificacion.ResumenPeriodico, $"Resumen: {nombre.ToLowerInvariant()} anterior",
            $"{nombre} del {Formato.Fecha(p.Actual.Desde)} al {Formato.Fecha(p.Actual.Hasta)}: ventas {Formato.Pesos(p.Actual.TotalVentas)}, "
            + $"utilidad {Formato.Pesos(p.Actual.Utilidad)}, flujo de efectivo {Formato.Pesos(p.Actual.FlujoEfectivoNeto)}{variacion}.")
        {
            EntidadTipo = "finanzas", Clave = $"resumen:{periodo.ToString().ToLowerInvariant()}:{p.Actual.Desde:yyyyMMdd}",
        }, ct);
    }
}
