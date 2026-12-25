using Npgsql;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>
/// RNF-SEG-01: la API no trabaja con un usuario privilegiado de PostgreSQL. Un superusuario, uno con
/// BYPASSRLS o el dueño de las tablas se saltaría la separación entre empresas (Row Level Security).
/// </summary>
public static class GuardiaBaseDatos
{
    /// <summary>Falla si la conexión es de un usuario con privilegios de más (o si no se puede comprobar).</summary>
    public static async Task VerificarAsync(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        await using var comando = dataSource.CreateCommand("""
            SELECT r.rolsuper OR r.rolbypassrls OR r.rolcreaterole OR r.rolcreatedb OR r.rolreplication
                OR EXISTS (SELECT 1 FROM pg_tables t WHERE t.schemaname = 'public' AND t.tableowner = current_user)
            FROM pg_roles r WHERE r.rolname = current_user
            """);
        if (await comando.ExecuteScalarAsync(ct) is not false)
        {
            throw new InvalidOperationException(
                "La API no arranca: ConnectionStrings:Inventario usa un usuario de PostgreSQL con privilegios de administrador, "
                + "que se salta la separación entre empresas. Use inventario_app (docs/manuales/05-despliegue.md, sección 3.3).");
        }
    }
}
