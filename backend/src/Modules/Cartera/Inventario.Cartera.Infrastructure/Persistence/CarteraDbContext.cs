using Inventario.Cartera.Application;
using Inventario.Cartera.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Cartera.Infrastructure.Persistence;

/// <summary>
/// Tablas del módulo Cartera: política de crédito, créditos, cuotas, abonos y gestiones de cobro.
/// Sus migraciones van después de las de Ventas (el crédito apunta a la venta y al cliente).
/// </summary>
public sealed class CarteraDbContext(DbContextOptions<CarteraDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), ICarteraDbContext
{
    public const string Modulo = "cartera";

    public DbSet<PoliticaCredito> Politicas => Set<PoliticaCredito>();
    public DbSet<Credito> Creditos => Set<Credito>();
    public DbSet<Abono> Abonos => Set<Abono>();
    public DbSet<RecordatorioCobro> Recordatorios => Set<RecordatorioCobro>();
    public DbSet<CargoCredito> Cargos => Set<CargoCredito>();
    public DbSet<GestionCobro> Gestiones => Set<GestionCobro>();
    public IQueryable<ClienteRef> Clientes => Set<ClienteRef>().AsNoTracking();
    public IQueryable<VentaRef> Ventas => Set<VentaRef>().AsNoTracking();
    public IQueryable<UsuarioRef> Usuarios => Set<UsuarioRef>().AsNoTracking();
    public IQueryable<EmpresaRef> Empresas => Set<EmpresaRef>().AsNoTracking();
    public IQueryable<TasaUsuraRef> TasasUsura => Set<TasaUsuraRef>().AsNoTracking();
    public IQueryable<FestivoRef> Festivos => Set<FestivoRef>().AsNoTracking();

    public Task BloquearCreditoAsync(Guid creditoId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM creditos WHERE id = {creditoId} FOR UPDATE", ct);

    public Task BloquearCreditoDeVentaAsync(Guid ventaId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM creditos WHERE venta_id = {ventaId} FOR UPDATE", ct);
}
