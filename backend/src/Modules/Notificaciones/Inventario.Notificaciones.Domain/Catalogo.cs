using Inventario.SharedKernel.Application;

namespace Inventario.Notificaciones.Domain;

/// <summary>A quién le llega un evento por defecto.</summary>
public enum Destinatario
{
    Dueno,
    Vendedores,
    Responsable,
    Solicitante,
    Cliente,
    Todos,
}

/// <summary>
/// Evento del catálogo global (matriz 3.12.1 del SRS): destinatario y canales por defecto. La app
/// solo lo lee; cada empresa ajusta los canales con su regla (RF-NOT-04).
/// </summary>
public sealed class EventoNotificacion
{
    public string Codigo { get; private set; } = null!;
    public string Nombre { get; private set; } = null!;
    public string? Descripcion { get; private set; }
    public Destinatario DestinatarioDefecto { get; private set; }
    public bool CanalInappDefecto { get; private set; }
    public bool CanalPushDefecto { get; private set; }
    public bool CanalWhatsappDefecto { get; private set; }

    private EventoNotificacion() { }

    private EventoNotificacion(string codigo, string nombre, Destinatario destinatario, bool inapp, bool push, bool whatsapp, string? descripcion)
    {
        Codigo = codigo;
        Nombre = nombre;
        DestinatarioDefecto = destinatario;
        CanalInappDefecto = inapp;
        CanalPushDefecto = push;
        CanalWhatsappDefecto = whatsapp;
        Descripcion = descripcion;
    }

    /// <summary>WhatsApp solo para estos eventos (RF-NOT-03): cuestan y necesitan plantilla aprobada por Meta.</summary>
    public static readonly IReadOnlySet<string> ConWhatsapp = new HashSet<string>(StringComparer.Ordinal)
    {
        EventosNotificacion.PagoProximo, EventosNotificacion.PagoVencido, EventosNotificacion.DiaSinGanancia,
        EventosNotificacion.ResumenPeriodico, EventosNotificacion.RecordatorioPagoCliente,
    };

    public bool AdmiteWhatsapp => ConWhatsapp.Contains(Codigo);

    public static readonly IReadOnlyList<EventoNotificacion> Catalogo =
    [
        new(EventosNotificacion.VentaRegistrada, "Venta realizada", Destinatario.Dueno, true, true, false, "Vendedor, total y forma de pago"),
        new(EventosNotificacion.VentaAnulada, "Venta anulada o devolución", Destinatario.Dueno, true, true, false, null),
        new(EventosNotificacion.CierreCajaDiferencia, "Cierre de caja con diferencia", Destinatario.Dueno, true, true, false, null),
        new(EventosNotificacion.StockBajo, "Productos bajo stock mínimo", Destinatario.Dueno, true, true, false, "Agrupado, máximo uno cada X horas"),
        new(EventosNotificacion.ImportacionPendientes, "Productos pendientes por completar", Destinatario.Dueno, true, true, false, null),
        new(EventosNotificacion.ProductoModificado, "Cambio en un producto", Destinatario.Vendedores, true, true, false, "Precio, nombre o estado"),
        new(EventosNotificacion.CalendarioModificado, "Cambio en fecha de pago o recibo", Destinatario.Vendedores, true, true, false, null),
        new(EventosNotificacion.CreditoNuevo, "Nueva venta a crédito", Destinatario.Dueno, true, true, false, null),
        new(EventosNotificacion.CreditoPorAprobar, "Primer crédito de un cliente por aprobar", Destinatario.Dueno, true, true, false,
            "El Dueño aprueba o rechaza desde la notificación"),
        new(EventosNotificacion.CreditoSolicitudResuelta, "Solicitud de crédito aprobada o rechazada", Destinatario.Solicitante, true, true, false,
            "Le llega al vendedor que la pidió"),
        new(EventosNotificacion.RecordatorioPagoCliente, "Recordatorio informativo de pago al cliente", Destinatario.Cliente, false, false, true,
            "WhatsApp al cliente final; sin link de pago; respeta Ley 2300"),
        new(EventosNotificacion.CreditoVencido, "Crédito de cliente vencido", Destinatario.Responsable, true, true, false,
            "Para hacer seguimiento de cobro"),
        new(EventosNotificacion.PagoProximo, "Pago del negocio próximo a vencer", Destinatario.Dueno, true, true, true,
            "N días antes (días de aviso de la obligación)"),
        new(EventosNotificacion.PagoVencido, "Pago del negocio vencido", Destinatario.Dueno, true, true, true, null),
        new(EventosNotificacion.DiaSinGanancia, "Día sin ganancia", Destinatario.Dueno, true, false, true, "Utilidad <= 0 o margen bajo el umbral"),
        new(EventosNotificacion.ResumenPeriodico, "Resumen económico periódico", Destinatario.Dueno, true, false, true, "Semanal y/o mensual"),
        new(EventosNotificacion.TopeWhatsapp, "Tope mensual de WhatsApp", Destinatario.Dueno, true, true, false,
            "Al 80 % y al 100 % del tope del plan (RF-NOT-06)"),
    ];
}
