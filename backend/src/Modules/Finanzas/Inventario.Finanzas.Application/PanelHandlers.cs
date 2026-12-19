using System.Globalization;
using Inventario.Finanzas.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Finanzas.Application;

/// <summary>
/// RF-FIN-01 a 03: panel del Dueño por día, semana, mes o rango: ventas, costo, margen, gastos,
/// utilidad, abonos y flujo de efectivo, con desglose por método de pago, vendedor, producto y
/// categoría de gasto, y la comparación con el periodo anterior. Se calcula en vivo.
/// </summary>
public sealed class PanelFinanzasHandler(IFinanzasDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<PanelFinanzasDto>> HandleAsync(PanelQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<PanelFinanzasDto>(FinanzasErrores.SinEmpresa);

        var zona = await CalculoFinanciero.ZonaAsync(db, tenantId, ct);
        var rango = Rangos.Resolver(query, FechaEmpresa.Hoy(clock.GetUtcNow(), zona));
        if (rango is null) return Result.Failure<PanelFinanzasDto>(FinanzasErrores.RangoInvalido);
        var (periodo, desde, hasta) = rango.Value;
        var (desdeAnterior, hastaAnterior) = Rangos.Anterior(periodo, desde, hasta);

        var actual = await CalculoFinanciero.CargarAsync(db, desde, hasta, query.SucursalId, zona, ct);
        var anterior = await CalculoFinanciero.CargarAsync(db, desdeAnterior, hastaAnterior, query.SucursalId, zona, ct);
        var resumen = actual.Resumen();
        var resumenAnterior = anterior.Resumen();

        return Result.Success(new PanelFinanzasDto(
            periodo, query.SucursalId, resumen, resumenAnterior, Variacion(resumen, resumenAnterior),
            actual.PorDia(), actual.PorMetodoPago(),
            await actual.PorVendedorAsync(db, ct),
            await CalculoFinanciero.TopProductosAsync(db, actual, porMargen: false, ct),
            await CalculoFinanciero.TopProductosAsync(db, actual, porMargen: true, ct),
            await actual.GastosPorCategoriaAsync(db, ct)));
    }

    private static VariacionDto Variacion(ResumenFinancieroDto a, ResumenFinancieroDto b) => new(
        Pct(a.TotalVentas, b.TotalVentas), Pct(a.MargenBruto, b.MargenBruto), Pct(a.Gastos, b.Gastos),
        Pct(a.Utilidad, b.Utilidad), Pct(a.FlujoEfectivoNeto, b.FlujoEfectivoNeto), Pct(a.NumeroVentas, b.NumeroVentas));

    private static decimal? Pct(decimal actual, decimal anterior) =>
        anterior == 0 ? null : decimal.Round((actual - anterior) / Math.Abs(anterior) * 100, 1);
}

