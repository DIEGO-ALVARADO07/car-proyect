using Inventario.Notificaciones.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Notificaciones.Application;

/// <summary>
/// RF-CAR-27 a 29 y RN-22: WhatsApp al cliente final con la plantilla RECORDATORIO_PAGO_CLIENTE,
/// dentro del tope mensual del plan. Corre en la transacción de quien lo llama (el recordatorio y su
/// gestión de cobro quedan junto con el conteo del cupo).
/// </summary>
public sealed class WhatsAppClientes(
    INotificacionesDbContext db, ITenantContext tenant, IEnviadorWhatsApp whatsapp, CupoWhatsApp cupo, TimeProvider clock)
    : IWhatsAppClientes
{
    public async Task<RespuestaWhatsApp> EnviarAsync(MensajeWhatsAppCliente mensaje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        if (tenant.TenantId is not { } tenantId) throw new InvalidOperationException("El WhatsApp al cliente es de una empresa.");

        const string evento = EventosNotificacion.RecordatorioPagoCliente;
        if (!whatsapp.Configurado)
            return new RespuestaWhatsApp(EstadoRespuestaWhatsApp.SinConfigurar, null, null, "WhatsApp (Twilio) no está configurado en el servidor.");
        if (!whatsapp.TienePlantilla(evento))
            return new RespuestaWhatsApp(EstadoRespuestaWhatsApp.SinConfigurar, null, null, $"Falta la plantilla aprobada de WhatsApp para {evento} (RN-16).");

        var ahora = clock.GetUtcNow();
        // Los avisos de tope también van al Super Admin, que no es de la empresa.
        using var sistema = tenant.ElevarAccesoSistema();
        try
        {
            if (await cupo.SinCupoAsync(tenantId, ahora, ct) is { } motivo)
                return new RespuestaWhatsApp(EstadoRespuestaWhatsApp.SinCupo, null, null, motivo);

            ResultadoEnvio resultado;
            try
            {
                resultado = await whatsapp.EnviarAsync(mensaje.Numero, new MensajeSaliente(evento, mensaje.Titulo, mensaje.Mensaje,
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["evento"] = evento, ["referencia"] = mensaje.Referencia }), ct);
            }
#pragma warning disable CA1031 // Una falla inesperada del proveedor queda como temporal: se reintenta en la próxima corrida.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                resultado = ResultadoEnvio.Temporal(ex.Message);
            }

            if (!resultado.Exito)
            {
                return new RespuestaWhatsApp(
                    resultado.Reintentar ? EstadoRespuestaWhatsApp.FalloTemporal : EstadoRespuestaWhatsApp.FalloDefinitivo,
                    null, null, resultado.Error);
            }

            await cupo.SumarAsync(tenantId, resultado.CostoUsd, ahora, ct);
            await db.SaveChangesAsync(ct);
            return new RespuestaWhatsApp(EstadoRespuestaWhatsApp.Enviado, resultado.MensajeId, resultado.CostoUsd, null);
        }
        finally
        {
            cupo.Limpiar();
        }
    }
}

/// <summary>RF-NOT-07: estado de entrega de los avisos por WhatsApp a usuarios (webhook de Twilio).</summary>
public sealed class EstadoWhatsAppAvisos(INotificacionesDbContext db, ITenantContext tenant, TimeProvider clock) : IEstadoWhatsApp
{
    public async Task<bool> ActualizarAsync(string mensajeId, EntregaWhatsApp estado, string? detalleError, CancellationToken ct)
    {
        using var sistema = tenant.ElevarAccesoSistema();
        var envio = await db.Envios.FirstOrDefaultAsync(e => e.ProveedorMensajeId == mensajeId && e.Canal == CanalEnvio.Whatsapp, ct);
        if (envio is null) return false;

        var nuevo = estado switch
        {
            EntregaWhatsApp.Entregado => EstadoEnvio.Entregado,
            EntregaWhatsApp.Leido => EstadoEnvio.Leido,
            EntregaWhatsApp.Fallido => EstadoEnvio.Fallido,
            _ => EstadoEnvio.Enviado,
        };
        envio.ActualizarEntrega(nuevo, detalleError, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return true;
    }
}
