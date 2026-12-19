using Inventario.Caja.Application;
using Inventario.Caja.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Caja.Infrastructure.Persistence;

/// <summary>
/// Tablas del módulo Caja: cajas, sesiones (turnos), el libro de caja y los gastos. Sus migraciones van
/// después de las de Plataforma (tenants, sucursales, usuarios).
/// </summary>
public sealed class CajaDbContext(DbContextOptions<CajaDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), ICajaDbContext
{
    public const string Modulo = "caja";

    public DbSet<CajaRegistradora> Cajas => Set<CajaRegistradora>();
    public DbSet<SesionCaja> Sesiones => Set<SesionCaja>();
    public DbSet<MovimientoCaja> Movimientos => Set<MovimientoCaja>();
    public DbSet<CategoriaGasto> CategoriasGasto => Set<CategoriaGasto>();
    public DbSet<Gasto> Gastos => Set<Gasto>();
    public IQueryable<EmpresaRef> Empresas => Set<EmpresaRef>().AsNoTracking();
    public IQueryable<UsuarioRef> Usuarios => Set<UsuarioRef>().AsNoTracking();
    public IQueryable<SucursalRef> Sucursales => Set<SucursalRef>().AsNoTracking();
    public IQueryable<UsuarioSucursalRef> SucursalesDeUsuario => Set<UsuarioSucursalRef>().AsNoTracking();

    public Task BloquearSesionAsync(Guid sesionId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM sesiones_caja WHERE id = {sesionId} FOR UPDATE", ct);
}
