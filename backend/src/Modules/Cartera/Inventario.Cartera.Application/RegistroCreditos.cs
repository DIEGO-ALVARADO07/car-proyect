using Inventario.Cartera.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Cartera.Application;

/// <summary>Implementación del contrato que usa Ventas (ver <see cref="IRegistroCreditos"/>).</summary>
internal sealed class RegistroCreditos(ICarteraDbContext db, ITenantContext tenant, TimeProvider clock) : IRegistroCreditos
{
    private CondicionesVigentes? _vigentes;

    /// <summary>
    /// La fecha de hoy, la política y la usura. Una venta a crédito las necesita al simular el plan y otra
    /// vez al crearlo: se leen una sola vez por petición (el servicio vive lo que dura la petición).
    /// </summary>
    private async Task<CondicionesVigentes> VigentesAsync(CancellationToken ct)
    {
        if (_vigentes is not null) return _vigentes;
        var hoy = await ContextoCartera.HoyAsync(db, tenant, clock, ct);
        return _vigentes = new CondicionesVigentes(
            hoy, await ContextoCartera.PoliticaAsync(db, tenant, ct), await ContextoCartera.UsuraVigenteAsync(db, hoy, ct));
    }

    private sealed record CondicionesVigentes(DateOnly Hoy, PoliticaCredito Politica, decimal? Usura);

    public async Task<CondicionesCreditoDto> CondicionesAsync(CancellationToken ct)
    {
        var (_, politica, _) = await VigentesAsync(ct);
        return new CondicionesCreditoDto(politica.RequiereAprobacionPrimerCredito, politica.BloquearSiMora, politica.HorasValidezSolicitud);
    }

    public async Task<EstadoCarteraClienteDto> EstadoClienteAsync(Guid clienteId, CancellationToken ct)
    {
        var hoy = await ContextoCartera.HoyAsync(db, tenant, clock, ct);
        var activos = db.Creditos.AsNoTracking().Where(c => c.ClienteId == clienteId && c.Estado == EstadoCredito.AlDia);
        var saldo = await activos.SumAsync(c => c.Saldo, ct);
        var vencidas = await activos.AnyAsync(c => c.Cuotas.Any(k => k.Estado != EstadoCuota.Pagada && k.FechaVencimiento < hoy), ct);
        return new EstadoCarteraClienteDto(saldo, vencidas);
    }

    public async Task<Result<PlanCreditoDto>> SimularAsync(PlanCreditoSolicitud solicitud, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        var (hoy, politica, usura) = await VigentesAsync(ct);

        var plan = Planificar(politica, usura, solicitud, hoy);
        return plan.IsSuccess
            ? Result.Success(Dto(politica, plan.Value, usura, hoy, solicitud.Frecuencia))
            : Result.Failure<PlanCreditoDto>(plan.Error!);
    }

