using Inventario.SharedKernel.Domain;

namespace Inventario.Calendario.Domain;

public enum TipoObligacion
{
    Unica,
    Recurrente,
}

/// <summary>RF-CAL-01. Semanal y quincenal cuentan días (7 y 15); las demás, meses el mismo día.</summary>
public enum FrecuenciaObligacion
{
    Semanal,
    Quincenal,
    Mensual,
    Bimestral,
    Trimestral,
    Anual,
}

/// <summary>Se guardan pendiente, pagado y omitido; "vencido" se calcula con la fecha de hoy.</summary>
public enum EstadoOcurrencia
{
    Pendiente,
    Pagado,
    Vencido,
    Omitido,
}

/// <param name="FechaInicio">Primer vencimiento (en una única, el único).</param>
/// <param name="FechaFin">Último día en que puede vencer una ocurrencia (null = sin fin).</param>
/// <param name="DiasAviso">Días antes del vencimiento para avisar (PAGO_PROXIMO, con Notificaciones).</param>
public sealed record DatosObligacion(
    string? Nombre,
    string? Descripcion,
    Guid CategoriaGastoId,
    Guid? ProveedorId,
    Guid? SucursalId,
    decimal MontoEstimado,
    TipoObligacion Tipo,
    FrecuenciaObligacion? Frecuencia,
    DateOnly FechaInicio,
    DateOnly? FechaFin,
    int DiasAviso,
    bool NotificarWhatsapp);

/// <summary>
/// RF-CAL-01: un pago que el negocio debe hacer (arriendo, servicios, nómina, factura de un
/// proveedor). Las ocurrencias se calculan con la regla; solo se guardan las que se ajustan,
/// pagan u omiten (ver <see cref="ObligacionPago"/>), así el calendario no tiene fin ni procesos
/// nocturnos.
/// </summary>
public sealed class Obligacion : Entity, ITenantEntity
{
    public const int MaxNombre = 120;
    public const int MaxDescripcion = 300;

    /// <summary>Tope de ocurrencias que se calculan en una consulta (cinco años semanales).</summary>
    public const int MaxOcurrencias = 300;

    public Guid TenantId { get; private set; }
    public Guid? SucursalId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public string? Descripcion { get; private set; }
    public Guid CategoriaGastoId { get; private set; }
    public Guid? ProveedorId { get; private set; }

    /// <summary>RF-COM-07: la factura de proveedor que la originó.</summary>
    public Guid? RecepcionId { get; private set; }
    public decimal MontoEstimado { get; private set; }
    public TipoObligacion Tipo { get; private set; }
    public FrecuenciaObligacion? Frecuencia { get; private set; }

    /// <summary>Día del mes en que vence (frecuencias por meses); en meses cortos, el último día.</summary>
    public int? DiaVencimiento { get; private set; }
    public DateOnly FechaInicio { get; private set; }
    public DateOnly? FechaFin { get; private set; }
    public int DiasAviso { get; private set; }
    public bool NotificarWhatsapp { get; private set; }
    public bool Activa { get; private set; }
    public Guid CreadoPor { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    private Obligacion() { }

    public static Obligacion Crear(Guid tenantId, DatosObligacion datos, Guid? recepcionId, Guid usuarioId, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty || usuarioId == Guid.Empty) throw new DomainException("La obligación necesita empresa y usuario.");
        var obligacion = new Obligacion
        {
            TenantId = tenantId,
            RecepcionId = recepcionId,
            Activa = true,
            CreadoPor = usuarioId,
            CreadoEn = ahora,
        };
        obligacion.Actualizar(datos, ahora);
        obligacion.ActualizadoEn = null;
        return obligacion;
    }

