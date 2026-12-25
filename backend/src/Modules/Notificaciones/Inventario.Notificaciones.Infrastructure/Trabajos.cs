using Inventario.Notificaciones.Application;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Inventario.Notificaciones.Infrastructure;

public sealed class OpcionesTrabajos
{
    public const string Seccion = "Notificaciones:Trabajos";

    /// <summary>false = no corre en segundo plano (pruebas automáticas; se llama a mano).</summary>
    public bool Activo { get; set; } = true;

    public int SegundosDespacho { get; set; } = 20;

    public int MinutosTareas { get; set; } = 30;
}

/// <summary>
/// Corre cada tarea programada (<see cref="ITareaProgramada"/>) de los módulos para cada empresa
/// activa, en su propio alcance y con la empresa fijada (RLS). Si una tarea falla, las demás siguen.
/// </summary>
public sealed partial class PlanificadorTareas(IServiceScopeFactory fabrica, TimeProvider clock, ILogger<PlanificadorTareas> log)
{
    public async Task EjecutarTodasAsync(CancellationToken ct)
    {
        List<(Guid Id, string Zona)> empresas;
        await using (var alcance = fabrica.CreateAsyncScope())
        {
            var tenant = alcance.ServiceProvider.GetRequiredService<ITenantContext>();
            var db = alcance.ServiceProvider.GetRequiredService<INotificacionesDbContext>();
            using var sistema = tenant.ElevarAccesoSistema();
            empresas = [.. (await db.Empresas.Where(e => e.Estado == "activo").Select(e => new { e.Id, e.ZonaHoraria }).ToListAsync(ct))
                .Select(e => (e.Id, e.ZonaHoraria))];
        }

        foreach (var (id, zona) in empresas)
            await EjecutarEmpresaAsync(id, FechaEmpresa.Hoy(clock.GetUtcNow(), zona), ct);
    }

    /// <param name="hoy">Fecha de hoy en la empresa (las pruebas la fijan).</param>
    /// <param name="ahora">Momento de la corrida; null = la hora del servidor (las pruebas lo fijan).</param>
    public async Task EjecutarEmpresaAsync(Guid tenantId, DateOnly hoy, CancellationToken ct, DateTimeOffset? ahora = null)
    {
        List<string> nombres;
        await using (var alcance = fabrica.CreateAsyncScope())
            nombres = [.. alcance.ServiceProvider.GetServices<ITareaProgramada>().Select(t => t.Nombre)];

        foreach (var nombre in nombres)
        {
            await using var alcance = fabrica.CreateAsyncScope();
            var trabajo = alcance.ServiceProvider.GetRequiredService<ContextoTrabajo>();
            trabajo.TenantId = tenantId;
            trabajo.Ahora = ahora?.ToUniversalTime();
            var tarea = alcance.ServiceProvider.GetServices<ITareaProgramada>().First(t => t.Nombre == nombre);
            try
            {
                await tarea.EjecutarAsync(hoy, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // Una tarea que falla para una empresa no detiene las demás; queda en el registro.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                TareaFallida(log, ex, nombre, tenantId);
            }
        }
    }

    /// <summary>Corre cada <see cref="ITareaMantenimiento"/> en su propio alcance. Si una falla, las demás siguen.</summary>
    public async Task EjecutarMantenimientoAsync(CancellationToken ct)
    {
        List<string> nombres;
        await using (var alcance = fabrica.CreateAsyncScope())
            nombres = [.. alcance.ServiceProvider.GetServices<ITareaMantenimiento>().Select(t => t.Nombre)];

        foreach (var nombre in nombres)
        {
            await using var alcance = fabrica.CreateAsyncScope();
            var tarea = alcance.ServiceProvider.GetServices<ITareaMantenimiento>().First(t => t.Nombre == nombre);
            try
            {
                var borrados = await tarea.EjecutarAsync(ct);
                if (borrados > 0) RegistrosBorrados(log, nombre, borrados);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // Un mantenimiento que falla no detiene los demás; queda en el registro y se repite al otro día.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                MantenimientoFallido(log, ex, nombre);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "La tarea {Tarea} falló para la empresa {TenantId}")]
    private static partial void TareaFallida(ILogger logger, Exception ex, string tarea, Guid tenantId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Mantenimiento {Tarea}: {Borrados} registros viejos borrados")]
    private static partial void RegistrosBorrados(ILogger logger, string tarea, int borrados);

    [LoggerMessage(Level = LogLevel.Error, Message = "El mantenimiento {Tarea} falló")]
    private static partial void MantenimientoFallido(ILogger logger, Exception ex, string tarea);
}

/// <summary>
/// En segundo plano: despacha la cola de envíos cada pocos segundos, corre las tareas programadas cada
/// media hora (idempotentes: un aviso con clave no se repite) y borra los registros viejos una vez al día.
/// </summary>
public sealed partial class ServicioNotificaciones(
    IServiceScopeFactory fabrica, PlanificadorTareas planificador, IOptions<OpcionesTrabajos> opciones, TimeProvider clock,
    ILogger<ServicioNotificaciones> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = opciones.Value;
        if (!o.Activo) return;

        var ultimaTarea = DateTimeOffset.MinValue;
        var ultimoMantenimiento = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                int procesados;
                do
                {
                    await using var alcance = fabrica.CreateAsyncScope();
                    procesados = await alcance.ServiceProvider.GetRequiredService<DespachadorEnvios>()
                        .DespacharAsync(DespachadorEnvios.LotePorDefecto, stoppingToken);
                }
                while (procesados == DespachadorEnvios.LotePorDefecto && !stoppingToken.IsCancellationRequested);

                if (clock.GetUtcNow() - ultimaTarea >= TimeSpan.FromMinutes(o.MinutosTareas))
                {
                    ultimaTarea = clock.GetUtcNow();
                    await planificador.EjecutarTodasAsync(stoppingToken);
                }

                if (clock.GetUtcNow() - ultimoMantenimiento >= TimeSpan.FromDays(1))
                {
                    ultimoMantenimiento = clock.GetUtcNow();
                    await planificador.EjecutarMantenimientoAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // El servicio no se detiene por un error (por ejemplo, la base de datos caída un momento).
            catch (Exception ex)
#pragma warning restore CA1031
            {
                CicloFallido(log, ex);
            }

            await Task.Delay(TimeSpan.FromSeconds(o.SegundosDespacho), clock, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Falló un ciclo del servicio de notificaciones")]
    private static partial void CicloFallido(ILogger logger, Exception ex);
}
