using Microsoft.EntityFrameworkCore;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>Configuración común de PostgreSQL para el DbContext de cada módulo.</summary>
public static class NpgsqlModuleOptions
{
    public const string ConnectionStringName = "Inventario";

    /// <param name="modulo">Nombre corto del módulo; cada módulo lleva su propio historial de migraciones.</param>
    public static DbContextOptionsBuilder UseInventarioNpgsql(
        this DbContextOptionsBuilder options, string connectionString, string modulo)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        return options
            .UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable($"__ef_migraciones_{modulo}"))
            .UseSnakeCaseNamingConvention();
    }
}
