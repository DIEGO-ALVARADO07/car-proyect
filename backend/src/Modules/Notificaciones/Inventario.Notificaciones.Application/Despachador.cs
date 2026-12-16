using Inventario.Notificaciones.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Notificaciones.Application;

/// <summary>
/// RF-NOT-06 y 07: entrega los envíos pendientes de todas las empresas (push y WhatsApp), con
/// reintentos. El WhatsApp respeta el tope mensual del plan: al 80 % y al 100 % avisa al Dueño y al
/// Super Admin; al llegar al tope deja de enviar por WhatsApp (la campanita y el push siguen).
/// </summary>
public sealed class DespachadorEnvios(
    INotificacionesDbContext db,
    ITenantContext tenant,
    IUnidadDeTrabajo unidad,
    IEnviadorPush push,
    IEnviadorWhatsApp whatsapp,
    TimeProvider clock)
{
    public const int LotePorDefecto = 50;

    private readonly Dictionary<Guid, (UsoWhatsappMensual Uso, int? Tope)> _usos = [];

    /// <returns>Cuántos envíos se procesaron.</returns>
    public async Task<int> DespacharAsync(int maximo, CancellationToken ct)
    {
        // Proceso del servidor: atiende los envíos de todas las empresas.
        using var sistema = tenant.ElevarAccesoSistema();
        var resultado = await unidad.EjecutarAsync(async ct2 =>
        {
            var ahora = clock.GetUtcNow();
            var ids = await db.TomarEnviosAsync(maximo, ahora, ct2);
            if (ids.Count == 0) return Result.Success(0);

            var envios = await db.Envios.Where(e => ids.Contains(e.Id)).OrderBy(e => e.CreadoEn).ToListAsync(ct2);
            var notificacionIds = envios.Select(e => e.NotificacionId).Distinct().ToList();
            var notificaciones = await db.Notificaciones.AsNoTracking().Where(n => notificacionIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, ct2);

            foreach (var envio in envios)
            {
                var notificacion = notificaciones[envio.NotificacionId];
                var mensaje = new MensajeSaliente(notificacion.EventoCodigo, notificacion.Titulo, notificacion.Mensaje, Datos(notificacion));
                if (envio.Canal == CanalEnvio.Push) await PushAsync(envio, mensaje, ct2);
                else await WhatsappAsync(envio, mensaje, ct2);
            }
            await db.SaveChangesAsync(ct2);
            return Result.Success(envios.Count);
        }, ct);
        _usos.Clear();
        return resultado.Value;
    }

    private async Task PushAsync(EnvioNotificacion envio, MensajeSaliente mensaje, CancellationToken ct)
    {
        if (!push.Configurado)
        {
            envio.Omitir("Push (Firebase) no está configurado en el servidor.", clock.GetUtcNow());
            return;
        }

        var resultado = await IntentarAsync(() => push.EnviarAsync(envio.Destino, mensaje, ct));
        Registrar(envio, resultado);
        if (resultado.DestinoInvalido && envio.DispositivoId is { } dispositivoId)
        {
            var dispositivo = await db.Dispositivos.FirstOrDefaultAsync(d => d.Id == dispositivoId, ct);
            dispositivo?.Desactivar();
        }
    }

    private async Task WhatsappAsync(EnvioNotificacion envio, MensajeSaliente mensaje, CancellationToken ct)
    {
        var ahora = clock.GetUtcNow();
        if (!whatsapp.Configurado)
        {
            envio.Omitir("WhatsApp (Twilio) no está configurado en el servidor.", ahora);
            return;
        }
        if (!whatsapp.TienePlantilla(mensaje.Evento))
        {
            envio.Omitir($"Falta la plantilla aprobada de WhatsApp para {mensaje.Evento} (RN-16).", ahora);
            return;
        }
        if (envio.TenantId is not { } tenantId)
        {
            envio.Omitir("El WhatsApp es solo para avisos de una empresa.", ahora);
            return;
        }

        var (uso, tope) = await UsoAsync(tenantId, ahora, ct);
        if (tope is { } maximo && uso.MensajesEnviados >= maximo)
        {
            envio.Omitir($"Se alcanzó el tope mensual de WhatsApp del plan ({maximo} mensajes).", ahora);
            return;
        }

        var resultado = await IntentarAsync(() => whatsapp.EnviarAsync(envio.Destino, mensaje, ct));
        Registrar(envio, resultado);
        if (!resultado.Exito) return;

        var antes = uso.MensajesEnviados;
        uso.Sumar(resultado.CostoUsd);
        if (tope is { } t && t > 0)
        {
            if (antes * 100 < t * 80 && uso.MensajesEnviados * 100 >= t * 80) await AvisarTopeAsync(tenantId, uso, t, 80, ct);
            if (uso.MensajesEnviados == t) await AvisarTopeAsync(tenantId, uso, t, 100, ct);
        }
    }

    private void Registrar(EnvioNotificacion envio, ResultadoEnvio resultado)
    {
        var ahora = clock.GetUtcNow();
        if (resultado.Exito) envio.Enviado(resultado.MensajeId, resultado.CostoUsd, ahora);
        else envio.Fallo(resultado.Error ?? "Error desconocido.", resultado.Reintentar, ahora);
    }

    /// <summary>Un error inesperado del proveedor no detiene el lote: ese envío se reintenta.</summary>
    private static async Task<ResultadoEnvio> IntentarAsync(Func<Task<ResultadoEnvio>> enviar)
    {
        try
        {
            return await enviar();
        }
#pragma warning disable CA1031 // Cualquier falla de un envío se registra en él y se reintenta; no debe tumbar el lote.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return ResultadoEnvio.Temporal(ex.Message);
        }
    }

    private async Task<(UsoWhatsappMensual Uso, int? Tope)> UsoAsync(Guid tenantId, DateTimeOffset ahora, CancellationToken ct)
    {
        if (_usos.TryGetValue(tenantId, out var cache)) return cache;

        var empresa = await db.Empresas.Where(e => e.Id == tenantId)
            .Select(e => new { e.ZonaHoraria, Tope = db.Planes.Where(p => p.Id == e.PlanId).Select(p => p.MaxWhatsappMes).FirstOrDefault() })
            .FirstAsync(ct);
        var hoy = FechaEmpresa.Hoy(ahora, empresa.ZonaHoraria);
        var periodo = new DateOnly(hoy.Year, hoy.Month, 1);
        var uso = await db.UsoWhatsapp.FirstOrDefaultAsync(u => u.TenantId == tenantId && u.Periodo == periodo, ct);
        if (uso is null)
        {
            uso = UsoWhatsappMensual.Crear(tenantId, periodo);
            db.UsoWhatsapp.Add(uso);
        }
        return _usos[tenantId] = (uso, empresa.Tope);
    }

    /// <summary>RF-NOT-06: aviso en la campanita del Dueño de la empresa y del Super Admin (una vez por mes y umbral).</summary>
    private async Task AvisarTopeAsync(Guid tenantId, UsoWhatsappMensual uso, int tope, int porcentaje, CancellationToken ct)
    {
        var empresa = await db.Empresas.Where(e => e.Id == tenantId).Select(e => e.NombreComercial).FirstAsync(ct);
        var clave = $"tope:{uso.Periodo:yyyy-MM}:{porcentaje}";
        var titulo = porcentaje >= 100 ? "Se alcanzó el tope de WhatsApp" : "WhatsApp al 80 % del tope";
        var mensaje = porcentaje >= 100
            ? $"{empresa} usó los {tope} mensajes de WhatsApp del mes: los avisos siguen en la app y por push."
            : $"{empresa} lleva {uso.MensajesEnviados} de {tope} mensajes de WhatsApp este mes.";

        var duenos = await db.Usuarios
            .Where(u => u.TenantId == tenantId && u.Estado == "activo"
                && db.UsuarioRoles.Any(ur => ur.UsuarioId == u.Id && db.Roles.Any(r => r.Id == ur.RolId && r.Codigo == RolRef.Dueno)))
            .Select(u => new { u.Id, TenantId = (Guid?)tenantId }).ToListAsync(ct);
        var superAdmins = await db.Usuarios.Where(u => u.EsSuperAdmin && u.Estado == "activo")
            .Select(u => new { u.Id, TenantId = (Guid?)null }).ToListAsync(ct);

        var ahora = clock.GetUtcNow();
        foreach (var destinatario in duenos.Concat(superAdmins))
        {
            var claveUsuario = destinatario.TenantId is null ? $"{clave}:{tenantId:N}" : clave;
            if (await db.Notificaciones.AnyAsync(n => n.UsuarioId == destinatario.Id && n.EventoCodigo == EventosNotificacion.TopeWhatsapp
                    && n.Clave == claveUsuario, ct)) continue;
            db.Notificaciones.Add(Notificacion.Crear(destinatario.TenantId, destinatario.Id, EventosNotificacion.TopeWhatsapp, titulo, mensaje,
                "empresa", tenantId, claveUsuario, visible: true, ahora));
        }
    }

    private static Dictionary<string, string> Datos(Notificacion n)
    {
        var datos = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["evento"] = n.EventoCodigo,
            ["notificacionId"] = n.Id.ToString(),
        };
        if (n.EntidadTipo is not null) datos["entidadTipo"] = n.EntidadTipo;
        if (n.EntidadId is { } id) datos["entidadId"] = id.ToString();
        return datos;
    }
}
