using Inventario.Calendario.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Calendario.Application;

/// <summary>
/// RF-CAL-05: PAGO_PROXIMO desde N días antes del vencimiento (días de aviso de la obligación) y
/// PAGO_VENCIDO cuando pasa la fecha sin pagarse. Cada ocurrencia avisa una sola vez de cada tipo; el
/// WhatsApp sale solo si la obligación lo tiene activo. Mira los vencidos de los últimos 30 días.
/// </summary>
public sealed class AvisosDePagos(ICalendarioDbContext db, INotificador notificador) : ITareaProgramada
{
    public string Nombre => "calendario.avisos_de_pagos";

    public async Task EjecutarAsync(DateOnly hoy, CancellationToken ct)
    {
        var obligaciones = await db.Obligaciones.AsNoTracking().Where(o => o.Activa)
            .Select(o => new { o.Id, o.DiasAviso, o.NotificarWhatsapp }).ToDictionaryAsync(o => o.Id, ct);
        if (obligaciones.Count == 0) return;

        var ocurrencias = await LecturaCalendario.OcurrenciasAsync(db, hoy.AddDays(-30), hoy.AddDays(60), hoy, ct);
        foreach (var o in ocurrencias)
        {
            if (!obligaciones.TryGetValue(o.ObligacionId, out var obligacion)) continue;
            var clave = $"pago:{o.ObligacionId:N}:{o.FechaOriginal:yyyyMMdd}";

            Aviso? aviso = o.Estado switch
            {
                EstadoOcurrencia.Vencido => new Aviso(EventosNotificacion.PagoVencido, "Pago vencido",
                    $"{o.Nombre}: {Formato.Pesos(o.Monto)} venció el {Formato.Fecha(o.FechaVencimiento)} y no se ha registrado el pago.")
                    { Clave = clave + ":vencido" },
                EstadoOcurrencia.Pendiente when o.DiasParaVencer <= obligacion.DiasAviso => new Aviso(EventosNotificacion.PagoProximo,
                    "Pago próximo",
                    $"{o.Nombre}: {Formato.Pesos(o.Monto)} vence {(o.DiasParaVencer == 0 ? "hoy" : $"el {Formato.Fecha(o.FechaVencimiento)} (en {o.DiasParaVencer} días)")}.")
                    { Clave = clave + ":proximo" },
                _ => null,
            };
            if (aviso is null) continue;
            await notificador.NotificarAsync(aviso with
            {
                EntidadTipo = "obligacion", EntidadId = o.ObligacionId, PermitirWhatsApp = obligacion.NotificarWhatsapp,
            }, ct);
        }
    }
}
