using Inventario.Proveedores.Application;
using Inventario.Proveedores.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Proveedores.Infrastructure.Persistence;

/// <summary>
/// Tablas del módulo Proveedores. Sus migraciones dependen de las de Plataforma (tabla tenants
/// y funciones de RLS), así que se aplican después.
/// </summary>
public sealed class ProveedoresDbContext(DbContextOptions<ProveedoresDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), IProveedoresDbContext
{
    public const string Modulo = "proveedores";

    public DbSet<Proveedor> Proveedores => Set<Proveedor>();
}
