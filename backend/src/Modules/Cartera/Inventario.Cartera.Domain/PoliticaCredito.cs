using Inventario.SharedKernel.Domain;

namespace Inventario.Cartera.Domain;

/// <summary>RF-CAR-21: cómo se cobra el interés del crédito.</summary>
public enum TipoInteres
{
    Ninguno,

    /// <summary>Cuota fija; el interés de cada cuota se calcula sobre el saldo de capital que se debe.</summary>
    SimpleSobreSaldo,

    /// <summary>Tasa mensual × capital financiado × meses del plazo, repartido por igual en las cuotas.</summary>
    FijoSobreTotal,
}

public enum TipoRecargoMora
{
    Ninguno,
    ValorFijo,
    PorcentajeCuota,
}

public enum PeriodicidadRecargo
{
    Unico,
    Mensual,
}

public sealed record DatosPolitica(
    bool RequiereAprobacionPrimerCredito,
    bool BloquearSiMora,
    int HorasValidezSolicitud,
    TipoInteres TipoInteres,
    decimal TasaInteresMensualPct,
    TipoRecargoMora RecargoMoraTipo,
    decimal RecargoMoraValor,
    PeriodicidadRecargo RecargoMoraPeriodicidad,
    int DiasGracia,
    bool RecordatorioWhatsappActivo,
    int DiasRecordatorioPrevio,
    bool RecordarDiaVencimiento,
    int RecordarMoraCadaDias);

/// <summary>
/// RF-CAR-21: reglas de crédito que define el Dueño (una por empresa). Se copian al crédito al
/// crearlo (RN-20): cambiarlas después no altera los créditos ya otorgados. Si la empresa nunca
/// la configuró, valen los valores por defecto: sin intereses ni recargos, con aprobación del
/// primer crédito y bloqueo por mora.
/// </summary>
public sealed class PoliticaCredito : ITenantEntity, IAuditable
{
    public Guid TenantId { get; private set; }
    public bool RequiereAprobacionPrimerCredito { get; private set; } = true;
    public bool BloquearSiMora { get; private set; } = true;
    public int HorasValidezSolicitud { get; private set; } = 24;
    public TipoInteres TipoInteres { get; private set; }
    public decimal TasaInteresMensualPct { get; private set; }
    public TipoRecargoMora RecargoMoraTipo { get; private set; }
    public decimal RecargoMoraValor { get; private set; }
    public PeriodicidadRecargo RecargoMoraPeriodicidad { get; private set; }
    public int DiasGracia { get; private set; }
    public bool RecordatorioWhatsappActivo { get; private set; }
    public int DiasRecordatorioPrevio { get; private set; } = 2;
    public bool RecordarDiaVencimiento { get; private set; } = true;
    public int RecordarMoraCadaDias { get; private set; } = 7;
    public Guid? ActualizadoPor { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    /// <summary>RF-CAR-22: la tasa efectiva anual que equivale a la tasa mensual configurada.</summary>
    public decimal TasaEfectivaAnualPct => Tasas.EfectivaAnualDeMensual(TasaInteresMensualPct);

    private PoliticaCredito() { }

    public static PoliticaCredito PorDefecto(Guid tenantId)
    {
        if (tenantId == Guid.Empty) throw new DomainException("La política de crédito debe pertenecer a una empresa.");
        return new PoliticaCredito { TenantId = tenantId };
    }

    public void Cambiar(DatosPolitica datos, Guid usuarioId, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (!Enum.IsDefined(datos.TipoInteres)) throw new DomainException("El tipo de interés no es válido.");
        if (!Enum.IsDefined(datos.RecargoMoraTipo)) throw new DomainException("El tipo de recargo por mora no es válido.");
        if (!Enum.IsDefined(datos.RecargoMoraPeriodicidad)) throw new DomainException("La periodicidad del recargo no es válida.");
        if (datos.HorasValidezSolicitud is < 1 or > 168)
            throw new DomainException("La solicitud de crédito debe vencer entre 1 y 168 horas (una semana).");
        if (datos.DiasGracia is < 0 or > 90) throw new DomainException("Los días de gracia deben estar entre 0 y 90.");
        if (datos.DiasRecordatorioPrevio is < 0 or > 15) throw new DomainException("El recordatorio previo debe ser de 0 a 15 días antes.");
        if (datos.RecordarMoraCadaDias is < 7 or > 90)
            throw new DomainException("En mora se recuerda como máximo una vez cada 7 días (Ley 2300) y como mínimo cada 90.");

        var tasa = datos.TipoInteres == TipoInteres.Ninguno ? 0 : datos.TasaInteresMensualPct;
        if (datos.TipoInteres != TipoInteres.Ninguno && tasa <= 0)
            throw new DomainException("Con interés, la tasa mensual debe ser mayor que cero.");
        if (tasa is < 0 or >= 100) throw new DomainException("La tasa mensual debe estar entre 0 y 100 %.");
        if (decimal.Round(tasa, 3) != tasa) throw new DomainException("La tasa mensual admite máximo 3 decimales.");

        var recargo = datos.RecargoMoraTipo == TipoRecargoMora.Ninguno ? 0 : datos.RecargoMoraValor;
        if (datos.RecargoMoraTipo != TipoRecargoMora.Ninguno && recargo <= 0)
            throw new DomainException("Con recargo por mora, el valor debe ser mayor que cero.");
        if (datos.RecargoMoraTipo == TipoRecargoMora.PorcentajeCuota && recargo > 100)
            throw new DomainException("El recargo no puede pasar del 100 % de la cuota.");
        if (recargo < 0 || decimal.Round(recargo, 2) != recargo)
            throw new DomainException("El valor del recargo admite máximo 2 decimales.");

        RequiereAprobacionPrimerCredito = datos.RequiereAprobacionPrimerCredito;
        BloquearSiMora = datos.BloquearSiMora;
        HorasValidezSolicitud = datos.HorasValidezSolicitud;
        TipoInteres = datos.TipoInteres;
        TasaInteresMensualPct = tasa;
        RecargoMoraTipo = datos.RecargoMoraTipo;
        RecargoMoraValor = recargo;
        RecargoMoraPeriodicidad = datos.RecargoMoraPeriodicidad;
        DiasGracia = datos.DiasGracia;
        RecordatorioWhatsappActivo = datos.RecordatorioWhatsappActivo;
        DiasRecordatorioPrevio = datos.DiasRecordatorioPrevio;
        RecordarDiaVencimiento = datos.RecordarDiaVencimiento;
        RecordarMoraCadaDias = datos.RecordarMoraCadaDias;
        ActualizadoPor = usuarioId;
        ActualizadoEn = ahora;
    }
}

/// <summary>Conversión de tasas (en porcentaje).</summary>
public static class Tasas
{
    /// <summary>(1 + i mensual)^12 − 1, con 3 decimales.</summary>
    public static decimal EfectivaAnualDeMensual(decimal mensualPct) =>
        mensualPct <= 0 ? 0 : decimal.Round((decimal)((Math.Pow(1 + (double)mensualPct / 100, 12) - 1) * 100), 3);
}
