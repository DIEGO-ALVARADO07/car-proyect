using System.Globalization;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;

namespace Inventario.Notificaciones.Domain;

/// <summary>
/// RF-NOT-04: canales de un evento en la empresa y sus parámetros. Si la empresa no la ha guardado,
/// valen los del catálogo (<see cref="EventoNotificacion"/>).
/// </summary>
public sealed class ReglaNotificacion : Entity, ITenantEntity, IAuditable
{
    /// <summary>Parámetros que admite cada evento y su rango.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, (decimal Min, decimal Max)>> ParametrosNumericos =
        new Dictionary<string, IReadOnlyDictionary<string, (decimal, decimal)>>(StringComparer.Ordinal)
        {
            [EventosNotificacion.StockBajo] = new Dictionary<string, (decimal, decimal)> { ["horas_agrupacion"] = (1, 168) },
            [EventosNotificacion.DiaSinGanancia] = new Dictionary<string, (decimal, decimal)> { ["umbral_margen_pct"] = (0, 100) },
        };

    public static readonly IReadOnlyList<string> FrecuenciasResumen = ["semanal", "mensual", "ambas"];

    public Guid TenantId { get; private set; }
    public string EventoCodigo { get; private set; } = null!;
    public bool CanalInapp { get; private set; }
    public bool CanalPush { get; private set; }
    public bool CanalWhatsapp { get; private set; }
    public Dictionary<string, string> Parametros { get; private set; } = [];
    public bool Activa { get; private set; }

    private ReglaNotificacion() { }

    public static ReglaNotificacion Crear(Guid tenantId, EventoNotificacion evento)
    {
        ArgumentNullException.ThrowIfNull(evento);
        return new ReglaNotificacion
        {
            TenantId = tenantId,
            EventoCodigo = evento.Codigo,
            CanalInapp = evento.CanalInappDefecto,
            CanalPush = evento.CanalPushDefecto,
            CanalWhatsapp = evento.CanalWhatsappDefecto,
            Activa = true,
        };
    }

    public void Configurar(EventoNotificacion evento, bool activa, bool inapp, bool push, bool whatsapp, IReadOnlyDictionary<string, string>? parametros)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (whatsapp && !evento.AdmiteWhatsapp)
            throw new DomainException($"El evento {evento.Codigo} no se envía por WhatsApp (solo pagos, día sin ganancia y resumen).");

        var limpios = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (nombre, valor) in parametros ?? new Dictionary<string, string>())
        {
            if (ParametrosNumericos.TryGetValue(evento.Codigo, out var admitidos) && admitidos.TryGetValue(nombre, out var rango))
            {
                if (!decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out var numero) || numero < rango.Min || numero > rango.Max)
                    throw new DomainException($"El parámetro {nombre} debe ser un número entre {rango.Min} y {rango.Max}.");
                limpios[nombre] = numero.ToString(CultureInfo.InvariantCulture);
            }
            else if (evento.Codigo == EventosNotificacion.ResumenPeriodico && nombre == "frecuencia")
            {
                var frecuencia = valor?.Trim().ToLowerInvariant() ?? "";
                if (!FrecuenciasResumen.Contains(frecuencia))
                    throw new DomainException("La frecuencia del resumen es semanal, mensual o ambas.");
                limpios[nombre] = frecuencia;
            }
            else
            {
                throw new DomainException($"El evento {evento.Codigo} no tiene el parámetro {nombre}.");
            }
        }

        Activa = activa;
        CanalInapp = inapp;
        CanalPush = push;
        CanalWhatsapp = whatsapp;
        Parametros = limpios;
    }
}

/// <summary>RF-NOT-05: lo que cada usuario quiere recibir por push y por WhatsApp de un evento.</summary>
public sealed class PreferenciaNotificacion : Entity, ITenantEntity
{
    public Guid TenantId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string EventoCodigo { get; private set; } = null!;
    public bool RecibirPush { get; private set; }
    public bool RecibirWhatsapp { get; private set; }

    private PreferenciaNotificacion() { }

    public static PreferenciaNotificacion Crear(Guid tenantId, Guid usuarioId, string eventoCodigo, bool push, bool whatsapp) =>
        new() { TenantId = tenantId, UsuarioId = usuarioId, EventoCodigo = eventoCodigo, RecibirPush = push, RecibirWhatsapp = whatsapp };

    public void Cambiar(bool push, bool whatsapp)
    {
        RecibirPush = push;
        RecibirWhatsapp = whatsapp;
    }
}

/// <summary>
/// RF-NOT-05: horario de silencio del usuario (en la hora de la empresa). Lo que llegue en ese
/// horario se guarda en la campanita y el push o WhatsApp sale al terminar el silencio.
/// Puede cruzar la medianoche (22:00 a 07:00).
/// </summary>
public sealed class HorarioSilencio : Entity, ITenantEntity
{
    public Guid TenantId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public TimeOnly Desde { get; private set; }
    public TimeOnly Hasta { get; private set; }

    private HorarioSilencio() { }