    public async Task<Result<Guid>> CrearAsync(NuevoCredito nuevo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(nuevo);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<Guid>(CarteraErrores.SinEmpresa);

        var (hoy, politica, usura) = await VigentesAsync(ct);
        var solicitud = new PlanCreditoSolicitud(
            nuevo.ValorTotal - nuevo.CuotaInicial, nuevo.NumeroCuotas, nuevo.Frecuencia, nuevo.FechaPrimerVencimiento);

        var plan = Planificar(politica, usura, solicitud, hoy);
        if (!plan.IsSuccess) return Result.Failure<Guid>(plan.Error!);

        Credito credito;
        try
        {
            credito = Credito.Crear(
                new OrigenCredito(tenantId, nuevo.VentaId, nuevo.ClienteId, nuevo.SucursalId, nuevo.SolicitudCreditoId,
                    nuevo.ValorTotal, nuevo.CuotaInicial, nuevo.ResponsableId),
                politica, plan.Value, nuevo.Frecuencia, hoy, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Result.Failure<Guid>(CarteraErrores.Datos(ex));
        }

        db.Creditos.Add(credito);
        await db.SaveChangesAsync(ct);
        return Result.Success(credito.Id);
    }

    public async Task<Result> AnularDeVentaAsync(Guid ventaId, CancellationToken ct)
    {
        await db.BloquearCreditoDeVentaAsync(ventaId, ct);
        var credito = await db.Creditos.Include(c => c.Cuotas).FirstOrDefaultAsync(c => c.VentaId == ventaId, ct);
        if (credito is null) return Result.Failure(CarteraErrores.CreditoNoEncontrado);
        if (credito.Cuotas.Any(c => c.ValorPagado > 0)) return Result.Failure(CarteraErrores.ConAbonos);

        try { credito.Anular(clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure(CarteraErrores.Datos(ex)); }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<decimal>> DescontarDevolucionAsync(Guid ventaId, decimal valor, CancellationToken ct)
    {
        await db.BloquearCreditoDeVentaAsync(ventaId, ct);
        var credito = await db.Creditos.Include(c => c.Cuotas).FirstOrDefaultAsync(c => c.VentaId == ventaId, ct);
        if (credito is null) return Result.Failure<decimal>(CarteraErrores.CreditoNoEncontrado);

        decimal aplicado;
        try { aplicado = credito.DescontarDevolucion(valor); }
        catch (DomainException ex) { return Result.Failure<decimal>(CarteraErrores.Datos(ex)); }

        await db.SaveChangesAsync(ct);
        return Result.Success(aplicado);
    }

    /// <summary>Arma el plan y valida la usura con la tasa REAL del plan (RN-19).</summary>
    private static Result<PlanCuotas> Planificar(PoliticaCredito politica, decimal? usura, PlanCreditoSolicitud s, DateOnly hoy)
    {
        PlanCuotas plan;
        try
        {
            plan = CalculadoraPlan.Calcular(
                s.Capital, politica.TipoInteres, politica.TasaInteresMensualPct, s.NumeroCuotas, s.Frecuencia, hoy, s.FechaPrimerVencimiento);
        }
        catch (DomainException ex)
        {
            return Result.Failure<PlanCuotas>(CarteraErrores.Datos(ex));
        }

        if (plan.InteresTotal > 0)
        {
            if (usura is not { } tope) return Result.Failure<PlanCuotas>(CarteraErrores.SinUsura);
            if (plan.TasaEfectivaAnualPct > tope) return Result.Failure<PlanCuotas>(CarteraErrores.UsuraExcedida(plan.TasaEfectivaAnualPct, tope));
        }
        return Result.Success(plan);
    }

    private static PlanCreditoDto Dto(PoliticaCredito politica, PlanCuotas plan, decimal? usura, DateOnly hoy, FrecuenciaCuotas frecuencia) =>
        new(politica.TipoInteres, politica.TasaInteresMensualPct, plan.Capital, plan.InteresTotal, plan.Total,
            plan.TasaEfectivaAnualPct, usura, hoy, frecuencia,
            [.. plan.Cuotas.Select(c => new CuotaPlanDto(c.Numero, c.FechaVencimiento, c.Capital, c.Interes, c.Valor))]);
}

/// <summary>Datos de contexto que usan varios casos de uso de la cartera.</summary>
internal static class ContextoCartera
{
    /// <summary>Fecha de hoy en la zona horaria de la empresa.</summary>
    public static async Task<DateOnly> HoyAsync(ICarteraDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct)
    {
        var zona = tenant.TenantId is { } tenantId
            ? await db.Empresas.Where(e => e.Id == tenantId).Select(e => e.ZonaHoraria).FirstOrDefaultAsync(ct)
            : null;
        return FechaEmpresa.Hoy(clock.GetUtcNow(), zona);
    }

    /// <summary>Festivo cargado por el Super Admin; si el año no tiene ninguno cargado, los calculados (Ley Emiliani).</summary>
    public static async Task<bool> EsFestivoAsync(ICarteraDbContext db, DateOnly dia, CancellationToken ct)
    {
        var desde = new DateOnly(dia.Year, 1, 1);
        var hasta = new DateOnly(dia.Year, 12, 31);
        var cargados = await db.Festivos
            .Where(f => f.Pais == FestivosColombia.Pais && f.Fecha >= desde && f.Fecha <= hasta).Select(f => f.Fecha).ToListAsync(ct);
        return cargados.Count > 0 ? cargados.Contains(dia) : FestivosColombia.Del(dia.Year).Any(f => f.Fecha == dia);
    }

    /// <summary>La política de la empresa o, si nunca se configuró, la de por defecto.</summary>
    public static async Task<PoliticaCredito> PoliticaAsync(ICarteraDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("La cartera requiere una empresa.");
        return await db.Politicas.AsNoTracking().FirstOrDefaultAsync(p => p.TenantId == tenantId, ct)
            ?? PoliticaCredito.PorDefecto(tenantId);
    }

    /// <summary>RF-CAR-22: la tasa de usura (efectiva anual) que rige hoy, o null si no hay una cargada.</summary>
    public static Task<decimal?> UsuraVigenteAsync(ICarteraDbContext db, DateOnly hoy, CancellationToken ct) =>
        db.TasasUsura
            .Where(t => t.Modalidad == "consumo_ordinario" && t.VigenciaDesde <= hoy && t.VigenciaHasta >= hoy)
            .OrderByDescending(t => t.VigenciaDesde)
            .Select(t => (decimal?)t.TasaEfectivaAnualPct)
            .FirstOrDefaultAsync(ct);
}
