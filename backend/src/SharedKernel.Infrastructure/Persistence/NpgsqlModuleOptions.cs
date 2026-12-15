using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>Configuración común de PostgreSQL para el DbContext de cada módulo.</summary>
public static class NpgsqlModuleOptions
{
    /// <summary>Conexión de la API: usuario sin privilegios (inventario_app), sujeto a RLS.</summary>
    public const string ConnectionStringName = "Inventario";

    /// <summary>Conexión para migraciones: usuario administrador (dueño de las tablas).</summary>
    public const string MigrationsConnectionStringName = "InventarioMigraciones";

    /// <param name="modulo">Nombre corto del módulo; cada módulo lleva su propio historial de migraciones.</param>
    public static DbContextOptionsBuilder UseInventarioNpgsql(
        this DbContextOptionsBuilder options, string connectionString, string modulo)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        return options
            .UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable($"__ef_migraciones_{modulo}"))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(RlsSessionInterceptor.Instance, AuditoriaInterceptor.Instance);
    }

    /// <summary>Igual, pero sobre una conexión ya creada (la conexión compartida de la petición).</summary>
    public static DbContextOptionsBuilder UseInventarioNpgsql(
        this DbContextOptionsBuilder options, DbConnection connection, string modulo)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(connection);

        return options
            .UseNpgsql(connection, npgsql =>
                npgsql.MigrationsHistoryTable($"__ef_migraciones_{modulo}"))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(RlsSessionInterceptor.Instance, AuditoriaInterceptor.Instance);
    }
}
