using Inventario.SharedKernel.Domain;

namespace Inventario.Cartera.Domain;

/// <summary>
/// RF-CAR-05. Se guardan al_dia, pagado y anulado; "vencido" se calcula con la fecha de hoy (una
/// cuota sin pagar con fecha pasada). Incobrable llega en la fase 2 (RF-CAR-13).
/// </summary>
public enum EstadoCredito
{
    AlDia,
    Vencido,
    Pagado,
    Anulado,
    Incobrable,
}

/// <summary>Se guardan pendiente, parcial y pagada; "vencida" se calcula con la fecha de hoy.</summary>
public enum EstadoCuota
{
    Pendiente,
    Parcial,
    Pagada,
    Vencida,
}

public enum EstadoAbono
{
    Registrado,
    Anulado,
}

public enum CanalGestion
{
    Llamada,
    Whatsapp,
    PresencialTienda,
    Email,
    Otro,
}

public enum ResultadoGestion
{
    Contactado,
    NoContesta,
    PromesaPago,
    PagoRealizado,
    Rechaza,
    NumeroErrado,
}

/// <summary>Datos de la venta a crédito que originan la deuda.</summary>
public sealed record OrigenCredito(
    Guid TenantId, Guid VentaId, Guid ClienteId, Guid SucursalId, Guid? SolicitudCreditoId, decimal ValorTotal,
    decimal CuotaInicial, Guid ResponsableId);

/// <summary>
/// Cuenta por cobrar creada por una venta a crédito (1 a 1 con la venta). Solo registra y hace
/// seguimiento: el software no cobra. Copia las condiciones de la política vigente (RN-20).
/// Saldo = capital financiado + intereses + recargos − abonos (RN-07).
/// </summary>
public sealed class Credito : Entity, ITenantEntity, IAuditable
{
    /// <summary>RF-AUD-01: solo los cambios de estado (no cada abono ni cada edición en revisión).</summary>
    bool IAuditable.DebeAuditar(CambioAuditado cambio, IReadOnlyCollection<string> propiedadesModificadas) =>
        cambio == CambioAuditado.Modificado && propiedadesModificadas.Contains(nameof(Estado));


    private readonly List<CuotaCredito> _cuotas = [];

    public Guid TenantId { get; private set; }
    public Guid VentaId { get; private set; }
    public Guid ClienteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid? SolicitudCreditoId { get; private set; }

    /// <summary>Total de la venta.</summary>
    public decimal ValorTotal { get; private set; }
    public decimal CuotaInicial { get; private set; }
    public TipoInteres TipoInteres { get; private set; }
    public decimal TasaInteresMensualPct { get; private set; }

    /// <summary>Tasa efectiva anual real del plan (RF-CAR-22).</summary>
    public decimal TasaEfectivaAnualPct { get; private set; }
    public TipoRecargoMora RecargoMoraTipo { get; private set; }
    public decimal RecargoMoraValor { get; private set; }
    public PeriodicidadRecargo RecargoMoraPeriodicidad { get; private set; }
    public int DiasGracia { get; private set; }
    public decimal InteresTotal { get; private set; }
    public decimal RecargosTotal { get; private set; }
    public decimal Saldo { get; private set; }
    public int NumeroCuotas { get; private set; }
    public FrecuenciaCuotas Frecuencia { get; private set; }
    public DateOnly FechaInicio { get; private set; }
    public DateOnly FechaVencimientoFinal { get; private set; }
    public EstadoCredito Estado { get; private set; }

