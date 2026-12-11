using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Inventario.Api.Persistencia;

/// <summary>
/// Lo usa SOLO "dotnet ef" (migraciones). Se conecta con el usuario administrador
/// (ConnectionStrings:InventarioMigraciones), dueño de las tablas; la API en ejecución usa
/// el usuario sin privilegios (ConnectionStrings:Inventario).
/// </summary>
public sealed class PlataformaDesignTimeFactory : IDesignTimeDbContextFactory<PlataformaDbContext>
{
    public PlataformaDbContext CreateDbContext(string[] args)
    {
        var config = new ConfigurationBuilder()
            .AddUserSecrets<PlataformaDesignTimeFactory>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = config.GetConnectionString(NpgsqlModuleOptions.MigrationsConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Falta la cadena de conexión '{NpgsqlModuleOptions.MigrationsConnectionStringName}' (usuario administrador).");

        var options = new DbContextOptionsBuilder<PlataformaDbContext>();
        options.UseInventarioNpgsql(connectionString, PlataformaDbContext.Modulo);

        return new PlataformaDbContext(options.Options, new TenantContextSistema());
    }
}