    public static HorarioSilencio Crear(Guid tenantId, Guid usuarioId, TimeOnly desde, TimeOnly hasta)
    {
        if (desde == hasta) throw new DomainException("El silencio debe empezar y terminar a horas distintas.");
        return new HorarioSilencio { TenantId = tenantId, UsuarioId = usuarioId, Desde = desde, Hasta = hasta };
    }

    public void Cambiar(TimeOnly desde, TimeOnly hasta)
    {
        if (desde == hasta) throw new DomainException("El silencio debe empezar y terminar a horas distintas.");
        Desde = desde;
        Hasta = hasta;
    }

    /// <summary>null si a esa hora local no hay silencio; si no, la hora local en que termina.</summary>
    public DateTime? FinSiEnSilencio(DateTime local)
    {
        var hora = TimeOnly.FromDateTime(local);
        var cruzaMedianoche = Desde > Hasta;
        var enSilencio = cruzaMedianoche ? hora >= Desde || hora < Hasta : hora >= Desde && hora < Hasta;
        if (!enSilencio) return null;

        var dia = DateOnly.FromDateTime(local);
        if (cruzaMedianoche && hora >= Desde) dia = dia.AddDays(1);
        return dia.ToDateTime(Hasta);
    }
}

public enum PlataformaDispositivo
{
    Android,
    Web,
    Ios,
}

/// <summary>RF-NOT-02: dispositivo que recibe push (token de Firebase). Se registra al iniciar sesión y se quita al cerrarla.</summary>
public sealed class DispositivoUsuario : Entity, ITenantOptionalEntity
{
    public const int MaxToken = 500;
    public const int MaxDescripcion = 150;

    public Guid? TenantId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string TokenFcm { get; private set; } = null!;
    public PlataformaDispositivo Plataforma { get; private set; }
    public string? Descripcion { get; private set; }
    public bool Activo { get; private set; }
    public DateTimeOffset UltimoUso { get; private set; }

    private DispositivoUsuario() { }

    public static DispositivoUsuario Registrar(
        Guid? tenantId, Guid usuarioId, string token, PlataformaDispositivo plataforma, string? descripcion, DateTimeOffset ahora)
    {
        var dispositivo = new DispositivoUsuario { TokenFcm = Texto.Obligatorio(token, MaxToken, "El token del dispositivo") };
        dispositivo.Asignar(tenantId, usuarioId, plataforma, descripcion, ahora);
        return dispositivo;
    }

    /// <summary>El mismo teléfono puede pasar a otro usuario (otra sesión): el token queda con el último.</summary>
    public void Asignar(Guid? tenantId, Guid usuarioId, PlataformaDispositivo plataforma, string? descripcion, DateTimeOffset ahora)
    {
        TenantId = tenantId;
        UsuarioId = usuarioId;
        Plataforma = plataforma;
        Descripcion = Texto.Opcional(descripcion, MaxDescripcion, "La descripción");
        Activo = true;
        UltimoUso = ahora;
    }

    /// <summary>Firebase dijo que el token ya no existe (app desinstalada) o el usuario cerró sesión.</summary>
    public void Desactivar() => Activo = false;
}

/// <summary>RF-NOT-01: notificación de la campanita. Toda notificación queda aquí, sin importar el canal.</summary>
public sealed class Notificacion : Entity, ITenantOptionalEntity
{
    public const int MaxTitulo = 120;
    public const int MaxMensaje = 500;
    public const int MaxClave = 120;

    public Guid? TenantId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string EventoCodigo { get; private set; } = null!;
    public string Titulo { get; private set; } = null!;
    public string Mensaje { get; private set; } = null!;
    public string? EntidadTipo { get; private set; }
    public Guid? EntidadId { get; private set; }

    /// <summary>Evita repetir el mismo aviso al mismo usuario (tareas programadas).</summary>
    public string? Clave { get; private set; }
    public bool Leida { get; private set; }
    public DateTimeOffset? LeidaEn { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private Notificacion() { }

    /// <param name="visible">false = el evento no va a la campanita en esta empresa: queda como leída (solo historial).</param>
    public static Notificacion Crear(
        Guid? tenantId, Guid usuarioId, string evento, string titulo, string mensaje, string? entidadTipo, Guid? entidadId,
        string? clave, bool visible, DateTimeOffset ahora) => new()
    {
        TenantId = tenantId,
        UsuarioId = usuarioId,
        EventoCodigo = evento,
        Titulo = Recortar(titulo, MaxTitulo),
        Mensaje = Recortar(mensaje, MaxMensaje),
        EntidadTipo = entidadTipo,
        EntidadId = entidadId,
        Clave = clave is null ? null : Recortar(clave, MaxClave),
        Leida = !visible,
        LeidaEn = visible ? null : ahora,
        CreadoEn = ahora,
    };

    public void MarcarLeida(DateTimeOffset ahora)
    {
        if (Leida) return;
        Leida = true;
        LeidaEn = ahora;
    }

    private static string Recortar(string texto, int maximo)
    {
        var limpio = texto.Trim();
        return limpio.Length <= maximo ? limpio : limpio[..(maximo - 1)] + "…";
    }
}

public enum CanalEnvio
{
    Push,
    Whatsapp,
}

/// <summary>pendiente → enviado (o fallido tras los reintentos, u omitido si no se puede enviar por ese canal).</summary>
public enum EstadoEnvio
{
    Pendiente,
    Enviado,
    Entregado,
    Leido,
    Fallido,
    Omitido,
}

/// <summary>
/// RF-NOT-07: cada envío por un canal externo (push o WhatsApp), con su estado, intentos y costo.
/// Lo procesa el despachador en segundo plano, con reintentos (1, 2, 4, 8 minutos…).
/// </summary>
public sealed class EnvioNotificacion : Entity, ITenantOptionalEntity
{
    public const int MaxIntentos = 5;
    public const int MaxError = 500;

