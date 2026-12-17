using Inventario.Finanzas.Application;
using Inventario.Finanzas.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Finanzas.Infrastructure.Persistence;

/// <summary>
/// Finanzas no tiene tablas propias ni migraciones: lee (solo lectura) ventas, gastos, abonos y el
/// libro de caja de los demás módulos para calcular el panel en vivo.
/// </summary>
public sealed class FinanzasDbContext(DbContextOptions<FinanzasDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), IFinanzasDbContext
{
    public const string Modulo = "finanzas";

    public IQueryable<VentaFin> Ventas => Set<VentaFin>().AsNoTracking();
    public IQueryable<VentaDetalleFin> VentaDetalles => Set<VentaDetalleFin>().AsNoTracking();
    public IQueryable<DevolucionFin> Devoluciones => Set<DevolucionFin>().AsNoTracking();
    public IQueryable<GastoFin> Gastos => Set<GastoFin>().AsNoTracking();
    public IQueryable<CategoriaGastoFin> CategoriasGasto => Set<CategoriaGastoFin>().AsNoTracking();
    public IQueryable<MovimientoCajaFin> MovimientosCaja => Set<MovimientoCajaFin>().AsNoTracking();
    public IQueryable<SesionCajaFin> SesionesCaja => Set<SesionCajaFin>().AsNoTracking();
    public IQueryable<AbonoFin> Abonos => Set<AbonoFin>().AsNoTracking();
    public IQueryable<UsuarioFin> Usuarios => Set<UsuarioFin>().AsNoTracking();
    public IQueryable<EmpresaFin> Empresas => Set<EmpresaFin>().AsNoTracking();
}