/// <summary>
/// RF-FIN-06: el flujo de caja del periodo en Excel: resumen, día por día y cada movimiento de
/// dinero (cobros, abonos, devoluciones y gastos, de la caja o por fuera).
/// </summary>
public sealed class ExportarFlujoCajaHandler(IFinanzasDbContext db, IGeneradorExcel excel, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<ArchivoFinanzasDto>> HandleAsync(PanelQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ArchivoFinanzasDto>(FinanzasErrores.SinEmpresa);

        var zona = await CalculoFinanciero.ZonaAsync(db, tenantId, ct);
        var rango = Rangos.Resolver(query, FechaEmpresa.Hoy(clock.GetUtcNow(), zona));
        if (rango is null) return Result.Failure<ArchivoFinanzasDto>(FinanzasErrores.RangoInvalido);
        var (_, desde, hasta) = rango.Value;

        var datos = await CalculoFinanciero.CargarAsync(db, desde, hasta, query.SucursalId, zona, ct);
        var r = datos.Resumen();
        var categorias = (await datos.GastosPorCategoriaAsync(db, ct)).ToDictionary(c => c.CategoriaGastoId, c => c.Categoria);

        var resumen = new HojaExcel("Resumen", ["Concepto", "Valor"],
        [
            ["Desde", Fecha(r.Desde)], ["Hasta", Fecha(r.Hasta)],
            ["Número de ventas", r.NumeroVentas], ["Ventas de contado", r.VentasContado], ["Ventas a crédito", r.VentasCredito],
            ["Total ventas", r.TotalVentas], ["Costo de lo vendido", r.CostoVentas], ["Margen bruto", r.MargenBruto],
            ["Margen %", r.MargenPct], ["Gastos", r.Gastos], ["Utilidad", r.Utilidad], ["Abonos recibidos", r.AbonosRecibidos],
            ["Entradas de dinero", r.Entradas], ["Salidas de dinero", r.Salidas], ["Flujo de efectivo neto", r.FlujoEfectivoNeto],
            ["Ventas anuladas", r.VentasAnuladas],
        ]);
        var porDia = new HojaExcel("Por día",
            ["Fecha", "Ventas", "Total ventas", "Margen bruto", "Gastos", "Utilidad", "Entradas", "Salidas", "Flujo neto"],
            [.. datos.PorDia().Select(d => new object?[]
            {
                Fecha(d.Fecha), d.NumeroVentas, d.TotalVentas, d.MargenBruto, d.Gastos, d.Utilidad, d.Entradas, d.Salidas, d.FlujoEfectivoNeto,
            })]);
        var movimientos = new HojaExcel("Movimientos", ["Fecha", "Tipo", "Método de pago", "Descripción", "Entrada", "Salida"],
        [
            .. datos.Movimientos.Select(m => (
                Dia: FechaEmpresa.DiaDe(m.Fecha, zona), Orden: m.Fecha,
                Fila: new object?[]
                {
                    null, Tipo(m.Tipo), m.MetodoPago, m.Descripcion, m.Valor > 0 ? m.Valor : null, m.Valor < 0 ? -m.Valor : null,
                }))
            .Concat(datos.Gastos.Where(g => g.SesionCajaId is null).Select(g => (
                Dia: g.Fecha, Orden: FechaEmpresa.InicioDelDia(g.Fecha, zona),
                Fila: new object?[]
                {
                    null, $"Gasto por fuera de caja ({categorias.GetValueOrDefault(g.CategoriaGastoId, "")})", g.MetodoPago,
                    g.Descripcion, null, g.Valor,
                })))
            .OrderBy(x => x.Orden)
            .Select(x => { x.Fila[0] = Fecha(x.Dia); return x.Fila; }),
        ]);

        var nombre = string.Create(CultureInfo.InvariantCulture, $"flujo-de-caja-{desde:yyyyMMdd}-{hasta:yyyyMMdd}.xlsx");
        return Result.Success(new ArchivoFinanzasDto(excel.Libro([resumen, porDia, movimientos]), nombre));
    }

    private static string Fecha(DateOnly fecha) => fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Tipo(string tipo) => tipo switch
    {
        Textos.MovimientoVenta => "Cobro de venta",
        Textos.MovimientoAbono => "Abono a crédito",
        Textos.MovimientoAnulacion => "Devolución por anulación",
        Textos.MovimientoDevolucion => "Reembolso de devolución",
        Textos.MovimientoGasto => "Gasto desde la caja",
        _ => tipo,
    };
}

internal static class Rangos
{
    public const int MaxDias = 366;

    /// <summary>El periodo pedido; null si el rango no es válido.</summary>
    public static (Periodo Periodo, DateOnly Desde, DateOnly Hasta)? Resolver(PanelQuery q, DateOnly hoy)
    {
        if (q.Desde is { } desde && q.Hasta is { } hasta && q.Periodo is null or Periodo.Rango)
            return hasta < desde || hasta.DayNumber - desde.DayNumber >= MaxDias ? null : (Periodo.Rango, desde, hasta);

        var fecha = q.Fecha ?? hoy;
        return (q.Periodo ?? Periodo.Mes) switch
        {
            Periodo.Dia => (Periodo.Dia, fecha, fecha),
            Periodo.Semana => (Periodo.Semana, Lunes(fecha), Lunes(fecha).AddDays(6)),
            Periodo.Mes => (Periodo.Mes, new DateOnly(fecha.Year, fecha.Month, 1), new DateOnly(fecha.Year, fecha.Month, 1).AddMonths(1).AddDays(-1)),
            _ => null,
        };
    }

