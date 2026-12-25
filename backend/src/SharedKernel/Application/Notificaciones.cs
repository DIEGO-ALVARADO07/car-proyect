using System.Globalization;

namespace Inventario.SharedKernel.Application;

/// <summary>Códigos del catálogo de eventos de notificación (matriz 3.12.1 del SRS).</summary>
public static class EventosNotificacion
{
    public const string VentaRegistrada = "VENTA_REGISTRADA";
    public const string VentaAnulada = "VENTA_ANULADA";
    public const string CierreCajaDiferencia = "CIERRE_CAJA_DIFERENCIA";
    public const string StockBajo = "STOCK_BAJO";
    public const string ImportacionPendientes = "IMPORTACION_PENDIENTES";
    public const string ProductoModificado = "PRODUCTO_MODIFICADO";
    public const string CalendarioModificado = "CALENDARIO_MODIFICADO";
    public const string CreditoNuevo = "CREDITO_NUEVO";
    public const string CreditoPorAprobar = "CREDITO_POR_APROBAR";
    public const string CreditoSolicitudResuelta = "CREDITO_SOLICITUD_RESUELTA";
    public const string RecordatorioPagoCliente = "RECORDATORIO_PAGO_CLIENTE";
    public const string CreditoVencido = "CREDITO_VENCIDO";
    public const string PagoProximo = "PAGO_PROXIMO";
    public const string PagoVencido = "PAGO_VENCIDO";
    public const string DiaSinGanancia = "DIA_SIN_GANANCIA";
    public const string ResumenPeriodico = "RESUMEN_PERIODICO";
    public const string TopeWhatsapp = "TOPE_WHATSAPP";
}

/// <summary>
/// Un aviso para los usuarios de la empresa actual. A quién le llega lo dice el catálogo del evento
/// (Dueño, vendedores…) salvo que se indique <see cref="UsuarioDestino"/> (el vendedor que pidió el
/// crédito, el responsable de un crédito). Los canales salen de la regla de la empresa y de las
/// preferencias de cada usuario (RF-NOT-04, 05).
/// </summary>
public sealed record Aviso(string Evento, string Titulo, string Mensaje)
{
    /// <summary>Registro al que enlaza la notificación (RF-NOT-01): "venta", "credito", "obligacion"…</summary>
    public string? EntidadTipo { get; init; }

    public Guid? EntidadId { get; init; }

    /// <summary>Para eventos dirigidos a una persona (solicitante, responsable).</summary>
    public Guid? UsuarioDestino { get; init; }

    /// <summary>
    /// Evita repetir: un usuario recibe una sola vez el mismo evento con la misma clave (las tareas
    /// programadas corren varias veces al día).
    /// </summary>
    public string? Clave { get; init; }

    /// <summary>false = este aviso no sale por WhatsApp aunque la regla lo permita (ej. obligación sin WhatsApp).</summary>
    public bool PermitirWhatsApp { get; init; } = true;
}

/// <summary>Regla de un evento en la empresa: si está activa y sus parámetros (horas de agrupación, umbral…).</summary>
public sealed record ReglaAviso(bool Activa, IReadOnlyDictionary<string, string> Parametros)
{
    public decimal Numero(string nombre, decimal porDefecto) =>
        Parametros.TryGetValue(nombre, out var texto)
        && decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out var valor)
            ? valor
            : porDefecto;

    public string Texto(string nombre, string porDefecto) =>
        Parametros.TryGetValue(nombre, out var texto) && !string.IsNullOrWhiteSpace(texto) ? texto : porDefecto;
}

/// <summary>
/// Publica avisos (lo implementa el módulo Notificaciones). Guarda la notificación in-app y deja en
/// cola los envíos por push y WhatsApp, en la misma transacción del caso de uso que la llama:
/// si el cambio se deshace, el aviso también. Quien hizo el cambio no se avisa a sí mismo.
/// </summary>
public interface INotificador
{
    Task NotificarAsync(Aviso aviso, CancellationToken ct);

    Task<ReglaAviso> ReglaAsync(string evento, CancellationToken ct);
}

/// <summary>
/// Tarea que corre varias veces al día para cada empresa activa (avisos programados). Corre en el
/// contexto de esa empresa; debe ser idempotente (usar <see cref="Aviso.Clave"/>).
/// </summary>
public interface ITareaProgramada
{
    string Nombre { get; }

