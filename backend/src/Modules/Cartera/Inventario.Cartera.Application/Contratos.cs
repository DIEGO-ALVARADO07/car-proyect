using Inventario.Cartera.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Cartera.Application;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface ICarteraDbContext
{
    DbSet<PoliticaCredito> Politicas { get; }
    DbSet<Credito> Creditos { get; }
    DbSet<Abono> Abonos { get; }
    DbSet<GestionCobro> Gestiones { get; }
    DbSet<RecordatorioCobro> Recordatorios { get; }
    DbSet<CargoCredito> Cargos { get; }

    IQueryable<ClienteRef> Clientes { get; }
    IQueryable<VentaRef> Ventas { get; }
    IQueryable<UsuarioRef> Usuarios { get; }
    IQueryable<EmpresaRef> Empresas { get; }
    IQueryable<TasaUsuraRef> TasasUsura { get; }
    IQueryable<FestivoRef> Festivos { get; }

    /// <summary>Bloquea la fila del crédito hasta el final de la transacción (abonos y anulación).</summary>
    Task BloquearCreditoAsync(Guid creditoId, CancellationToken ct);

    /// <summary>Bloquea el crédito de una venta (si lo tiene) hasta el final de la transacción.</summary>
    Task BloquearCreditoDeVentaAsync(Guid ventaId, CancellationToken ct);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

// ---------- Contrato público para Ventas ----------

/// <summary>Reglas de la política que la venta necesita para decidir si pide aprobación.</summary>
public sealed record CondicionesCreditoDto(bool RequiereAprobacionPrimerCredito, bool BloquearSiMora, int HorasValidezSolicitud);

/// <summary>Lo que el cliente debe hoy y si tiene cuotas vencidas (RF-CAR-04 y 18).</summary>
public sealed record EstadoCarteraClienteDto(decimal SaldoPendiente, bool TieneCuotasVencidas);

public sealed record PlanCreditoSolicitud(decimal Capital, int NumeroCuotas, FrecuenciaCuotas Frecuencia, DateOnly FechaPrimerVencimiento);

public sealed record CuotaPlanDto(int Numero, DateOnly FechaVencimiento, decimal Capital, decimal Interes, decimal Valor);

/// <summary>RF-CAR-03 / 24: el plan con capital e interés por cuota, antes de confirmar.</summary>
/// <param name="TasaUsuraPct">Tope legal vigente hoy (null si no hay una cargada).</param>
public sealed record PlanCreditoDto(
    TipoInteres TipoInteres,
    decimal TasaInteresMensualPct,
    decimal Capital,
    decimal InteresTotal,
    decimal Total,
    decimal TasaEfectivaAnualPct,
    decimal? TasaUsuraPct,
    DateOnly FechaInicio,
    FrecuenciaCuotas Frecuencia,
    List<CuotaPlanDto> Cuotas);

public sealed record NuevoCredito(
    Guid VentaId,
    Guid ClienteId,
    Guid SucursalId,
    Guid? SolicitudCreditoId,
    decimal ValorTotal,
    decimal CuotaInicial,
    int NumeroCuotas,
    FrecuenciaCuotas Frecuencia,
    DateOnly FechaPrimerVencimiento,
    Guid ResponsableId);

/// <summary>
/// Lo que Ventas usa para vender a crédito: consulta la política y la situación del cliente, arma
/// el plan y crea o anula el crédito. Crear y anular deben llamarse dentro de la transacción de la
/// venta (<see cref="IUnidadDeTrabajo"/>).
/// </summary>
public interface IRegistroCreditos
{
    Task<CondicionesCreditoDto> CondicionesAsync(CancellationToken ct);

    Task<EstadoCarteraClienteDto> EstadoClienteAsync(Guid clienteId, CancellationToken ct);

    /// <summary>Plan con la política vigente; falla si la tasa real supera la usura (RN-19).</summary>
    Task<Result<PlanCreditoDto>> SimularAsync(PlanCreditoSolicitud solicitud, CancellationToken ct);

    /// <summary>Crea el crédito y sus cuotas copiando la política vigente (RN-20). Devuelve su Id.</summary>
    Task<Result<Guid>> CrearAsync(NuevoCredito credito, CancellationToken ct);

    /// <summary>RN-10: anula el crédito de la venta; falla si ya tiene abonos.</summary>
    Task<Result> AnularDeVentaAsync(Guid ventaId, CancellationToken ct);

    /// <summary>
    /// RF-VEN-13: una devolución de una venta a crédito baja el saldo (desde la última cuota). Devuelve
    /// cuánto se aplicó: lo que exceda el saldo se le reembolsa al cliente por la caja.
    /// </summary>
    Task<Result<decimal>> DescontarDevolucionAsync(Guid ventaId, decimal valor, CancellationToken ct);
}

// ---------- DTOs ----------

/// <param name="TasaEfectivaAnualPct">Equivalente efectivo anual de la tasa mensual (RF-CAR-22).</param>
/// <param name="Advertencia">RN-19: los recargos por mora también pueden contar como interés para la usura.</param>
public sealed record PoliticaCreditoDto(
    bool RequiereAprobacionPrimerCredito,
    bool BloquearSiMora,
    int HorasValidezSolicitud,
    TipoInteres TipoInteres,
    decimal TasaInteresMensualPct,
    decimal TasaEfectivaAnualPct,
    decimal? TasaUsuraVigentePct,
    TipoRecargoMora RecargoMoraTipo,
    decimal RecargoMoraValor,
    PeriodicidadRecargo RecargoMoraPeriodicidad,
    int DiasGracia,
    bool RecordatorioWhatsappActivo,
    int DiasRecordatorioPrevio,
    bool RecordarDiaVencimiento,
    int RecordarMoraCadaDias,
    string? Advertencia,
    DateTimeOffset? ActualizadoEn);

public sealed record ClienteCarteraDto(
    Guid Id,
    string TipoDocumento,
    string NumeroDocumento,
    string Nombre,
    string? Telefono,
    string? Whatsapp,
    bool AutorizaWhatsapp,
    bool AutorizaLlamada,
    bool AutorizaEmail,
    bool CreditoHabilitado,
    decimal CupoCredito);

public sealed record CuotaDto(
    int Numero,
    DateOnly FechaVencimiento,
    decimal Capital,
    decimal Interes,
    decimal Recargos,
    decimal Valor,
    decimal Pagado,
    decimal Pendiente,
    EstadoCuota Estado);

public sealed record AbonoDto(
    Guid Id,
    string Numero,
    DateTimeOffset Fecha,
    decimal Valor,
    MetodoPago MetodoPago,
    string? Referencia,
    Guid SesionCajaId,
    Guid RegistradoPor,
    string RegistradoPorNombre,
    EstadoAbono Estado,
    string? Notas);

public sealed record GestionDto(
    Guid Id,
    DateTimeOffset Fecha,
    CanalGestion Canal,
    ResultadoGestion Resultado,
    DateOnly? FechaPromesaPago,
    decimal? ValorPromesa,
    string? Nota,
    bool Automatica,
    Guid? UsuarioId,
    string? UsuarioNombre,
    IReadOnlyList<string>? Advertencias = null);

/// <summary>RF-CAR-06: el crédito con su plan, abonos y gestiones.</summary>
public sealed record CreditoDto(
    Guid Id,
    Guid VentaId,
    string VentaNumero,
    ClienteCarteraDto Cliente,
    Guid SucursalId,
    Guid ResponsableId,
    string ResponsableNombre,
    decimal ValorTotal,
    decimal CuotaInicial,
    decimal CapitalFinanciado,
    decimal InteresTotal,
    decimal RecargosTotal,
    decimal Saldo,
    TipoInteres TipoInteres,
    decimal TasaInteresMensualPct,
    decimal TasaEfectivaAnualPct,
    TipoRecargoMora RecargoMoraTipo,
    decimal RecargoMoraValor,
    PeriodicidadRecargo RecargoMoraPeriodicidad,
    int DiasGracia,
    int NumeroCuotas,
    FrecuenciaCuotas Frecuencia,
    DateOnly FechaInicio,
    DateOnly FechaVencimientoFinal,
    EstadoCredito Estado,
    int DiasMora,
    DateTimeOffset CreadoEn,
    DateTimeOffset? AnuladoEn,
    List<CuotaDto> Cuotas,
    List<AbonoDto> Abonos,
    List<GestionDto> Gestiones)
{
    /// <summary>Recargos por mora, aplicados y condonados (RF-CAR-25). Solo en el detalle del crédito.</summary>
    public List<CargoDto>? Cargos { get; init; }

    /// <summary>Recordatorios enviados u omitidos, con el motivo (RF-CAR-29). Solo en el detalle del crédito.</summary>
    public List<RecordatorioDto>? Recordatorios { get; init; }
}

/// <summary>RF-CAR-05: una fila de la lista de cartera.</summary>
public sealed record CreditoResumenDto(
    Guid Id,
    Guid VentaId,
    string VentaNumero,
    Guid ClienteId,
    string ClienteNombre,
    string ClienteDocumento,
    Guid ResponsableId,
    string ResponsableNombre,
    decimal ValorTotal,
    decimal Saldo,
    DateOnly? ProximaCuotaFecha,
    decimal? ProximaCuotaValor,
    int DiasMora,
    EstadoCredito Estado,
    DateTimeOffset CreadoEn);

/// <summary>RF-CAR-06: ficha del cliente con todos sus créditos.</summary>
/// <param name="CupoDisponible">Null si el cliente no tiene cupo configurado (sin tope).</param>
public sealed record FichaClienteDto(
    ClienteCarteraDto Cliente,
    decimal SaldoTotal,
    int CreditosActivos,
    decimal? CupoDisponible,
    List<CreditoDto> Creditos);

/// <summary>Errores del módulo.</summary>
public static class CarteraErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("cartera.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError SinUsuario =
        AppError.Unauthorized("cartera.sin_usuario", "No se pudo identificar al usuario de la sesión.");

    public static readonly AppError CreditoNoEncontrado =
        AppError.NotFound("credito.no_encontrado", "El crédito no existe.");

    public static readonly AppError ClienteNoEncontrado =
        AppError.NotFound("cliente.no_encontrado", "El cliente no existe.");

    public static readonly AppError NoActivo =
        AppError.Conflict("credito.no_activo", "El crédito ya está pagado o anulado.");

    /// <summary>RN-10.</summary>
    public static readonly AppError ConAbonos =
        AppError.Conflict("credito.con_abonos",
            "La venta a crédito ya tiene abonos: no se puede anular. Registre una devolución.");

    public static readonly AppError SinUsura =
        AppError.Conflict("credito.sin_tasa_usura",
            "No hay una tasa de usura vigente cargada para hoy: el Super Admin debe registrarla antes de cobrar intereses.");

    /// <summary>RN-19 / RF-CAR-22.</summary>
    public static AppError UsuraExcedida(decimal tasa, decimal usura) =>
        AppError.Conflict("credito.usura",
            $"La tasa efectiva anual ({tasa:0.###} %) supera la tasa de usura vigente ({usura:0.###} %).");

    /// <summary>RN-09.</summary>
    public static AppError AbonoExcedeSaldo(decimal saldo) =>
        AppError.Conflict("abono.excede_saldo", $"El abono supera el saldo del crédito ({saldo:N2}).");

    public static AppError Datos(Exception ex) => AppError.Validation("credito.datos", ex.Message);

    public static AppError DatosPolitica(Exception ex) => AppError.Validation("politica.datos", ex.Message);
}