    /// <summary>RF-FIN-03: el día, la semana o el mes anterior; en un rango, los mismos días justo antes.</summary>
    public static (DateOnly Desde, DateOnly Hasta) Anterior(Periodo periodo, DateOnly desde, DateOnly hasta) => periodo switch
    {
        Periodo.Mes => (desde.AddMonths(-1), desde.AddDays(-1)),
        _ => (desde.AddDays(-(hasta.DayNumber - desde.DayNumber + 1)), desde.AddDays(-1)),
    };

    private static DateOnly Lunes(DateOnly fecha) => fecha.AddDays(-(((int)fecha.DayOfWeek + 6) % 7));
}

/// <summary>Los datos de un periodo, ya filtrados, y los cálculos sobre ellos.</summary>
internal sealed class CalculoFinanciero
{
    public required DateOnly Desde { get; init; }
    public required DateOnly Hasta { get; init; }
    public required string? Zona { get; init; }
    public required Guid? SucursalId { get; init; }
    public required DateTimeOffset Inicio { get; init; }
    public required DateTimeOffset Fin { get; init; }
    public required List<VentaFin> Ventas { get; init; }
    public required List<GastoFin> Gastos { get; init; }
    public required List<MovimientoCajaFin> Movimientos { get; init; }
    public required decimal Abonos { get; init; }

    /// <summary>RF-VEN-13: devoluciones del periodo (por su fecha), con el tipo y el vendedor de su venta.</summary>
    public required List<DevolucionCalculo> Devoluciones { get; init; }

    private IEnumerable<VentaFin> Registradas => Ventas.Where(v => v.Estado == Textos.VentaRegistrada);

    public static Task<string?> ZonaAsync(IFinanzasDbContext db, Guid tenantId, CancellationToken ct) =>
        db.Empresas.Where(e => e.Id == tenantId).Select(e => (string?)e.ZonaHoraria).FirstOrDefaultAsync(ct);

    public static async Task<CalculoFinanciero> CargarAsync(
        IFinanzasDbContext db, DateOnly desde, DateOnly hasta, Guid? sucursalId, string? zona, CancellationToken ct)
    {
        // PostgreSQL guarda timestamptz en UTC: el día de la empresa se traduce a instantes UTC.
        var inicio = FechaEmpresa.InicioDelDia(desde, zona).ToUniversalTime();
        var fin = FechaEmpresa.InicioDelDia(hasta.AddDays(1), zona).ToUniversalTime();

        var ventas = await db.Ventas
            .Where(v => v.Fecha >= inicio && v.Fecha < fin && (sucursalId == null || v.SucursalId == sucursalId))
            .ToListAsync(ct);
        var gastos = await db.Gastos
            .Where(g => g.Estado == Textos.GastoRegistrado && g.Fecha >= desde && g.Fecha <= hasta
                && (sucursalId == null || g.SucursalId == sucursalId))
            .ToListAsync(ct);
        string[] tipos = [Textos.MovimientoVenta, Textos.MovimientoAbono, Textos.MovimientoGasto, Textos.MovimientoAnulacion,
            Textos.MovimientoDevolucion];
        var movimientos = await db.MovimientosCaja
            .Where(m => m.Fecha >= inicio && m.Fecha < fin && tipos.Contains(m.Tipo)
                && (sucursalId == null || db.SesionesCaja.Any(s => s.Id == m.SesionCajaId && s.SucursalId == sucursalId)))
            .ToListAsync(ct);
        var abonos = await db.Abonos
            .Where(a => a.Estado == Textos.AbonoRegistrado && a.Fecha >= inicio && a.Fecha < fin
                && (sucursalId == null || a.SucursalId == sucursalId))
            .SumAsync(a => (decimal?)a.Valor, ct) ?? 0;

        var devoluciones = await db.Devoluciones
            .Where(d => d.Fecha >= inicio && d.Fecha < fin)
            .Join(db.Ventas, d => d.VentaId, v => v.Id,
                (d, v) => new DevolucionCalculo(d.Fecha, d.Total, d.CostoDevuelto, v.Tipo, v.VendedorId, v.SucursalId))
            .Where(d => sucursalId == null || d.SucursalId == sucursalId)
            .ToListAsync(ct);

        return new CalculoFinanciero
        {
            Desde = desde, Hasta = hasta, Zona = zona, SucursalId = sucursalId, Inicio = inicio, Fin = fin,
            Ventas = ventas, Gastos = gastos, Movimientos = movimientos, Abonos = abonos, Devoluciones = devoluciones,
        };
    }

