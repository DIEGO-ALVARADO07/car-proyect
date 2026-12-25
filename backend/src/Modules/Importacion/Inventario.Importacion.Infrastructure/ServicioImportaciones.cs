using Inventario.Importacion.Application;
using Inventario.Importacion.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Inventario.Importacion.Infrastructure;

public sealed class OpcionesImportacion
{
    public const string Seccion = "Importacion";

    /// <summary>Cada cuánto se busca trabajo sin que nadie avise (importaciones que dejó a medias un reinicio).</summary>
    public int SegundosRevision { get; set; } = 15;

    /// <summary>Empresas que se atienden a la vez, para que una importación grande no haga esperar a las demás.</summary>
    public int EmpresasALaVez { get; set; } = 2;
}

/// <summary>Una importación confirmada que falta guardar.</summary>
public sealed record ImportacionEnCola(Guid Id, Guid TenantId, Guid UsuarioId, string? Ip);

/// <summary>Busca las importaciones confirmadas y guarda cada una en su propio alcance, a nombre de quien la confirmó.</summary>
public sealed class ProcesadorImportaciones(IServiceScopeFactory fabrica, NpgsqlDataSource origen)
{
    /// <summary>La más antigua de cada empresa: dentro de una empresa van de a una, en el orden en que se subieron.</summary>
    public async Task<List<ImportacionEnCola>> EnColaAsync(CancellationToken ct)
    {
        await using var alcance = fabrica.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<IImportacionDbContext>();
        using var sistema = alcance.ServiceProvider.GetRequiredService<ITenantContext>().ElevarAccesoSistema();
        var pendientes = await db.Importaciones.AsNoTracking()
            .Where(i => i.Estado == EstadoImportacion.Procesando).OrderBy(i => i.CreadoEn)
            .Select(i => new ImportacionEnCola(i.Id, i.TenantId, i.ConfirmadaPor ?? i.UsuarioId, i.ConfirmadaIp))
            .ToListAsync(ct);
        return [.. pendientes.DistinctBy(i => i.TenantId)];
    }

    /// <summary>
    /// Guarda la importación. Devuelve false si otra instancia de la API ya atiende a esa empresa: el
    /// turno es un bloqueo de PostgreSQL que se suelta solo si el proceso muere.
    /// </summary>
    public async Task<bool> ProcesarAsync(ImportacionEnCola importacion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(importacion);
        await using var turno = await origen.OpenConnectionAsync(ct);
        if (!await TurnoAsync(turno, "pg_try_advisory_lock", importacion.TenantId, ct)) return false;
        try
        {
            await using var alcance = fabrica.CreateAsyncScope();
            var trabajo = alcance.ServiceProvider.GetRequiredService<ContextoTrabajo>();
            trabajo.TenantId = importacion.TenantId;
            trabajo.UsuarioId = importacion.UsuarioId;
            trabajo.Ip = importacion.Ip;
            await alcance.ServiceProvider.GetRequiredService<GuardarImportacionHandler>().HandleAsync(importacion.Id, ct);
            return true;
        }
        finally
        {
            // La conexión vuelve al grupo sin cerrarse: el turno hay que soltarlo a mano. Si se cayó, ya se soltó.
            if (turno.State == System.Data.ConnectionState.Open)
                await TurnoAsync(turno, "pg_advisory_unlock", importacion.TenantId, CancellationToken.None);
        }
    }

    private static async Task<bool> TurnoAsync(NpgsqlConnection conexion, string funcion, Guid tenantId, CancellationToken ct)
    {
        await using var comando = new NpgsqlCommand($"SELECT {funcion}(hashtextextended(@clave, 0))", conexion);
        comando.Parameters.AddWithValue("clave", $"importacion:{tenantId:N}");
        return await comando.ExecuteScalarAsync(ct) is true;
    }
}

/// <summary>
/// RNF-REN-03: guarda en segundo plano las importaciones confirmadas. Empieza apenas alguien confirma
/// (<see cref="AvisoImportaciones"/>) y al arrancar retoma las que un reinicio dejó a medias.
/// </summary>
public sealed partial class ServicioImportaciones(
    ProcesadorImportaciones procesador, AvisoImportaciones aviso, IOptions<OpcionesImportacion> opciones,
    ILogger<ServicioImportaciones> log) : BackgroundService
{
    private readonly TimeSpan _revision = TimeSpan.FromSeconds(Math.Max(1, opciones.Value.SegundosRevision));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enCurso = new Dictionary<Guid, Task>(); // por empresa
        Task? espera = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var (empresa, tarea) in enCurso.ToList())
                if (tarea.IsCompleted) enCurso.Remove(empresa);

            try
            {
                foreach (var importacion in await procesador.EnColaAsync(stoppingToken))
                {
                    if (enCurso.Count >= Math.Max(1, opciones.Value.EmpresasALaVez)) break;
                    if (!enCurso.ContainsKey(importacion.TenantId))
                        enCurso[importacion.TenantId] = GuardarAsync(importacion, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // El servicio no se detiene por un error (por ejemplo, la base de datos caída un momento).
            catch (Exception ex)
#pragma warning restore CA1031
            {
                RevisionFallida(log, ex);
            }

            // Vuelve a mirar cuando alguien confirma, cuando termina una importación o al cumplirse el plazo.
            espera = espera is null or { IsCompleted: true } ? aviso.EsperarAsync(_revision, stoppingToken) : espera;
            await Task.WhenAny([espera, .. enCurso.Values]);
        }
        await Task.WhenAll(enCurso.Values);
    }

    private async Task GuardarAsync(ImportacionEnCola importacion, CancellationToken ct)
    {
        try
        {
            if (await procesador.ProcesarAsync(importacion, ct)) return;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return; // al volver a arrancar sigue donde iba
        }
#pragma warning disable CA1031 // Se reintenta: la importación sigue en la cola y continúa donde iba.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ImportacionInterrumpida(log, ex, importacion.Id);
        }

        // Falló o la atiende otra instancia: una pausa antes de volver a intentarlo.
        await Task.Delay(_revision, ct).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudieron revisar las importaciones confirmadas")]
    private static partial void RevisionFallida(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "La importación {ImportacionId} se interrumpió; se retoma en unos segundos")]
    private static partial void ImportacionInterrumpida(ILogger logger, Exception ex, Guid importacionId);
}