    /// <summary>Quien hace el seguimiento del cobro (el vendedor de la venta).</summary>
    public Guid ResponsableId { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? AnuladoEn { get; private set; }

    public IReadOnlyList<CuotaCredito> Cuotas => _cuotas.AsReadOnly();

    /// <summary>Capital que se financió: total de la venta − cuota inicial.</summary>
    public decimal CapitalFinanciado => ValorTotal - CuotaInicial;

    public bool EstaActivo => Estado == EstadoCredito.AlDia;

    private Credito() { }

    public static Credito Crear(OrigenCredito origen, PoliticaCredito politica, PlanCuotas plan, FrecuenciaCuotas frecuencia,
        DateOnly fechaInicio, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(origen);
        ArgumentNullException.ThrowIfNull(politica);
        ArgumentNullException.ThrowIfNull(plan);
        if (origen.TenantId == Guid.Empty || origen.VentaId == Guid.Empty || origen.ClienteId == Guid.Empty || origen.ResponsableId == Guid.Empty)
            throw new DomainException("El crédito necesita empresa, venta, cliente y responsable.");
        if (origen.CuotaInicial < 0 || origen.CuotaInicial >= origen.ValorTotal)
            throw new DomainException("La cuota inicial debe ser menor que el total de la venta.");
        if (plan.Capital != origen.ValorTotal - origen.CuotaInicial)
            throw new DomainException("El plan de cuotas no corresponde al valor a financiar.");

        var credito = new Credito
        {
            TenantId = origen.TenantId,
            VentaId = origen.VentaId,
            ClienteId = origen.ClienteId,
            SucursalId = origen.SucursalId,
            SolicitudCreditoId = origen.SolicitudCreditoId,
            ValorTotal = origen.ValorTotal,
            CuotaInicial = origen.CuotaInicial,
            TipoInteres = politica.TipoInteres,
            TasaInteresMensualPct = politica.TasaInteresMensualPct,
            TasaEfectivaAnualPct = plan.TasaEfectivaAnualPct,
            RecargoMoraTipo = politica.RecargoMoraTipo,
            RecargoMoraValor = politica.RecargoMoraValor,
            RecargoMoraPeriodicidad = politica.RecargoMoraPeriodicidad,
            DiasGracia = politica.DiasGracia,
            InteresTotal = plan.InteresTotal,
            Saldo = plan.Total,
            NumeroCuotas = plan.Cuotas.Count,
            Frecuencia = frecuencia,
            FechaInicio = fechaInicio,
            FechaVencimientoFinal = plan.FechaVencimientoFinal,
            Estado = EstadoCredito.AlDia,
            ResponsableId = origen.ResponsableId,
            CreadoEn = ahora,
        };
        foreach (var cuota in plan.Cuotas) credito._cuotas.Add(new CuotaCredito(credito, cuota));
        return credito;
    }

    /// <summary>
    /// RN-09 / RN-21: el abono no supera el saldo y se aplica a la cuota más antigua primero (dentro
    /// de cada cuota: recargos, intereses y luego capital). Con saldo cero el crédito queda pagado.
    /// </summary>
    public void AplicarAbono(decimal valor)
    {
        if (!EstaActivo) throw new DomainException("El crédito no está activo: no recibe abonos.");
        if (valor <= 0) throw new DomainException("El abono debe ser mayor que cero.");
        if (decimal.Round(valor, 2) != valor) throw new DomainException("El abono admite máximo 2 decimales.");
        if (valor > Saldo) throw new DomainException($"El abono ({valor:N2}) supera el saldo del crédito ({Saldo:N2}).");

        var restante = valor;
        foreach (var cuota in _cuotas.OrderBy(c => c.Numero))
        {
            if (restante == 0) break;
            restante -= cuota.Aplicar(restante);
        }

        Saldo -= valor;
        if (Saldo == 0) Estado = EstadoCredito.Pagado;
    }

    /// <summary>
    /// RF-CAR-25: recargos por mora con las condiciones congeladas en el crédito. A cada cuota con saldo
    /// vencida hace más de los días de gracia le corresponde un recargo el primer día después de la
    /// gracia y, si es mensual, otro cada mes desde ese día. Solo se crean los que no existan todavía.
    /// </summary>
    /// <param name="aplicados">Recargos que ya tiene el crédito (cuota y fecha), aplicados o condonados.</param>
    public IReadOnlyList<CargoCredito> AplicarRecargosMora(DateOnly hoy, IReadOnlyCollection<(Guid CuotaId, DateOnly Fecha)> aplicados, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(aplicados);
        if (!EstaActivo || RecargoMoraTipo == TipoRecargoMora.Ninguno || RecargoMoraValor <= 0) return [];

        var nuevos = new List<CargoCredito>();
        foreach (var cuota in _cuotas.Where(c => c.Pendiente > 0).OrderBy(c => c.Numero))
        {
            var desde = cuota.FechaVencimiento.AddDays(DiasGracia + 1);
            for (var fecha = desde; fecha <= hoy; fecha = fecha.AddMonths(1))
            {
                if (!aplicados.Contains((cuota.Id, fecha)))
                {
                    var valor = RecargoMoraTipo == TipoRecargoMora.ValorFijo
                        ? RecargoMoraValor
                        : decimal.Round((cuota.ValorCapital + cuota.ValorInteres) * RecargoMoraValor / 100m, 0, MidpointRounding.AwayFromZero);
                    if (valor > 0)
                    {
                        cuota.SumarRecargo(valor);
                        RecargosTotal += valor;
                        Saldo += valor;
                        nuevos.Add(CargoCredito.RecargoMora(this, cuota, valor, fecha, ahora));
                    }
                }
                if (RecargoMoraPeriodicidad == PeriodicidadRecargo.Unico) break;
            }
        }
        return nuevos;
    }

    /// <summary>
    /// RF-CAR-26: el Dueño perdona un recargo que todavía no se ha pagado: baja de la cuota y del saldo.
    /// </summary>
    public void CondonarCargo(CargoCredito cargo, Guid usuarioId, string? motivo, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(cargo);
        if (cargo.CreditoId != Id) throw new DomainException("El cargo no es de este crédito.");
        if (Estado == EstadoCredito.Anulado) throw new DomainException("El crédito está anulado.");
        var cuota = _cuotas.FirstOrDefault(c => c.Id == cargo.CuotaId)
            ?? throw new DomainException("El cargo no tiene cuota.");
        if (cuota.Pendiente < cargo.Valor) throw new DomainException("Ese recargo ya se pagó: no se puede condonar.");

        cargo.Condonar(usuarioId, motivo, ahora);
        cuota.RestarRecargo(cargo.Valor);
        RecargosTotal -= cargo.Valor;
        Saldo -= cargo.Valor;
        if (Saldo == 0 && Estado == EstadoCredito.AlDia) Estado = EstadoCredito.Pagado;
    }

    /// <summary>
    /// RF-VEN-13: la devolución de productos baja lo que falta por pagar, empezando por la última cuota
    /// (primero su capital). Devuelve lo aplicado; si el cliente ya había pagado más que lo que queda,
    /// el resto se le reembolsa aparte. Con saldo cero el crédito queda pagado.
    /// </summary>
    public decimal DescontarDevolucion(decimal valor)
    {
        if (Estado is EstadoCredito.Anulado) throw new DomainException("El crédito está anulado.");
        if (valor <= 0) throw new DomainException("El valor de la devolución debe ser mayor que cero.");

        var restante = Math.Min(valor, Saldo);
        var aplicado = 0m;
        foreach (var cuota in _cuotas.OrderByDescending(c => c.Numero))
        {
            if (restante == 0) break;
            var descuento = cuota.Descontar(restante);
            restante -= descuento;
            aplicado += descuento;
        }
        Saldo -= aplicado;
        if (Saldo == 0 && Estado == EstadoCredito.AlDia) Estado = EstadoCredito.Pagado;
        return aplicado;
    }

    /// <summary>RN-10: un crédito con abonos no se anula (se registra una devolución).</summary>
    public void Anular(DateTimeOffset ahora)
    {
        if (Estado == EstadoCredito.Anulado) throw new DomainException("El crédito ya está anulado.");
        if (_cuotas.Any(c => c.ValorPagado > 0))
            throw new DomainException("La venta a crédito ya tiene abonos: no se puede anular, registre una devolución.");
        Estado = EstadoCredito.Anulado;
        AnuladoEn = ahora;
    }

    /// <summary>Estado a una fecha: un crédito activo con una cuota sin pagar ya vencida está vencido.</summary>
    public EstadoCredito EstadoEn(DateOnly hoy) =>
        EstaActivo && _cuotas.Any(c => c.EstaVencidaEn(hoy)) ? EstadoCredito.Vencido : Estado;
}

/// <summary>Cuota del plan. Valor = capital + interés + recargos aplicados.</summary>
public sealed class CuotaCredito : Entity, ITenantEntity
{
    public Guid TenantId { get; private set; }
    public Guid CreditoId { get; private set; }
    public int Numero { get; private set; }
    public DateOnly FechaVencimiento { get; private set; }
    public decimal ValorCapital { get; private set; }
    public decimal ValorInteres { get; private set; }
    public decimal ValorRecargos { get; private set; }
    public decimal ValorPagado { get; private set; }
    public EstadoCuota Estado { get; private set; }

