using Inventario.Notificaciones.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Notificaciones.Application;

/// <summary>
/// RF-NOT-01 a 05: publica un aviso. Por cada destinatario guarda la notificación de la campanita y
/// deja en cola un envío push por cada dispositivo activo y uno por WhatsApp si el evento lo admite,
/// según la regla de la empresa y las preferencias del usuario. Si el usuario está en su horario de
/// silencio, el push y el WhatsApp salen al terminar el silencio.
/// </summary>
public sealed class Notificador(INotificacionesDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock) : INotificador
{
    public async Task NotificarAsync(Aviso aviso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        if (tenant.TenantId is not { } tenantId) return;

        var evento = await db.Eventos.AsNoTracking().FirstOrDefaultAsync(e => e.Codigo == aviso.Evento, ct)
            ?? throw new InvalidOperationException($"El evento de notificación '{aviso.Evento}' no está en el catálogo.");
        var regla = await ReglaDeAsync(tenantId, evento, ct);
        if (!regla.Activa) return;

        // Quien hizo el cambio no se avisa a sí mismo (el Dueño que vende no recibe "venta realizada").
        var destinatarios = (await DestinatariosAsync(evento, aviso, ct)).Where(u => u.Id != usuario.UsuarioId).ToList();
        if (aviso.Clave is { } clave && destinatarios.Count > 0)
        {
            var ids = destinatarios.Select(u => u.Id).ToList();
            var yaAvisados = await db.Notificaciones
                .Where(n => n.EventoCodigo == evento.Codigo && n.Clave == clave && ids.Contains(n.UsuarioId))
                .Select(n => n.UsuarioId).ToListAsync(ct);
            destinatarios.RemoveAll(u => yaAvisados.Contains(u.Id));
        }
        if (destinatarios.Count == 0) return;

        var usuarios = destinatarios.Select(u => u.Id).ToList();
        var preferencias = await db.Preferencias.AsNoTracking()
            .Where(p => p.EventoCodigo == evento.Codigo && usuarios.Contains(p.UsuarioId)).ToDictionaryAsync(p => p.UsuarioId, ct);
        var silencios = await db.Silencios.AsNoTracking().Where(s => usuarios.Contains(s.UsuarioId)).ToDictionaryAsync(s => s.UsuarioId, ct);
        var dispositivos = regla.CanalPush
            ? await db.Dispositivos.AsNoTracking().Where(d => d.Activo && usuarios.Contains(d.UsuarioId)).ToListAsync(ct)
            : [];
        var zona = await db.Empresas.Where(e => e.Id == tenantId).Select(e => e.ZonaHoraria).FirstOrDefaultAsync(ct);
        var ahora = clock.GetUtcNow();
        var whatsapp = regla.CanalWhatsapp && evento.AdmiteWhatsapp && aviso.PermitirWhatsApp;

        foreach (var destinatario in destinatarios)
        {
            var notificacion = Notificacion.Crear(tenantId, destinatario.Id, evento.Codigo, aviso.Titulo, aviso.Mensaje,
                aviso.EntidadTipo, aviso.EntidadId, aviso.Clave, regla.CanalInapp, ahora);
            db.Notificaciones.Add(notificacion);

            var preferencia = preferencias.GetValueOrDefault(destinatario.Id);
            var cuando = Programar(silencios.GetValueOrDefault(destinatario.Id), ahora, zona);
            if (preferencia?.RecibirPush ?? true)
            {
                foreach (var dispositivo in dispositivos.Where(d => d.UsuarioId == destinatario.Id))
                {
                    db.Envios.Add(EnvioNotificacion.Crear(tenantId, notificacion.Id, CanalEnvio.Push, dispositivo.TokenFcm, dispositivo.Id, cuando, ahora));
                }
            }
            if (whatsapp && (preferencia?.RecibirWhatsapp ?? true) && !string.IsNullOrWhiteSpace(destinatario.Telefono))
                db.Envios.Add(EnvioNotificacion.Crear(tenantId, notificacion.Id, CanalEnvio.Whatsapp, destinatario.Telefono, null, cuando, ahora));
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<ReglaAviso> ReglaAsync(string evento, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return new ReglaAviso(false, new Dictionary<string, string>());
        var catalogo = await db.Eventos.AsNoTracking().FirstOrDefaultAsync(e => e.Codigo == evento, ct)
            ?? throw new InvalidOperationException($"El evento de notificación '{evento}' no está en el catálogo.");
        var regla = await ReglaDeAsync(tenantId, catalogo, ct);
        return new ReglaAviso(regla.Activa, regla.Parametros);
    }

    private async Task<ReglaNotificacion> ReglaDeAsync(Guid tenantId, EventoNotificacion evento, CancellationToken ct) =>
        await db.Reglas.AsNoTracking().FirstOrDefaultAsync(r => r.EventoCodigo == evento.Codigo, ct)
        ?? ReglaNotificacion.Crear(tenantId, evento);

    /// <summary>Usuarios activos de la empresa según el destinatario del evento (o la persona indicada en el aviso).</summary>
    private async Task<List<UsuarioRef>> DestinatariosAsync(EventoNotificacion evento, Aviso aviso, CancellationToken ct)
    {
        var activos = db.Usuarios.AsNoTracking().Where(u => u.Estado == "activo" && !u.EsSuperAdmin);
        if (aviso.UsuarioDestino is { } usuarioId) return await activos.Where(u => u.Id == usuarioId).ToListAsync(ct);

        return evento.DestinatarioDefecto switch
        {
            Destinatario.Dueno => await ConRolAsync(activos, RolRef.Dueno, ct),
            Destinatario.Vendedores => await ConRolAsync(activos, RolRef.Vendedor, ct),
            Destinatario.Todos => await activos.ToListAsync(ct),
            _ => [],
        };
    }

    private Task<List<UsuarioRef>> ConRolAsync(IQueryable<UsuarioRef> usuarios, string rol, CancellationToken ct) =>
        usuarios.Where(u => db.UsuarioRoles.Any(ur => ur.UsuarioId == u.Id && db.Roles.Any(r => r.Id == ur.RolId && r.Codigo == rol)))
            .ToListAsync(ct);

    /// <summary>Ahora, o al terminar el horario de silencio del usuario (en la hora de la empresa).</summary>
    public static DateTimeOffset Programar(HorarioSilencio? silencio, DateTimeOffset ahora, string? zona)
    {
        if (silencio is null) return ahora;
        var local = FechaEmpresa.Local(ahora, zona).DateTime;
        return silencio.FinSiEnSilencio(local) is { } fin ? ahora.Add(fin - local) : ahora;
    }
}