    /// <param name="hoy">Fecha de hoy en la zona horaria de la empresa.</param>
    Task EjecutarAsync(DateOnly hoy, CancellationToken ct);
}

/// <summary>
/// Tarea que corre una vez al día para toda la plataforma, no para una empresa (borrar registros viejos).
/// Puede repetirse sin problema: corre también cada vez que arranca la API.
/// </summary>
public interface ITareaMantenimiento
{
    string Nombre { get; }

    /// <returns>Cuántos registros borró (queda en el registro del servidor).</returns>
    Task<int> EjecutarAsync(CancellationToken ct);
}

/// <summary>
/// Empresa en la que corre un trabajo en segundo plano (sin petición HTTP). El contexto de empresa
/// lo usa cuando no hay usuario autenticado.
/// </summary>
public sealed class ContextoTrabajo
{
    public Guid? TenantId { get; set; }

    /// <summary>Persona que pidió el trabajo, si la hubo: el historial y la auditoría quedan a su nombre.</summary>
    public Guid? UsuarioId { get; set; }

    /// <summary>Dirección desde la que lo pidió (auditoría).</summary>
    public string? Ip { get; set; }

    /// <summary>Momento de la corrida; null = la hora del servidor (las pruebas lo fijan).</summary>
    public DateTimeOffset? Ahora { get; set; }
}

// ---------- WhatsApp al cliente final y respuestas de Twilio ----------

/// <summary>Recordatorio informativo para el cliente final de una empresa (RF-CAR-27, 28).</summary>
/// <param name="Numero">Celular del cliente en formato E.164.</param>
/// <param name="Referencia">Para rastrearlo (ej. "recordatorio:&lt;id&gt;").</param>
public sealed record MensajeWhatsAppCliente(string Numero, string Titulo, string Mensaje, string Referencia);

public enum EstadoRespuestaWhatsApp
{
    Enviado,
    /// <summary>Twilio sin configurar o sin plantilla aprobada para el evento.</summary>
    SinConfigurar,
    /// <summary>La empresa llegó al tope mensual de WhatsApp de su plan.</summary>
    SinCupo,
    FalloTemporal,
    FalloDefinitivo,
}

public sealed record RespuestaWhatsApp(EstadoRespuestaWhatsApp Estado, string? MensajeId, decimal? CostoUsd, string? Detalle);

/// <summary>
/// Envía WhatsApp al cliente final de la empresa actual con la plantilla RECORDATORIO_PAGO_CLIENTE.
/// Cuenta para el tope mensual del plan (RN-22) y avisa al 80 % y al 100 % (lo implementa Notificaciones).
/// </summary>
public interface IWhatsAppClientes
{
    Task<RespuestaWhatsApp> EnviarAsync(MensajeWhatsAppCliente mensaje, CancellationToken ct);
}

/// <summary>Estado de entrega que informa Twilio por su webhook.</summary>
public enum EntregaWhatsApp
{
    Enviado,
    Entregado,
    Leido,
    Fallido,
}

/// <summary>
/// Actualiza el estado de un mensaje enviado por WhatsApp a partir del webhook de Twilio. Lo implementa
/// cada módulo que envía (avisos a usuarios y recordatorios a clientes); devuelve true si el mensaje era suyo.
/// </summary>
public interface IEstadoWhatsApp
{
    Task<bool> ActualizarAsync(string mensajeId, EntregaWhatsApp estado, string? detalleError, CancellationToken ct);
}

/// <summary>
/// RF-CAR-31: el cliente respondió "NO" o "BAJA": se le quita la autorización de WhatsApp en todas las
/// empresas (el número remitente es el mismo para todas). Devuelve cuántos clientes se dieron de baja.
/// </summary>
public interface IBajaWhatsApp
{
    Task<int> DarDeBajaAsync(string numeroE164, CancellationToken ct);
}

/// <summary>Textos de los avisos.</summary>
public static class Formato
{
    /// <summary>$1.234.567 (pesos sin decimales, separador de miles con punto).</summary>
    public static string Pesos(decimal valor) =>
        (valor < 0 ? "-$" : "$")
        + decimal.Round(Math.Abs(valor), 0, MidpointRounding.AwayFromZero).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');

    public static string Fecha(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