    public decimal Valor => ValorCapital + ValorInteres + ValorRecargos;
    public decimal Pendiente => Valor - ValorPagado;

    private CuotaCredito() { }

    internal CuotaCredito(Credito credito, CuotaPlan cuota)
    {
        TenantId = credito.TenantId;
        CreditoId = credito.Id;
        Numero = cuota.Numero;
        FechaVencimiento = cuota.FechaVencimiento;
        ValorCapital = cuota.Capital;
        ValorInteres = cuota.Interes;
        Estado = EstadoCuota.Pendiente;
    }

    public bool EstaVencidaEn(DateOnly hoy) => Pendiente > 0 && FechaVencimiento < hoy;

    public EstadoCuota EstadoEn(DateOnly hoy) => EstaVencidaEn(hoy) ? EstadoCuota.Vencida : Estado;

    /// <summary>Baja lo pendiente de la cuota (capital, luego interés, luego recargos); devuelve cuánto bajó.</summary>
    internal decimal Descontar(decimal disponible)
    {
        var descuento = Math.Min(disponible, Pendiente);
        if (descuento <= 0) return 0;
        var restante = descuento;
        var deCapital = Math.Min(restante, ValorCapital);
        ValorCapital -= deCapital;
        restante -= deCapital;
        var deInteres = Math.Min(restante, ValorInteres);
        ValorInteres -= deInteres;
        restante -= deInteres;
        ValorRecargos -= restante;
        if (Pendiente == 0) Estado = EstadoCuota.Pagada;
        return descuento;
    }

