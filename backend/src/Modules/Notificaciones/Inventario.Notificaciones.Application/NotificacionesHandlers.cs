using Inventario.Notificaciones.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Notificaciones.Application;

// ---------- Campanita (RF-NOT-01): cada usuario ve solo las suyas ----------

public sealed class ListarNotificacionesHandler(INotificacionesDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<Pagina<NotificacionDto>>> HandleAsync(bool soloNoLeidas, int? pagina, int? tamano, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<Pagina<NotificacionDto>>(NotificacionesErrores.SinUsuario);
        var (numero, tam) = Paginacion.Normalizar(pagina, tamano);
        var consulta = db.Notificaciones.AsNoTracking().Where(n => n.UsuarioId == usuarioId);
        if (soloNoLeidas) consulta = consulta.Where(n => !n.Leida);

        var total = await consulta.CountAsync(ct);
        var items = await consulta.OrderByDescending(n => n.CreadoEn).Skip((numero - 1) * tam).Take(tam)
            .Select(n => new NotificacionDto(n.Id, n.EventoCodigo, n.Titulo, n.Mensaje, n.EntidadTipo, n.EntidadId, n.Leida, n.CreadoEn))
            .ToListAsync(ct);
        return Result.Success(new Pagina<NotificacionDto>(items, numero, tam, total));
    }
}

public sealed class ContarNoLeidasHandler(INotificacionesDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<ContadorDto>> HandleAsync(CancellationToken ct) =>
        usuario.UsuarioId is not { } usuarioId
            ? Result.Failure<ContadorDto>(NotificacionesErrores.SinUsuario)
            : Result.Success(new ContadorDto(await db.Notificaciones.CountAsync(n => n.UsuarioId == usuarioId && !n.Leida, ct)));
}

/// <summary>Marca una notificación (o todas, con id null) como leída.</summary>
public sealed class MarcarLeidaHandler(INotificacionesDbContext db, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<ContadorDto>> HandleAsync(Guid? id, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ContadorDto>(NotificacionesErrores.SinUsuario);
        var ahora = clock.GetUtcNow();
        if (id is { } notificacionId)
        {
            var notificacion = await db.Notificaciones.FirstOrDefaultAsync(n => n.Id == notificacionId && n.UsuarioId == usuarioId, ct);
            if (notificacion is null) return Result.Failure<ContadorDto>(NotificacionesErrores.NoEncontrada);
            notificacion.MarcarLeida(ahora);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            await db.Notificaciones.Where(n => n.UsuarioId == usuarioId && !n.Leida)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.Leida, true).SetProperty(n => n.LeidaEn, ahora), ct);
        }
        return Result.Success(new ContadorDto(await db.Notificaciones.CountAsync(n => n.UsuarioId == usuarioId && !n.Leida, ct)));
    }
}

// ---------- Dispositivos para push (RF-NOT-02) ----------

public sealed class RegistrarDispositivoHandler(INotificacionesDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(RegistrarDispositivoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<bool>(NotificacionesErrores.SinUsuario);
        var token = command.Token?.Trim() ?? "";
        var ahora = clock.GetUtcNow();
        try
        {
            // El token es único en toda la plataforma: si el teléfono era de otra sesión (u otra empresa), pasa a este usuario.
            DispositivoUsuario? dispositivo;
            using (tenant.ElevarAccesoSistema())
            {
                dispositivo = await db.Dispositivos.FirstOrDefaultAsync(d => d.TokenFcm == token, ct);
                if (dispositivo is null)
                    db.Dispositivos.Add(DispositivoUsuario.Registrar(tenant.TenantId, usuarioId, token, command.Plataforma, command.Descripcion, ahora));
                else
                    dispositivo.Asignar(tenant.TenantId, usuarioId, command.Plataforma, command.Descripcion, ahora);
                await db.SaveChangesAsync(ct);
            }
        }
        catch (DomainException ex)
        {
            return Result.Failure<bool>(NotificacionesErrores.Datos(ex));
        }
        return Result.Success(true);
    }
}

/// <summary>Al cerrar sesión el dispositivo deja de recibir push.</summary>
public sealed class QuitarDispositivoHandler(INotificacionesDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<bool>> HandleAsync(string? token, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<bool>(NotificacionesErrores.SinUsuario);
        var limpio = token?.Trim() ?? "";
        var dispositivo = await db.Dispositivos.FirstOrDefaultAsync(d => d.TokenFcm == limpio && d.UsuarioId == usuarioId, ct);
        if (dispositivo is null) return Result.Success(false);
        dispositivo.Desactivar();
        await db.SaveChangesAsync(ct);
        return Result.Success(true);
    }
}