    public ResumenFinancieroDto Resumen()
    {
        var registradas = Registradas.ToList();
        // Las devoluciones restan de las ventas (y del costo si la mercancía volvió al stock).
        var total = registradas.Sum(v => v.Total) - Devoluciones.Sum(d => d.Total);
        var costo = registradas.Sum(v => v.CostoTotal) - Devoluciones.Sum(d => d.CostoDevuelto);
        var margen = total - costo;
        var gastos = Gastos.Sum(g => g.Valor);
        var (entradas, salidas) = Flujo(Movimientos, Gastos);
        return new ResumenFinancieroDto(
            Desde, Hasta, registradas.Count,
            registradas.Where(v => v.Tipo == Textos.Contado).Sum(v => v.Total) - Devoluciones.Where(d => d.Tipo == Textos.Contado).Sum(d => d.Total),
            registradas.Where(v => v.Tipo == Textos.Credito).Sum(v => v.Total) - Devoluciones.Where(d => d.Tipo == Textos.Credito).Sum(d => d.Total),
            total, costo, margen, total == 0 ? 0 : decimal.Round(margen / total * 100, 2), gastos, margen - gastos, Abonos,
            entradas, salidas, entradas - salidas, Ventas.Count(v => v.Estado == Textos.VentaAnulada));
    }

    public List<DiaFinancieroDto> PorDia()
    {
        var ventas = Registradas.GroupBy(v => FechaEmpresa.DiaDe(v.Fecha, Zona)).ToDictionary(g => g.Key, g => g.ToList());
        var gastos = Gastos.GroupBy(g => g.Fecha).ToDictionary(g => g.Key, g => g.ToList());
        var movimientos = Movimientos.GroupBy(m => FechaEmpresa.DiaDe(m.Fecha, Zona)).ToDictionary(g => g.Key, g => g.ToList());
        var devoluciones = Devoluciones.GroupBy(d => FechaEmpresa.DiaDe(d.Fecha, Zona)).ToDictionary(g => g.Key, g => g.ToList());

        var dias = new List<DiaFinancieroDto>();
        for (var dia = Desde; dia <= Hasta; dia = dia.AddDays(1))
        {
            var v = ventas.GetValueOrDefault(dia) ?? [];
            var g = gastos.GetValueOrDefault(dia) ?? [];
            var (entradas, salidas) = Flujo(movimientos.GetValueOrDefault(dia) ?? [], g);
            var d = devoluciones.GetValueOrDefault(dia) ?? [];
            var margen = v.Sum(x => x.Total - x.CostoTotal) - d.Sum(x => x.Total - x.CostoDevuelto);
            var totalGastos = g.Sum(x => x.Valor);
            dias.Add(new DiaFinancieroDto(dia, v.Count, v.Sum(x => x.Total) - d.Sum(x => x.Total), margen, totalGastos, margen - totalGastos,
                entradas, salidas, entradas - salidas));
        }
        return dias;
    }

    /// <summary>RF-FIN-02: lo cobrado, devuelto y pagado con cada método de pago.</summary>
    public List<MetodoPagoFinDto> PorMetodoPago()
    {
        var metodos = Movimientos.Select(m => m.MetodoPago).Concat(Gastos.Select(g => g.MetodoPago)).Distinct();
        return [.. metodos.Select(metodo =>
        {
            var propios = Movimientos.Where(m => m.MetodoPago == metodo).ToList();
            var cobrado = propios.Where(m => m.Tipo is Textos.MovimientoVenta or Textos.MovimientoAbono).Sum(m => m.Valor);
            var devuelto = -propios.Where(m => m.Tipo is Textos.MovimientoAnulacion or Textos.MovimientoDevolucion).Sum(m => m.Valor);
            var pagado = Gastos.Where(g => g.MetodoPago == metodo).Sum(g => g.Valor);
            return new MetodoPagoFinDto(metodo, cobrado, devuelto, pagado, cobrado - devuelto - pagado);
        }).OrderByDescending(m => m.Cobrado)];
    }