    /// <summary>
    /// Cambia la regla. Las ocurrencias ya pagadas, ajustadas u omitidas se conservan; las demás se
    /// recalculan con la regla nueva.
    /// </summary>
    public void Actualizar(DatosObligacion datos, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (!Enum.IsDefined(datos.Tipo)) throw new DomainException("El tipo de obligación no es válido.");
        if (datos.CategoriaGastoId == Guid.Empty) throw new DomainException("La obligación necesita una categoría de gasto.");
        if (datos.MontoEstimado <= 0 || decimal.Round(datos.MontoEstimado, 2) != datos.MontoEstimado)
            throw new DomainException("El monto estimado debe ser mayor que cero (máximo 2 decimales).");
        if (datos.DiasAviso is < 0 or > 60) throw new DomainException("El aviso debe ser de 0 a 60 días antes.");

        FrecuenciaObligacion? frecuencia = null;
        if (datos.Tipo == TipoObligacion.Recurrente)
        {
            if (datos.Frecuencia is not { } f || !Enum.IsDefined(f)) throw new DomainException("Una obligación recurrente necesita su frecuencia.");
            frecuencia = f;
        }
        if (datos.FechaFin is { } fin && fin < datos.FechaInicio) throw new DomainException("La fecha final es anterior al primer vencimiento.");

        Nombre = Texto.Obligatorio(datos.Nombre, MaxNombre, "El nombre de la obligación");
        Descripcion = Texto.Opcional(datos.Descripcion, MaxDescripcion, "La descripción");
        CategoriaGastoId = datos.CategoriaGastoId;
        ProveedorId = datos.ProveedorId;
        SucursalId = datos.SucursalId;
        MontoEstimado = datos.MontoEstimado;
        Tipo = datos.Tipo;
        Frecuencia = frecuencia;
        FechaInicio = datos.FechaInicio;
        FechaFin = datos.Tipo == TipoObligacion.Unica ? null : datos.FechaFin;
        DiaVencimiento = frecuencia is FrecuenciaObligacion.Semanal or FrecuenciaObligacion.Quincenal or null ? null : datos.FechaInicio.Day;
        DiasAviso = datos.DiasAviso;
        NotificarWhatsapp = datos.NotificarWhatsapp;
        ActualizadoEn = ahora;
    }

    public void CambiarEstado(bool activa, DateTimeOffset ahora)
    {
        Activa = activa;
        ActualizadoEn = ahora;
    }

    /// <summary>Fechas de vencimiento que da la regla entre dos días (inclusive). Inactiva = ninguna.</summary>
    public IEnumerable<DateOnly> FechasEntre(DateOnly desde, DateOnly hasta)
    {
        if (!Activa) yield break;
        var calculadas = 0;
        for (var k = 0; calculadas < MaxOcurrencias; k++)
        {
            var fecha = Fecha(k);
            if (fecha > hasta || (FechaFin is { } fin && fecha > fin)) yield break;
            if (fecha >= desde)
            {
                calculadas++;
                yield return fecha;
            }
            if (Tipo == TipoObligacion.Unica) yield break;
        }
    }

    /// <summary>¿La regla produce esa fecha? (para validar una ocurrencia que se paga o ajusta).</summary>
    public bool TieneOcurrencia(DateOnly fecha) => FechasEntre(fecha, fecha).Any();

    /// <summary>La k-ésima fecha de la regla (k = 0 es la de inicio).</summary>
    private DateOnly Fecha(int k)
    {
        if (Tipo == TipoObligacion.Unica || Frecuencia is null) return FechaInicio;
        var meses = Frecuencia switch
        {
            FrecuenciaObligacion.Semanal => 0,
            FrecuenciaObligacion.Quincenal => 0,
            FrecuenciaObligacion.Mensual => 1,
            FrecuenciaObligacion.Bimestral => 2,
            FrecuenciaObligacion.Trimestral => 3,
            _ => 12,
        };
        if (meses == 0) return FechaInicio.AddDays(k * (Frecuencia == FrecuenciaObligacion.Semanal ? 7 : 15));

        // Mismo día de cada mes; si el mes es más corto (31 en febrero), el último día del mes.
        var mes = new DateOnly(FechaInicio.Year, FechaInicio.Month, 1).AddMonths(k * meses);
        var dia = Math.Min(DiaVencimiento ?? FechaInicio.Day, DateTime.DaysInMonth(mes.Year, mes.Month));
        return new DateOnly(mes.Year, mes.Month, dia);
    }
}