// ---------- Preferencias del usuario (RF-NOT-05) ----------

public sealed class ObtenerPreferenciasHandler(INotificacionesDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<PreferenciasDto>> HandleAsync(CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<PreferenciasDto>(NotificacionesErrores.SinUsuario);
        return Result.Success(await Lectura.PreferenciasAsync(db, usuarioId, ct));
    }
}

public sealed class GuardarPreferenciasHandler(INotificacionesDbContext db, ITenantContext tenant, IUsuarioActual usuario)
{
    public async Task<Result<PreferenciasDto>> HandleAsync(GuardarPreferenciasCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<PreferenciasDto>(NotificacionesErrores.SinUsuario);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<PreferenciasDto>(NotificacionesErrores.SinEmpresa);

        var eventos = await db.Eventos.Select(e => e.Codigo).ToListAsync(ct);
        var actuales = await db.Preferencias.Where(p => p.UsuarioId == usuarioId).ToDictionaryAsync(p => p.EventoCodigo, ct);
        foreach (var p in command.Eventos ?? [])
        {
            if (!eventos.Contains(p.Evento)) return Result.Failure<PreferenciasDto>(NotificacionesErrores.EventoNoExiste(p.Evento));
            if (actuales.TryGetValue(p.Evento, out var actual)) actual.Cambiar(p.RecibirPush, p.RecibirWhatsapp);
            else db.Preferencias.Add(PreferenciaNotificacion.Crear(tenantId, usuarioId, p.Evento, p.RecibirPush, p.RecibirWhatsapp));
        }

        var silencio = await db.Silencios.FirstOrDefaultAsync(s => s.UsuarioId == usuarioId, ct);
        try
        {
            if (command.Silencio is null) { if (silencio is not null) db.Silencios.Remove(silencio); }
            else if (silencio is null) db.Silencios.Add(HorarioSilencio.Crear(tenantId, usuarioId, command.Silencio.Desde, command.Silencio.Hasta));
            else silencio.Cambiar(command.Silencio.Desde, command.Silencio.Hasta);
        }
        catch (DomainException ex)
        {
            return Result.Failure<PreferenciasDto>(NotificacionesErrores.Datos(ex));
        }

        await db.SaveChangesAsync(ct);
        return Result.Success(await Lectura.PreferenciasAsync(db, usuarioId, ct));
    }
}

// ---------- Reglas de la empresa (RF-NOT-04): matriz evento → canales ----------

public sealed class ListarReglasHandler(INotificacionesDbContext db)
{
    public async Task<List<ReglaDto>> HandleAsync(CancellationToken ct) => await Lectura.ReglasAsync(db, ct);
}

public sealed class GuardarReglasHandler(INotificacionesDbContext db, ITenantContext tenant)
{
    public async Task<Result<List<ReglaDto>>> HandleAsync(IReadOnlyList<GuardarReglaCommand> reglas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reglas);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<List<ReglaDto>>(NotificacionesErrores.SinEmpresa);

        var eventos = await db.Eventos.AsNoTracking().ToDictionaryAsync(e => e.Codigo, ct);
        var actuales = await db.Reglas.ToDictionaryAsync(r => r.EventoCodigo, ct);
        foreach (var r in reglas)
        {
            if (!eventos.TryGetValue(r.Evento, out var evento)) return Result.Failure<List<ReglaDto>>(NotificacionesErrores.EventoNoExiste(r.Evento));
            if (!actuales.TryGetValue(r.Evento, out var regla))
            {
                regla = ReglaNotificacion.Crear(tenantId, evento);
                db.Reglas.Add(regla);
                actuales[r.Evento] = regla;
            }
            try { regla.Configurar(evento, r.Activa, r.CanalInapp, r.CanalPush, r.CanalWhatsapp, r.Parametros); }
            catch (DomainException ex) { return Result.Failure<List<ReglaDto>>(NotificacionesErrores.Datos(ex)); }
        }

        await db.SaveChangesAsync(ct);
        return Result.Success(await Lectura.ReglasAsync(db, ct));
    }
}

// ---------- Registro de envíos y uso de WhatsApp (RF-NOT-06, 07) ----------

