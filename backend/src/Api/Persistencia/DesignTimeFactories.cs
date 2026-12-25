using Inventario.Caja.Infrastructure.Persistence;
using Inventario.Calendario.Infrastructure.Persistence;
using Inventario.Cartera.Infrastructure.Persistence;
using Inventario.Compras.Infrastructure.Persistence;
using Inventario.Catalogo.Infrastructure.Persistence;
using Inventario.Existencias.Infrastructure.Persistence;
using Inventario.Importacion.Infrastructure.Persistence;
using Inventario.Notificaciones.Infrastructure.Persistence;
using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.Proveedores.Infrastructure.Persistence;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Inventario.Ventas.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Inventario.Api.Persistencia;

/// <summary>Conexión del administrador de la base. Solo la leen "dotnet ef" y el modo "migrar"; la API en ejecución, no.</summary>
internal static class ConexionAdministrador
{
    public static string Leer() =>
        new ConfigurationBuilder()
            .AddUserSecrets<PlataformaDesignTimeFactory>(optional: true)
            .AddEnvironmentVariables()
            .Build()
            .GetConnectionString(NpgsqlModuleOptions.MigrationsConnectionStringName)
        ?? throw new InvalidOperationException(
            $"Falta la cadena de conexión '{NpgsqlModuleOptions.MigrationsConnectionStringName}' (usuario administrador).");
}

/// <summary>
/// Lo usa SOLO "dotnet ef" (migraciones). Se conecta con el usuario administrador
/// (ConnectionStrings:InventarioMigraciones), dueño de las tablas; la API en ejecución usa
/// el usuario sin privilegios (ConnectionStrings:Inventario).
/// </summary>
public abstract class ModuloDesignTimeFactory<TContext>(string modulo) : IDesignTimeDbContextFactory<TContext>
    where TContext : DbContext
{
    public TContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TContext>();
        options.UseInventarioNpgsql(ConexionAdministrador.Leer(), modulo);
        return Crear(options.Options, new TenantContextSistema());
    }

    protected abstract TContext Crear(DbContextOptions<TContext> options, ITenantContext tenantContext);
}

public sealed class PlataformaDesignTimeFactory() : ModuloDesignTimeFactory<PlataformaDbContext>(PlataformaDbContext.Modulo)
{
    protected override PlataformaDbContext Crear(DbContextOptions<PlataformaDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class CatalogoDesignTimeFactory() : ModuloDesignTimeFactory<CatalogoDbContext>(CatalogoDbContext.Modulo)
{
    protected override CatalogoDbContext Crear(DbContextOptions<CatalogoDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class ExistenciasDesignTimeFactory() : ModuloDesignTimeFactory<ExistenciasDbContext>(ExistenciasDbContext.Modulo)
{
    protected override ExistenciasDbContext Crear(DbContextOptions<ExistenciasDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class ImportacionDesignTimeFactory() : ModuloDesignTimeFactory<ImportacionDbContext>(ImportacionDbContext.Modulo)
{
    protected override ImportacionDbContext Crear(DbContextOptions<ImportacionDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class CajaDesignTimeFactory() : ModuloDesignTimeFactory<CajaDbContext>(CajaDbContext.Modulo)
{
    protected override CajaDbContext Crear(DbContextOptions<CajaDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class VentasDesignTimeFactory() : ModuloDesignTimeFactory<VentasDbContext>(VentasDbContext.Modulo)
{
    protected override VentasDbContext Crear(DbContextOptions<VentasDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class CarteraDesignTimeFactory() : ModuloDesignTimeFactory<CarteraDbContext>(CarteraDbContext.Modulo)
{
    protected override CarteraDbContext Crear(DbContextOptions<CarteraDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class ComprasDesignTimeFactory() : ModuloDesignTimeFactory<ComprasDbContext>(ComprasDbContext.Modulo)
{
    protected override ComprasDbContext Crear(DbContextOptions<ComprasDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class CalendarioDesignTimeFactory() : ModuloDesignTimeFactory<CalendarioDbContext>(CalendarioDbContext.Modulo)
{
    protected override CalendarioDbContext Crear(DbContextOptions<CalendarioDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class ProveedoresDesignTimeFactory() : ModuloDesignTimeFactory<ProveedoresDbContext>(ProveedoresDbContext.Modulo)
{
    protected override ProveedoresDbContext Crear(DbContextOptions<ProveedoresDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}

public sealed class NotificacionesDesignTimeFactory() : ModuloDesignTimeFactory<NotificacionesDbContext>(NotificacionesDbContext.Modulo)
{
    protected override NotificacionesDbContext Crear(DbContextOptions<NotificacionesDbContext> options, ITenantContext tenantContext) =>
        new(options, tenantContext);
}
