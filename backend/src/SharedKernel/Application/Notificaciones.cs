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
/// Empresa en la que corre un trabajo en segundo plano (sin petición HTTP). El contexto de empresa
/// lo usa cuando no hay usuario autenticado.
/// </summary>
public sealed class ContextoTrabajo
{
    public Guid? TenantId { get; set; }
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
