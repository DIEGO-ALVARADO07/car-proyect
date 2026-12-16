using Inventario.Finanzas.Domain;
using Inventario.SharedKernel.Application;

namespace Inventario.Finanzas.Application;

/// <summary>Lectura de las tablas de otros módulos que alimentan el panel (lo implementa Infrastructure).</summary>
public interface IFinanzasDbContext
{
    IQueryable<VentaFin> Ventas { get; }
    IQueryable<VentaDetalleFin> VentaDetalles { get; }
    IQueryable<GastoFin> Gastos { get; }
    IQueryable<CategoriaGastoFin> CategoriasGasto { get; }
    IQueryable<MovimientoCajaFin> MovimientosCaja { get; }
    IQueryable<SesionCajaFin> SesionesCaja { get; }
    IQueryable<AbonoFin> Abonos { get; }
    IQueryable<UsuarioFin> Usuarios { get; }
    IQueryable<EmpresaFin> Empresas { get; }
}

/// <summary>Una hoja de un libro de Excel: números y fechas se escriben como tales.</summary>
public sealed record HojaExcel(string Nombre, IReadOnlyList<string> Encabezados, IReadOnlyList<object?[]> Filas);

public interface IExcelFinanzas
{
    byte[] Libro(IReadOnlyList<HojaExcel> hojas);
}

public sealed record ArchivoFinanzasDto(byte[] Contenido, string Nombre);

public enum Periodo
{
    Dia,
    Semana,
    Mes,
    Rango,
}

/// <param name="Periodo">Día, semana (lunes a domingo) o mes que contiene <paramref name="Fecha"/>; o un rango con desde y hasta.</param>
/// <param name="Fecha">Día de referencia (por defecto hoy en la zona de la empresa).</param>
/// <param name="SucursalId">Null = toda la empresa.</param>
public sealed record PanelQuery(Periodo? Periodo, DateOnly? Fecha, DateOnly? Desde, DateOnly? Hasta, Guid? SucursalId);

/// <summary>
/// RF-FIN-01 / RN-08 / RN-15. Las ventas (contado y crédito) cuentan el día en que se hacen;
/// el flujo de efectivo cuenta solo el dinero: lo cobrado (pagos de ventas y cuotas iniciales,
/// abonos) menos lo que salió (devoluciones por anulación y gastos, de la caja o por fuera).
/// Los retiros y otros ingresos son movimientos internos de la caja y no cuentan.
/// </summary>
public sealed record ResumenFinancieroDto(
    DateOnly Desde,
    DateOnly Hasta,
    int NumeroVentas,
    decimal VentasContado,
    decimal VentasCredito,
    decimal TotalVentas,
    decimal CostoVentas,
    decimal MargenBruto,
    decimal MargenPct,
    decimal Gastos,
    decimal Utilidad,
    decimal AbonosRecibidos,
    decimal Entradas,
    decimal Salidas,
    decimal FlujoEfectivoNeto,
    int VentasAnuladas);

/// <summary>RF-FIN-03: cambio porcentual frente al periodo anterior (null si el anterior fue cero).</summary>
public sealed record VariacionDto(
    decimal? TotalVentas, decimal? MargenBruto, decimal? Gastos, decimal? Utilidad, decimal? FlujoEfectivoNeto, decimal? NumeroVentas);

public sealed record DiaFinancieroDto(
    DateOnly Fecha, int NumeroVentas, decimal TotalVentas, decimal MargenBruto, decimal Gastos, decimal Utilidad,
    decimal Entradas, decimal Salidas, decimal FlujoEfectivoNeto);

/// <param name="Cobrado">Pagos de ventas, cuotas iniciales y abonos.</param>
/// <param name="Devuelto">Dinero devuelto por anulaciones.</param>
/// <param name="Pagado">Gastos pagados con ese método (de la caja o por fuera).</param>
public sealed record MetodoPagoFinDto(string MetodoPago, decimal Cobrado, decimal Devuelto, decimal Pagado, decimal Neto);

public sealed record VendedorFinDto(Guid VendedorId, string Nombre, int NumeroVentas, decimal TotalVentas, decimal MargenBruto);

public sealed record ProductoTopDto(
    Guid ProductoId, string Referencia, string Descripcion, decimal Cantidad, decimal TotalVentas, decimal Costo, decimal MargenBruto);

public sealed record GastoCategoriaDto(Guid CategoriaGastoId, string Categoria, decimal Total);

/// <summary>RF-FIN-01 a 03: el panel del Dueño para un periodo.</summary>
public sealed record PanelFinanzasDto(
    Periodo Periodo,
    Guid? SucursalId,
    ResumenFinancieroDto Actual,
    ResumenFinancieroDto Anterior,
    VariacionDto Variacion,
    List<DiaFinancieroDto> PorDia,
    List<MetodoPagoFinDto> PorMetodoPago,
    List<VendedorFinDto> PorVendedor,
    List<ProductoTopDto> TopPorVentas,
    List<ProductoTopDto> TopPorMargen,
    List<GastoCategoriaDto> GastosPorCategoria);

public static class FinanzasErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("finanzas.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError RangoInvalido =
        AppError.Validation("finanzas.rango", "El rango debe tener la fecha inicial antes de la final y máximo 366 días.");
}
