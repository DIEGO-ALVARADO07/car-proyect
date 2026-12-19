using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>
/// Una conexión por petición, compartida por el DbContext de todos los módulos. Así una
/// transacción puede abarcar tablas de varios módulos (<see cref="IUnidadDeTrabajo"/>). EF Core
/// la abre y la cierra según la necesite; el pool de Npgsql reutiliza la conexión física.
/// </summary>
public sealed class ConexionCompartida(NpgsqlDataSource dataSource) : IAsyncDisposable, IDisposable
{
    public NpgsqlConnection Conexion { get; } = dataSource.CreateConnection();

    public ValueTask DisposeAsync() => Conexion.DisposeAsync();

    public void Dispose() => Conexion.Dispose();
}

public static class Persistencia
{
    /// <summary>Registra el origen de conexiones, la conexión por petición y la unidad de trabajo.</summary>
    public static IServiceCollection AddInventarioPersistencia(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddScoped<ConexionCompartida>();
        services.AddScoped<IUnidadDeTrabajo, UnidadDeTrabajo>();
        return services;
    }

    /// <summary>Registra el DbContext de un módulo sobre la conexión compartida de la petición.</summary>
    public static IServiceCollection AddModuloDbContext<TContext>(this IServiceCollection services, string modulo)
        where TContext : ModuleDbContext
    {
        services.AddDbContext<TContext>((sp, options) =>
            options.UseInventarioNpgsql(sp.GetRequiredService<ConexionCompartida>().Conexion, modulo));
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<TContext>());
        return services;
    }
}

/// <summary>
/// Abre la transacción con el primer módulo (EF Core abre la conexión y el interceptor fija la
/// empresa para RLS) y hace que los demás módulos la usen.
/// </summary>
internal sealed class UnidadDeTrabajo(IEnumerable<ModuleDbContext> contextos) : IUnidadDeTrabajo
{
    private readonly ModuleDbContext[] _contextos = [.. contextos];
    private bool _enCurso;

    public async Task<Result<T>> EjecutarAsync<T>(Func<CancellationToken, Task<Result<T>>> trabajo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(trabajo);
        if (_enCurso || _contextos.Length == 0) return await trabajo(ct);

        await using var transaccion = await _contextos[0].Database.BeginTransactionAsync(ct);
        _enCurso = true;
        try
        {
            foreach (var contexto in _contextos.Skip(1))
                await contexto.Database.UseTransactionAsync(transaccion.GetDbTransaction(), ct);

            var resultado = await trabajo(ct);
            if (resultado.IsSuccess)
            {
                await transaccion.CommitAsync(ct);
            }
            else
            {
                await transaccion.RollbackAsync(ct);
                LimpiarSeguimiento();
            }
            return resultado;
        }
        catch
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            LimpiarSeguimiento();
            throw;
        }
        finally
        {
            _enCurso = false;
            foreach (var contexto in _contextos.Skip(1))
                await contexto.Database.UseTransactionAsync(null, CancellationToken.None);
        }
    }

    public void LimpiarSeguimiento()
    {
        foreach (var contexto in _contextos) contexto.ChangeTracker.Clear();
    }
}