    public Guid? TenantId { get; private set; }
    public Guid NotificacionId { get; private set; }
    public CanalEnvio Canal { get; private set; }

    /// <summary>Token de Firebase o número de WhatsApp.</summary>
    public string Destino { get; private set; } = null!;
    public Guid? DispositivoId { get; private set; }
    public string? ProveedorMensajeId { get; private set; }
    public EstadoEnvio Estado { get; private set; }
    public int Intentos { get; private set; }
    public string? Error { get; private set; }
    public decimal? CostoUsd { get; private set; }

    /// <summary>Cuándo puede salir: ahora, al terminar el silencio del usuario o en el próximo reintento.</summary>
    public DateTimeOffset ProgramadoPara { get; private set; }
    public DateTimeOffset? EnviadoEn { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    private EnvioNotificacion() { }

    public static EnvioNotificacion Crear(
        Guid? tenantId, Guid notificacionId, CanalEnvio canal, string destino, Guid? dispositivoId, DateTimeOffset programadoPara,
        DateTimeOffset ahora) => new()
    {
        TenantId = tenantId,
        NotificacionId = notificacionId,
        Canal = canal,
        Destino = destino,
        DispositivoId = dispositivoId,
        Estado = EstadoEnvio.Pendiente,
        ProgramadoPara = programadoPara,
        CreadoEn = ahora,
    };

    public void Enviado(string? proveedorMensajeId, decimal? costoUsd, DateTimeOffset ahora)
    {
        Intentos++;
        Estado = EstadoEnvio.Enviado;
        ProveedorMensajeId = proveedorMensajeId;
        CostoUsd = costoUsd;
        Error = null;
        EnviadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>
    /// Estado de entrega que informa Twilio (webhook). Solo avanza (enviado → entregado → leído); una
    /// falla después de enviado queda como fallido con su error.
    /// </summary>
    public void ActualizarEntrega(EstadoEnvio estado, string? error, DateTimeOffset ahora)
    {
        if (Estado is EstadoEnvio.Omitido or EstadoEnvio.Pendiente) return;
        if (estado == EstadoEnvio.Fallido)
        {
            if (Estado == EstadoEnvio.Leido) return;
            Estado = EstadoEnvio.Fallido;
            Error = Recortar(error ?? "WhatsApp no pudo entregar el mensaje.");
        }
        else if (estado > Estado && estado is EstadoEnvio.Entregado or EstadoEnvio.Leido)
        {
            Estado = estado;
        }
        ActualizadoEn = ahora;
    }

    /// <summary>Falla temporal: se reintenta con espera creciente hasta <see cref="MaxIntentos"/>; falla definitiva: no.</summary>
    public void Fallo(string error, bool reintentar, DateTimeOffset ahora)
    {
        Intentos++;
        Error = Recortar(error);
        ActualizadoEn = ahora;
        if (reintentar && Intentos < MaxIntentos)
        {
            ProgramadoPara = ahora.AddMinutes(Math.Pow(2, Intentos - 1));
            return;
        }
        Estado = EstadoEnvio.Fallido;
    }

    /// <summary>No se intenta: canal sin configurar, sin plantilla aprobada o tope de WhatsApp alcanzado.</summary>
    public void Omitir(string motivo, DateTimeOffset ahora)
    {
        Estado = EstadoEnvio.Omitido;
        Error = Recortar(motivo);
        ActualizadoEn = ahora;
    }

    private static string Recortar(string texto) => texto.Length <= MaxError ? texto : texto[..MaxError];
}

/// <summary>RF-NOT-06: mensajes de WhatsApp del mes (avisos al empresario y recordatorios a clientes) contra el tope del plan.</summary>
public sealed class UsoWhatsappMensual : Entity, ITenantEntity
{
    public Guid TenantId { get; private set; }

    /// <summary>Primer día del mes.</summary>
    public DateOnly Periodo { get; private set; }
    public int MensajesEnviados { get; private set; }
    public decimal CostoUsd { get; private set; }

    private UsoWhatsappMensual() { }

    public static UsoWhatsappMensual Crear(Guid tenantId, DateOnly periodo) =>
        new() { TenantId = tenantId, Periodo = new DateOnly(periodo.Year, periodo.Month, 1) };

    public void Sumar(decimal? costoUsd)
    {
        MensajesEnviados++;
        CostoUsd += costoUsd ?? 0;
    }
}
