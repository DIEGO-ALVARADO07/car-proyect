using Inventario.Notificaciones.Application;
using Inventario.Notificaciones.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Notificaciones.Infrastructure.Persistence;

/// <summary>
/// Tablas de notificaciones: catálogo de eventos, reglas por empresa, preferencias, dispositivos,
/// campanita, cola de envíos y uso de WhatsApp. Sus migraciones van al final (después de Calendario).
/// </summary>
public sealed class NotificacionesDbContext(DbContextOptions<NotificacionesDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), INotificacionesDbContext
{
    public const string Modulo = "notificaciones";

    public DbSet<ReglaNotificacion> Reglas => Set<ReglaNotificacion>();
    public DbSet<PreferenciaNotificacion> Preferencias => Set<PreferenciaNotificacion>();
    public DbSet<HorarioSilencio> Silencios => Set<HorarioSilencio>();
    public DbSet<DispositivoUsuario> Dispositivos => Set<DispositivoUsuario>();
    public DbSet<Notificacion> Notificaciones => Set<Notificacion>();
    public DbSet<EnvioNotificacion> Envios => Set<EnvioNotificacion>();
    public DbSet<UsoWhatsappMensual> UsoWhatsapp => Set<UsoWhatsappMensual>();

    public IQueryable<EventoNotificacion> Eventos => Set<EventoNotificacion>().AsNoTracking();
    public IQueryable<UsuarioRef> Usuarios => Set<UsuarioRef>().AsNoTracking();
    public IQueryable<UsuarioRolRef> UsuarioRoles => Set<UsuarioRolRef>().AsNoTracking();
    public IQueryable<RolRef> Roles => Set<RolRef>().AsNoTracking();
    public IQueryable<EmpresaRef> Empresas => Set<EmpresaRef>().AsNoTracking();
    public IQueryable<PlanRef> Planes => Set<PlanRef>().AsNoTracking();

    public Task<List<Guid>> TomarEnviosAsync(int maximo, DateTimeOffset ahora, CancellationToken ct) =>
        Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM envios_notificacion
            WHERE estado = 'pendiente' AND programado_para <= {ahora.ToUniversalTime()}
            ORDER BY programado_para
            LIMIT {maximo}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);

    public Task BloquearUsoWhatsappAsync(Guid tenantId, DateOnly periodo, CancellationToken ct) =>
        Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM uso_whatsapp_mensual WHERE tenant_id = {tenantId} AND periodo = {periodo} FOR UPDATE
            """).ToListAsync(ct);
}
