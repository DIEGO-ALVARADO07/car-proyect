using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>
/// Le informa a PostgreSQL la empresa de la petición (app.tenant_id) y si se omite el filtro
/// (app.bypass_rls) en cada conexión que abre EF Core, y de nuevo antes de un comando si el
/// contexto cambió (por ejemplo, al elevar el acceso durante el login). Las políticas RLS leen
/// esas variables. Npgsql limpia la sesión (DISCARD ALL) al devolver la conexión al pool, así que
/// los valores nunca pasan de una petición a otra.
/// </summary>
public sealed class RlsSessionInterceptor : DbCommandInterceptor, IDbConnectionInterceptor
{
    public static readonly RlsSessionInterceptor Instance = new();

    private const string Sql =
        "SELECT set_config('app.tenant_id', @tenant, false), set_config('app.bypass_rls', @bypass, false)";

    // Último valor aplicado en cada conexión abierta (para no repetir el SET en cada comando).
    private static readonly ConditionalWeakTable<DbConnection, StrongBox<(string Tenant, string Bypass)>> Aplicado = new();

    private RlsSessionInterceptor() { }

    public void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) =>
        Aplicar(connection, eventData?.Context, forzar: true);

    public Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default) =>
        AplicarAsync(connection, eventData?.Context, forzar: true, cancellationToken);

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Aplicar(command?.Connection, eventData?.Context, forzar: false);
        return result;
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await AplicarAsync(command?.Connection, eventData?.Context, forzar: false, cancellationToken);
        return result;
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Aplicar(command?.Connection, eventData?.Context, forzar: false);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await AplicarAsync(command?.Connection, eventData?.Context, forzar: false, cancellationToken);
        return result;
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Aplicar(command?.Connection, eventData?.Context, forzar: false);
        return result;
    }

    public override async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        await AplicarAsync(command?.Connection, eventData?.Context, forzar: false, cancellationToken);
        return result;
    }

    private static (string Tenant, string Bypass) Deseado(DbContext? context) =>
        context is ModuleDbContext module
            ? (module.TenantContext.TenantId?.ToString() ?? string.Empty, module.TenantContext.OmitirFiltroEmpresa ? "on" : "off")
            : (string.Empty, "off");

    private static DbCommand? Preparar(DbConnection? connection, DbContext? context, bool forzar)
    {
        if (connection is null) return null;
        var deseado = Deseado(context);
        if (!forzar && Aplicado.TryGetValue(connection, out var actual) && actual.Value == deseado) return null;

        var command = connection.CreateCommand();
        command.CommandText = Sql;
        AgregarParametro(command, "tenant", deseado.Tenant);
        AgregarParametro(command, "bypass", deseado.Bypass);
        Aplicado.AddOrUpdate(connection, new StrongBox<(string, string)>(deseado));
        return command;
    }

    private static void Aplicar(DbConnection? connection, DbContext? context, bool forzar)
    {
        using var command = Preparar(connection, context, forzar);
        command?.ExecuteNonQuery();
    }

    private static async Task AplicarAsync(DbConnection? connection, DbContext? context, bool forzar, CancellationToken ct)
    {
        await using var command = Preparar(connection, context, forzar);
        if (command is not null) await command.ExecuteNonQueryAsync(ct);
    }

    private static void AgregarParametro(DbCommand command, string nombre, string valor)
    {
        var parametro = command.CreateParameter();
        parametro.ParameterName = nombre;
        parametro.Value = valor;
        command.Parameters.Add(parametro);
    }
}
