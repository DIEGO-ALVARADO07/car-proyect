using Inventario.Notificaciones.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Notificaciones.Application;

/// <summary>Acceso a datos del módulo (lo implementa Infrastructure).</summary>
public interface INotificacionesDbContext
{
    DbSet<ReglaNotificacion> Reglas { get; }
    DbSet<PreferenciaNotificacion> Preferencias { get; }
    DbSet<HorarioSilencio> Silencios { get; }
    DbSet<DispositivoUsuario> Dispositivos { get; }
    DbSet<Notificacion> Notificaciones { get; }
    DbSet<EnvioNotificacion> Envios { get; }
    DbSet<UsoWhatsappMensual> UsoWhatsapp { get; }

    IQueryable<EventoNotificacion> Eventos { get; }
    IQueryable<UsuarioRef> Usuarios { get; }
    IQueryable<UsuarioRolRef> UsuarioRoles { get; }
    IQueryable<RolRef> Roles { get; }
    IQueryable<EmpresaRef> Empresas { get; }
    IQueryable<PlanRef> Planes { get; }

    /// <summary>
    /// Toma hasta <paramref name="maximo"/> envíos pendientes que ya pueden salir, bloqueándolos
    /// (FOR UPDATE SKIP LOCKED): dos despachadores nunca envían el mismo mensaje.
    /// </summary>
    Task<List<Guid>> TomarEnviosAsync(int maximo, DateTimeOffset ahora, CancellationToken ct);

    /// <summary>Bloquea el contador de WhatsApp del mes hasta el final de la transacción (si ya existe).</summary>
    Task BloquearUsoWhatsappAsync(Guid tenantId, DateOnly periodo, CancellationToken ct);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Resultado de entregar un mensaje al proveedor (Firebase o Twilio).</summary>
/// <param name="Reintentar">Falla temporal (red, límite de velocidad, error del servidor): se reintenta.</param>
/// <param name="DestinoInvalido">El token o el número ya no sirve: no se reintenta y el dispositivo se desactiva.</param>
public sealed record ResultadoEnvio(bool Exito, string? MensajeId, decimal? CostoUsd, string? Error, bool Reintentar, bool DestinoInvalido)
{
    public static ResultadoEnvio Ok(string? mensajeId, decimal? costoUsd = null) => new(true, mensajeId, costoUsd, null, false, false);
    public static ResultadoEnvio Temporal(string error) => new(false, null, null, error, true, false);
    public static ResultadoEnvio Definitivo(string error, bool destinoInvalido = false) => new(false, null, null, error, false, destinoInvalido);
}

/// <summary>Mensaje que sale por un canal externo.</summary>
/// <param name="Datos">Para abrir el registro desde la notificación (evento, entidad, id).</param>
public sealed record MensajeSaliente(string Evento, string Titulo, string Mensaje, IReadOnlyDictionary<string, string> Datos);

/// <summary>Push por Firebase Cloud Messaging (lo implementa Infrastructure).</summary>
public interface IEnviadorPush
{
    /// <summary>false = sin credenciales de Firebase: los envíos quedan omitidos.</summary>
    bool Configurado { get; }

    Task<ResultadoEnvio> EnviarAsync(string token, MensajeSaliente mensaje, CancellationToken ct);
}

/// <summary>WhatsApp por Twilio con plantillas aprobadas por Meta (lo implementa Infrastructure).</summary>
public interface IEnviadorWhatsApp
{
    /// <summary>false = sin credenciales de Twilio: los envíos quedan omitidos.</summary>
    bool Configurado { get; }

    /// <summary>true si hay una plantilla aprobada (Content SID) para el evento (RN-16, P-06).</summary>
    bool TienePlantilla(string evento);

    Task<ResultadoEnvio> EnviarAsync(string numero, MensajeSaliente mensaje, CancellationToken ct);
}

public sealed record NotificacionDto(
    Guid Id, string Evento, string Titulo, string Mensaje, string? EntidadTipo, Guid? EntidadId, bool Leida, DateTimeOffset CreadoEn);

public sealed record ContadorDto(int NoLeidas);

/// <param name="Parametros">STOCK_BAJO: horas_agrupacion; DIA_SIN_GANANCIA: umbral_margen_pct; RESUMEN_PERIODICO: frecuencia.</param>
public sealed record ReglaDto(
    string Evento, string Nombre, string? Descripcion, Destinatario Destinatario, bool Activa, bool CanalInapp, bool CanalPush,
    bool CanalWhatsapp, bool AdmiteWhatsapp, Dictionary<string, string> Parametros);

public sealed record GuardarReglaCommand(
    string Evento, bool Activa, bool CanalInapp, bool CanalPush, bool CanalWhatsapp, Dictionary<string, string>? Parametros);

public sealed record PreferenciaDto(string Evento, string Nombre, bool RecibirPush, bool RecibirWhatsapp, bool AdmiteWhatsapp);

public sealed record SilencioDto(TimeOnly Desde, TimeOnly Hasta);

public sealed record PreferenciasDto(List<PreferenciaDto> Eventos, SilencioDto? Silencio);

public sealed record PreferenciaCommand(string Evento, bool RecibirPush, bool RecibirWhatsapp);

/// <param name="Silencio">null = sin horario de silencio.</param>
public sealed record GuardarPreferenciasCommand(List<PreferenciaCommand>? Eventos, SilencioDto? Silencio);

public sealed record RegistrarDispositivoCommand(string Token, PlataformaDispositivo Plataforma, string? Descripcion);

public sealed record EnvioDto(
    Guid Id, Guid NotificacionId, string Evento, string Titulo, string UsuarioNombre, CanalEnvio Canal, EstadoEnvio Estado,
    int Intentos, string? Error, decimal? CostoUsd, DateTimeOffset CreadoEn, DateTimeOffset? EnviadoEn);

/// <param name="Tope">Mensajes de WhatsApp al mes que permite el plan; null = sin tope.</param>
public sealed record UsoWhatsappDto(DateOnly Periodo, int MensajesEnviados, int? Tope, decimal CostoUsd);

public static class NotificacionesErrores
{
    public static readonly AppError SinUsuario =
        AppError.Unauthorized("notificaciones.sin_usuario", "No se pudo identificar al usuario de la sesión.");

    public static readonly AppError SinEmpresa =
        AppError.Forbidden("notificaciones.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError NoEncontrada =
        AppError.NotFound("notificacion.no_encontrada", "La notificación no existe.");

    public static AppError EventoNoExiste(string evento) =>
        AppError.Validation("notificaciones.evento", $"El evento '{evento}' no existe.");

    public static AppError Datos(Exception ex) => AppError.Validation("notificaciones.datos", ex.Message);
}
