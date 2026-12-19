using Inventario.Calendario.Application;
using Inventario.Calendario.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Calendario.Infrastructure.Persistence;

/// <summary>
/// Tablas del calendario de pagos: obligaciones y sus ocurrencias guardadas. Sus migraciones van
/// después de las de Caja (gastos) y Compras (la obligación de una factura apunta a la recepción).
/// </summary>
public sealed class CalendarioDbContext(DbContextOptions<CalendarioDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), ICalendarioDbContext
{
    public const string Modulo = "calendario";

    public DbSet<Obligacion> Obligaciones => Set<Obligacion>();
    public DbSet<ObligacionPago> Ocurrencias => Set<ObligacionPago>();
    public IQueryable<ProveedorRef> Proveedores => Set<ProveedorRef>().AsNoTracking();
    public IQueryable<CategoriaGastoRef> CategoriasGasto => Set<CategoriaGastoRef>().AsNoTracking();
    public IQueryable<EmpresaRef> Empresas => Set<EmpresaRef>().AsNoTracking();

    public Task BloquearObligacionAsync(Guid obligacionId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM obligaciones WHERE id = {obligacionId} FOR UPDATE", ct);
}
