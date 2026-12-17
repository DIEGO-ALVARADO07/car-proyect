using Inventario.SharedKernel.Domain;

namespace Inventario.Cartera.Domain;

public enum TipoRecordatorio
{
    /// <summary>N días antes del vencimiento de la cuota.</summary>
    Preventivo,
    DiaVencimiento,
    /// <summary>Cuota vencida: como máximo uno cada N días (7 por defecto).</summary>
    Mora,
}

public enum EstadoRecordatorio
{
    /// <summary>Creado y aún sin enviar (o esperando reintento).</summary>
    Programado,
    Enviado,
    Entregado,
    Leido,
    Fallido,
    Omitido,
}

/// <summary>RF-CAR-29: por qué un recordatorio no salió.</summary>
public enum MotivoOmision
{
    SinAutorizacion,
    FueraHorario,
    Festivo,
    YaContactadoSemana,
    TopeWhatsapp,
    CreditoPagado,
    /// <summary>WhatsApp sin configurar en el servidor o sin plantilla aprobada.</summary>
    SinConfigurar,
}

/// <summary>
/// RF-CAR-27 a 30, RN-22: recordatorio informativo de pago al cliente final por WhatsApp (sin links
/// ni botones de pago). Uno por crédito, tipo y día: si la tarea corre varias veces, no se repite.
/// Cuando sale, queda una gestión de cobro automática en la bitácora del crédito.
/// </summary>
public sealed class RecordatorioCobro : Entity, ITenantEntity
{
    public const int MaxIntentos = 3;
    public const int MaxMensaje = 600;
    public const int MaxError = 500;

    public Guid TenantId { get; private set; }
    public Guid CreditoId { get; private set; }
    public Guid? CuotaId { get; private set; }
    public Guid ClienteId { get; private set; }
    public TipoRecordatorio Tipo { get; private set; }

    /// <summary>Día (en la empresa) al que corresponde: evita repetirlo.</summary>
    public DateOnly Fecha { get; private set; }

    /// <summary>Celular en E.164; null si el cliente no tiene WhatsApp.</summary>
    public string? Destino { get; private set; }
    public string Mensaje { get; private set; } = null!;
    public EstadoRecordatorio Estado { get; private set; }
    public MotivoOmision? MotivoOmision { get; private set; }
    public int Intentos { get; private set; }
    public string? Error { get; private set; }
    public string? ProveedorMensajeId { get; private set; }
    public decimal? CostoUsd { get; private set; }
    public DateTimeOffset? EnviadoEn { get; private set; }
    public Guid? GestionCobroId { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    private RecordatorioCobro() { }

    public static RecordatorioCobro Crear(
        Credito credito, CuotaCredito? cuota, TipoRecordatorio tipo, DateOnly fecha, string? destino, string mensaje, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(credito);
        return new RecordatorioCobro
        {
            TenantId = credito.TenantId,
            CreditoId = credito.Id,
            CuotaId = cuota?.Id,
            ClienteId = credito.ClienteId,
            Tipo = tipo,
            Fecha = fecha,
            Destino = destino,
            Mensaje = Texto.Obligatorio(mensaje, MaxMensaje, "El mensaje"),
            Estado = EstadoRecordatorio.Programado,
            CreadoEn = ahora,
        };
    }

    public bool PuedeEnviarse => Estado == EstadoRecordatorio.Programado && Destino is not null && Intentos < MaxIntentos;

    public void Omitir(MotivoOmision motivo, string? detalle, DateTimeOffset ahora)
    {
        Estado = EstadoRecordatorio.Omitido;
        MotivoOmision = motivo;
        Error = Recortar(detalle);
        ActualizadoEn = ahora;
    }

    public void Enviado(string? proveedorMensajeId, decimal? costoUsd, Guid gestionCobroId, DateTimeOffset ahora)
    {
        Intentos++;
        Estado = EstadoRecordatorio.Enviado;
        ProveedorMensajeId = proveedorMensajeId;
        CostoUsd = costoUsd;
        GestionCobroId = gestionCobroId;
        Error = null;
        EnviadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Temporal: sigue programado y se reintenta en la próxima corrida (máx. 3 intentos); definitiva: fallido.</summary>
    public void Fallo(string? error, bool reintentar, DateTimeOffset ahora)
    {
        Intentos++;
        Error = Recortar(error ?? "Error desconocido.");
        ActualizadoEn = ahora;
        if (!reintentar || Intentos >= MaxIntentos) Estado = EstadoRecordatorio.Fallido;
    }

    /// <summary>Estado que informa Twilio: solo avanza (enviado → entregado → leído) o queda fallido.</summary>
    public void ActualizarEntrega(EstadoRecordatorio estado, string? error, DateTimeOffset ahora)
    {
        if (Estado is EstadoRecordatorio.Programado or EstadoRecordatorio.Omitido) return;
        if (estado == EstadoRecordatorio.Fallido)
        {
            if (Estado == EstadoRecordatorio.Leido) return;
            Estado = EstadoRecordatorio.Fallido;
            Error = Recortar(error ?? "WhatsApp no pudo entregar el mensaje.");
        }
        else if (estado > Estado && estado is EstadoRecordatorio.Entregado or EstadoRecordatorio.Leido)
        {
            Estado = estado;
        }
        ActualizadoEn = ahora;
    }

    private static string? Recortar(string? texto) => texto is null || texto.Length <= MaxError ? texto : texto[..MaxError];
}