    internal void SumarRecargo(decimal valor)
    {
        ValorRecargos += valor;
        if (Estado == EstadoCuota.Pagada) Estado = EstadoCuota.Parcial;
    }

    internal void RestarRecargo(decimal valor)
    {
        ValorRecargos -= valor;
        if (Pendiente == 0) Estado = EstadoCuota.Pagada;
    }

    /// <summary>Aplica hasta lo que falta de la cuota y devuelve cuánto tomó.</summary>
    internal decimal Aplicar(decimal disponible)
    {
        var aplicado = Math.Min(disponible, Pendiente);
        if (aplicado <= 0) return 0;
        ValorPagado += aplicado;
        Estado = Pendiente == 0 ? EstadoCuota.Pagada : EstadoCuota.Parcial;
        return aplicado;
    }
}

/// <summary>RF-CAR-07: pago registrado sobre un crédito, con número consecutivo (A-000001).</summary>
public sealed class Abono : Entity, ITenantEntity
{
    public const int MaxReferencia = 60;
    public const int MaxNotas = 200;

    public Guid TenantId { get; private set; }
    public Guid CreditoId { get; private set; }
    public Guid SucursalId { get; private set; }
    public string Numero { get; private set; } = null!;
    public DateTimeOffset Fecha { get; private set; }
    public decimal Valor { get; private set; }

    /// <summary>Saldo del crédito justo después de este abono (para el comprobante). Null en abonos antiguos.</summary>
    public decimal? SaldoDespues { get; private set; }
    public MetodoPago MetodoPago { get; private set; }
    public string? Referencia { get; private set; }
    public Guid SesionCajaId { get; private set; }
    public Guid RegistradoPor { get; private set; }
    public EstadoAbono Estado { get; private set; }
    public string? Notas { get; private set; }

    private Abono() { }