public sealed class ListarEnviosHandler(INotificacionesDbContext db)
{
    public async Task<Pagina<EnvioDto>> HandleAsync(EstadoEnvio? estado, CanalEnvio? canal, int? pagina, int? tamano, CancellationToken ct)
    {
        var (numero, tam) = Paginacion.Normalizar(pagina, tamano);
        var envios = db.Envios.AsNoTracking();
        if (estado is { } e) envios = envios.Where(x => x.Estado == e);
        if (canal is { } c) envios = envios.Where(x => x.Canal == c);

        var total = await envios.CountAsync(ct);
        var items = await envios.OrderByDescending(x => x.CreadoEn).Skip((numero - 1) * tam).Take(tam)
            .Join(db.Notificaciones, x => x.NotificacionId, n => n.Id, (x, n) => new { x, n })
            .Select(v => new EnvioDto(
                v.x.Id, v.n.Id, v.n.EventoCodigo, v.n.Titulo,
                db.Usuarios.Where(u => u.Id == v.n.UsuarioId).Select(u => u.Nombre).FirstOrDefault() ?? "",
                v.x.Canal, v.x.Estado, v.x.Intentos, v.x.Error, v.x.CostoUsd, v.x.CreadoEn, v.x.EnviadoEn))
            .ToListAsync(ct);
        return new Pagina<EnvioDto>(items, numero, tam, total);
    }
}

public sealed class UsoWhatsappHandler(INotificacionesDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<UsoWhatsappDto>> HandleAsync(CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Result.Failure<UsoWhatsappDto>(NotificacionesErrores.SinEmpresa);
        var empresa = await db.Empresas.Where(e => e.Id == tenantId)
            .Select(e => new { e.ZonaHoraria, Tope = db.Planes.Where(p => p.Id == e.PlanId).Select(p => p.MaxWhatsappMes).FirstOrDefault() })
            .FirstAsync(ct);
        var hoy = FechaEmpresa.Hoy(clock.GetUtcNow(), empresa.ZonaHoraria);
        var periodo = new DateOnly(hoy.Year, hoy.Month, 1);
        var uso = await db.UsoWhatsapp.AsNoTracking().FirstOrDefaultAsync(u => u.Periodo == periodo, ct);
        return Result.Success(new UsoWhatsappDto(periodo, uso?.MensajesEnviados ?? 0, empresa.Tope, uso?.CostoUsd ?? 0));
    }
}

internal static class Lectura
{
    public static async Task<List<ReglaDto>> ReglasAsync(INotificacionesDbContext db, CancellationToken ct)
    {
        var eventos = await db.Eventos.AsNoTracking().OrderBy(e => e.Codigo).ToListAsync(ct);
        var reglas = await db.Reglas.AsNoTracking().ToDictionaryAsync(r => r.EventoCodigo, ct);
        return [.. eventos
            .Where(e => e.DestinatarioDefecto != Destinatario.Cliente) // el recordatorio al cliente se configura en la política de crédito
            .Select(e =>
            {
                var r = reglas.GetValueOrDefault(e.Codigo);
                return new ReglaDto(e.Codigo, e.Nombre, e.Descripcion, e.DestinatarioDefecto, r?.Activa ?? true,
                    r?.CanalInapp ?? e.CanalInappDefecto, r?.CanalPush ?? e.CanalPushDefecto, r?.CanalWhatsapp ?? e.CanalWhatsappDefecto,
                    e.AdmiteWhatsapp, r?.Parametros ?? []);
            })];
    }

    public static async Task<PreferenciasDto> PreferenciasAsync(INotificacionesDbContext db, Guid usuarioId, CancellationToken ct)
    {
        var eventos = await db.Eventos.AsNoTracking().Where(e => e.DestinatarioDefecto != Destinatario.Cliente)
            .OrderBy(e => e.Codigo).ToListAsync(ct);
        var preferencias = await db.Preferencias.AsNoTracking().Where(p => p.UsuarioId == usuarioId).ToDictionaryAsync(p => p.EventoCodigo, ct);
        var silencio = await db.Silencios.AsNoTracking().FirstOrDefaultAsync(s => s.UsuarioId == usuarioId, ct);
        return new PreferenciasDto(
            [.. eventos.Select(e => new PreferenciaDto(e.Codigo, e.Nombre, preferencias.GetValueOrDefault(e.Codigo)?.RecibirPush ?? true,
                preferencias.GetValueOrDefault(e.Codigo)?.RecibirWhatsapp ?? true, e.AdmiteWhatsapp))],
            silencio is null ? null : new SilencioDto(silencio.Desde, silencio.Hasta));
    }
}