/// <summary>
/// RF-CAL-03 / 04: una ocurrencia guardada porque se ajustó (monto o fecha), se pagó o se omitió.
/// Se identifica por la fecha que le dio la regla (<see cref="FechaOriginal"/>); la de vencimiento
/// puede moverse sin cambiar las demás.
/// </summary>
public sealed class ObligacionPago : Entity, ITenantEntity
{
    public Guid TenantId { get; private set; }
    public Guid ObligacionId { get; private set; }
    public DateOnly FechaOriginal { get; private set; }
    public DateOnly FechaVencimiento { get; private set; }
    public decimal Monto { get; private set; }
    public EstadoOcurrencia Estado { get; private set; }
    public DateOnly? PagadoEn { get; private set; }
    public decimal? MontoPagado { get; private set; }

    /// <summary>El gasto que se registró al pagarla (flujo de caja).</summary>
    public Guid? GastoId { get; private set; }
    public Guid? ActualizadoPor { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    private ObligacionPago() { }

    public static ObligacionPago Desde(Obligacion obligacion, DateOnly fechaOriginal)
    {
        ArgumentNullException.ThrowIfNull(obligacion);
        if (!obligacion.TieneOcurrencia(fechaOriginal))
            throw new DomainException("La obligación no tiene un vencimiento en esa fecha.");
        return new ObligacionPago
        {
            TenantId = obligacion.TenantId,
            ObligacionId = obligacion.Id,
            FechaOriginal = fechaOriginal,
            FechaVencimiento = fechaOriginal,
            Monto = obligacion.MontoEstimado,
            Estado = EstadoOcurrencia.Pendiente,
        };
    }

    public EstadoOcurrencia EstadoEn(DateOnly hoy) =>
        Estado == EstadoOcurrencia.Pendiente && FechaVencimiento < hoy ? EstadoOcurrencia.Vencido : Estado;

    /// <summary>RF-CAL-03: cambia el monto o la fecha solo de esta ocurrencia.</summary>
    public void Ajustar(decimal? monto, DateOnly? fecha, Guid usuarioId, DateTimeOffset ahora)
    {
        ValidarPendiente();
        if (monto is { } m && (m <= 0 || decimal.Round(m, 2) != m))
            throw new DomainException("El monto debe ser mayor que cero (máximo 2 decimales).");
        Monto = monto ?? Monto;
        FechaVencimiento = fecha ?? FechaVencimiento;
        Marcar(usuarioId, ahora);
    }

    /// <summary>RF-CAL-04: queda pagada con el gasto que se registró.</summary>
    public void Pagar(decimal montoPagado, DateOnly fechaPago, Guid gastoId, Guid usuarioId, DateTimeOffset ahora)
    {
        ValidarPendiente();
        if (montoPagado <= 0) throw new DomainException("El valor pagado debe ser mayor que cero.");
        Estado = EstadoOcurrencia.Pagado;
        MontoPagado = montoPagado;
        PagadoEn = fechaPago;
        GastoId = gastoId;
        Marcar(usuarioId, ahora);
    }

    /// <summary>Esta vez no se paga (ej. el arriendo de un mes que se condonó).</summary>
    public void Omitir(Guid usuarioId, DateTimeOffset ahora)
    {
        ValidarPendiente();
        Estado = EstadoOcurrencia.Omitido;
        Marcar(usuarioId, ahora);
    }

    private void ValidarPendiente()
    {
        if (Estado != EstadoOcurrencia.Pendiente) throw new DomainException("Esa ocurrencia ya está pagada u omitida.");
    }

    private void Marcar(Guid usuarioId, DateTimeOffset ahora)
    {
        ActualizadoPor = usuarioId;
        ActualizadoEn = ahora;
    }
}

/// <summary>Proveedor (módulo Proveedores), solo para mostrar su nombre.</summary>
public sealed class ProveedorRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private ProveedorRef() { }
}

/// <summary>Categoría de gasto (módulo Caja), solo para mostrar su nombre.</summary>
public sealed class CategoriaGastoRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private CategoriaGastoRef() { }
}

/// <summary>Empresa (tabla tenants): su zona horaria decide qué día es "hoy".</summary>
public sealed class EmpresaRef
{
    public Guid Id { get; private set; }
    public string ZonaHoraria { get; private set; } = null!;

    private EmpresaRef() { }
}