    public static Abono Registrar(
        Credito credito, string numero, decimal valor, MetodoPago metodoPago, string? referencia, Guid sesionCajaId,
        Guid sucursalId, Guid usuarioId, string? notas, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(credito);
        if (!Enum.IsDefined(metodoPago)) throw new DomainException("El método de pago no es válido.");
        if (sesionCajaId == Guid.Empty || sucursalId == Guid.Empty || usuarioId == Guid.Empty)
            throw new DomainException("El abono necesita caja, sucursal y usuario.");

        // Valida y descuenta del saldo (RN-09, RN-21).
        credito.AplicarAbono(valor);

        return new Abono
        {
            TenantId = credito.TenantId,
            CreditoId = credito.Id,
            SucursalId = sucursalId,
            Numero = Texto.Obligatorio(numero, 20, "El número del abono"),
            Fecha = ahora,
            Valor = valor,
            SaldoDespues = credito.Saldo,
            MetodoPago = metodoPago,
            Referencia = Texto.Opcional(referencia, MaxReferencia, "La referencia del pago"),
            SesionCajaId = sesionCajaId,
            RegistradoPor = usuarioId,
            Estado = EstadoAbono.Registrado,
            Notas = Texto.Opcional(notas, MaxNotas, "Las notas"),
        };
    }
}

/// <summary>RF-CAR-09: cada contacto con el cliente para cobrar (bitácora: no se edita).</summary>
public sealed class GestionCobro : Entity, ITenantEntity
{
    public const int MaxNota = 300;

    public Guid TenantId { get; private set; }
    public Guid CreditoId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public CanalGestion Canal { get; private set; }
    public ResultadoGestion Resultado { get; private set; }
    public DateOnly? FechaPromesaPago { get; private set; }
    public decimal? ValorPromesa { get; private set; }
    public string? Nota { get; private set; }

    /// <summary>true = recordatorio enviado por el sistema (fase 3), sin usuario.</summary>
    public bool Automatica { get; private set; }
    public Guid? UsuarioId { get; private set; }

    private GestionCobro() { }

    /// <summary>RF-CAR-30: gestión que deja el sistema al enviar un recordatorio por WhatsApp (sin usuario).</summary>
    public static GestionCobro RegistrarAutomatica(Credito credito, string nota, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(credito);
        return new GestionCobro
        {
            TenantId = credito.TenantId,
            CreditoId = credito.Id,
            Fecha = ahora,
            Canal = CanalGestion.Whatsapp,
            Resultado = ResultadoGestion.Contactado,
            Nota = nota.Length <= MaxNota ? nota : nota[..MaxNota],
            Automatica = true,
        };
    }

    public static GestionCobro Registrar(
        Credito credito, CanalGestion canal, ResultadoGestion resultado, DateOnly? fechaPromesa, decimal? valorPromesa,
        string? nota, Guid usuarioId, DateOnly hoy, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(credito);
        if (!Enum.IsDefined(canal)) throw new DomainException("El canal no es válido.");
        if (!Enum.IsDefined(resultado)) throw new DomainException("El resultado no es válido.");
        if (credito.Estado == EstadoCredito.Anulado) throw new DomainException("El crédito está anulado.");

        if (resultado == ResultadoGestion.PromesaPago)
        {
            if (fechaPromesa is not { } fecha || fecha < hoy)
                throw new DomainException("La promesa de pago necesita una fecha de hoy en adelante.");
            if (valorPromesa is not { } valor || valor <= 0 || decimal.Round(valor, 2) != valor)
                throw new DomainException("La promesa de pago necesita un valor mayor que cero (máximo 2 decimales).");
        }
        else
        {
            fechaPromesa = null;
            valorPromesa = null;
        }

        return new GestionCobro
        {
            TenantId = credito.TenantId,
            CreditoId = credito.Id,
            Fecha = ahora,
            Canal = canal,
            Resultado = resultado,
            FechaPromesaPago = fechaPromesa,
            ValorPromesa = valorPromesa,
            Nota = Texto.Opcional(nota, MaxNota, "La nota"),
            UsuarioId = usuarioId,
        };
    }
}