    public async Task<List<VendedorFinDto>> PorVendedorAsync(IFinanzasDbContext db, CancellationToken ct)
    {
        var grupos = Registradas.GroupBy(v => v.VendedorId).ToList();
        var ids = grupos.Select(g => g.Key).ToList();
        var nombres = await db.Usuarios.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nombre, ct);
        var devueltas = Devoluciones.GroupBy(d => d.VendedorId).ToDictionary(g => g.Key, g => g.ToList());
        return [.. grupos
            .Select(g =>
            {
                var d = devueltas.GetValueOrDefault(g.Key) ?? [];
                return new VendedorFinDto(g.Key, nombres.GetValueOrDefault(g.Key, ""), g.Count(), g.Sum(v => v.Total) - d.Sum(x => x.Total),
                    g.Sum(v => v.Total - v.CostoTotal) - d.Sum(x => x.Total - x.CostoDevuelto));
            })
            .OrderByDescending(v => v.TotalVentas)];
    }

    public async Task<List<GastoCategoriaDto>> GastosPorCategoriaAsync(IFinanzasDbContext db, CancellationToken ct)
    {
        var ids = Gastos.Select(g => g.CategoriaGastoId).Distinct().ToList();
        var nombres = await db.CategoriasGasto.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nombre, ct);
        return [.. Gastos.GroupBy(g => g.CategoriaGastoId)
            .Select(g => new GastoCategoriaDto(g.Key, nombres.GetValueOrDefault(g.Key, ""), g.Sum(x => x.Valor)))
            .OrderByDescending(g => g.Total)];
    }

    /// <summary>RF-FIN-02: los 10 productos que más vendieron (en pesos) o que más margen dejaron.</summary>
    public static async Task<List<ProductoTopDto>> TopProductosAsync(IFinanzasDbContext db, CalculoFinanciero c, bool porMargen, CancellationToken ct)
    {
        var (inicio, fin, sucursalId) = (c.Inicio, c.Fin, c.SucursalId);
        var productos = db.VentaDetalles
            .Where(d => db.Ventas.Any(v => v.Id == d.VentaId && v.Estado == Textos.VentaRegistrada && v.Fecha >= inicio && v.Fecha < fin
                && (sucursalId == null || v.SucursalId == sucursalId)))
            .GroupBy(d => d.ProductoId)
            .Select(g => new
            {
                ProductoId = g.Key,
                Referencia = g.Max(d => d.Referencia),
                Descripcion = g.Max(d => d.Descripcion),
                Cantidad = g.Sum(d => d.Cantidad),
                Total = g.Sum(d => d.Subtotal),
                Costo = g.Sum(d => d.Cantidad * d.CostoUnitario),
            });
        var ordenados = porMargen
            ? productos.OrderByDescending(p => p.Total - p.Costo).ThenBy(p => p.Referencia)
            : productos.OrderByDescending(p => p.Total).ThenBy(p => p.Referencia);
        var top = await ordenados.Take(10).ToListAsync(ct);
        return [.. top.Select(p =>
        {
            var costo = decimal.Round(p.Costo, 2, MidpointRounding.AwayFromZero);
            return new ProductoTopDto(p.ProductoId, p.Referencia ?? "", p.Descripcion ?? "", p.Cantidad, p.Total, costo, p.Total - costo);
        })];
    }

    /// <summary>Entradas = cobros y abonos; salidas = devoluciones, gastos de caja y gastos pagados por fuera.</summary>
    private static (decimal Entradas, decimal Salidas) Flujo(IEnumerable<MovimientoCajaFin> movimientos, IEnumerable<GastoFin> gastos)
    {
        var lista = movimientos.ToList();
        var entradas = lista.Where(m => m.Valor > 0).Sum(m => m.Valor);
        var salidas = -lista.Where(m => m.Valor < 0).Sum(m => m.Valor) + gastos.Where(g => g.SesionCajaId is null).Sum(g => g.Valor);
        return (entradas, salidas);
    }
}

/// <summary>Una devolución con el tipo, el vendedor y la sucursal de su venta.</summary>
internal sealed record DevolucionCalculo(DateTimeOffset Fecha, decimal Total, decimal CostoDevuelto, string Tipo, Guid VendedorId, Guid SucursalId);
