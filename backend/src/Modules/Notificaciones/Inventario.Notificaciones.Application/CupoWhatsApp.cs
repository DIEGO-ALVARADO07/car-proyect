using Inventario.Notificaciones.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Notificaciones.Application;

/// <summary>
/// RF-NOT-06 y RN-22: tope mensual de WhatsApp del plan, compartido por los avisos al empresario y
/// los recordatorios a clientes. La fila del mes se bloquea hasta el final de la transacción para que
/// dos procesos no cuenten el mismo cupo. Al 80 % y al 100 % avisa al Dueño y al Super Admin.
/// Debe usarse con acceso de sistema (los avisos al Super Admin no son de una empresa).
/// </summary>
public sealed class CupoWhatsApp(INotificacionesDbContext db, TimeProvider clock)
{
    private readonly Dictionary<Guid, (UsoWhatsappMensual Uso, int? Tope)> _usos = [];

    /// <returns>null si hay cupo; si no, el motivo para dejar el mensaje omitido.</returns>
    public async Task<string?> SinCupoAsync(Guid tenantId, DateTimeOffset ahora, CancellationToken ct)
    {
        var (uso, tope) = await UsoAsync(tenantId, ahora, ct);
        return tope is { } maximo && uso.MensajesEnviados >= maximo
            ? $"Se alcanzó el tope mensual de WhatsApp del plan ({maximo} mensajes)."
            : null;
    }

    /// <summary>Cuenta un mensaje enviado (y su costo); avisa si cruza el 80 % o llega al 100 %.</summary>
    public async Task SumarAsync(Guid tenantId, decimal? costoUsd, DateTimeOffset ahora, CancellationToken ct)
    {
        var (uso, tope) = await UsoAsync(tenantId, ahora, ct);
        var antes = uso.MensajesEnviados;
        uso.Sumar(costoUsd);
        if (tope is { } t && t > 0)
        {
            if (antes * 100 < t * 80 && uso.MensajesEnviados * 100 >= t * 80) await AvisarTopeAsync(tenantId, uso, t, 80, ct);
            if (uso.MensajesEnviados == t) await AvisarTopeAsync(tenantId, uso, t, 100, ct);
        }
    }

    /// <summary>Olvida lo cargado (al terminar cada transacción).</summary>
    public void Limpiar() => _usos.Clear();

    private async Task<(UsoWhatsappMensual Uso, int? Tope)> UsoAsync(Guid tenantId, DateTimeOffset ahora, CancellationToken ct)
    {
        if (_usos.TryGetValue(tenantId, out var cache)) return cache;

        var empresa = await db.Empresas.Where(e => e.Id == tenantId)
            .Select(e => new { e.ZonaHoraria, Tope = db.Planes.Where(p => p.Id == e.PlanId).Select(p => p.MaxWhatsappMes).FirstOrDefault() })
            .FirstAsync(ct);
        var hoy = FechaEmpresa.Hoy(ahora, empresa.ZonaHoraria);
        var periodo = new DateOnly(hoy.Year, hoy.Month, 1);
        await db.BloquearUsoWhatsappAsync(tenantId, periodo, ct);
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
}
