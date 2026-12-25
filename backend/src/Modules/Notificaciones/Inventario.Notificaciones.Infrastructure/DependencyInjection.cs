using Inventario.Notificaciones.Application;
using Inventario.Notificaciones.Infrastructure.Envios;
using Inventario.Notificaciones.Infrastructure.Persistence;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Notificaciones.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registra la persistencia, los enviadores (Twilio y Firebase, solo si hay credenciales) y el
    /// servicio en segundo plano que despacha los envíos y corre las tareas programadas.
    /// </summary>
    public static IServiceCollection AddNotificacionesInfrastructure(this IServiceCollection services, IConfiguration configuracion)
    {
        services.AddModuloDbContext<NotificacionesDbContext>(NotificacionesDbContext.Modulo);
        services.AddScoped<INotificacionesDbContext>(sp => sp.GetRequiredService<NotificacionesDbContext>());

        services.Configure<OpcionesTwilio>(configuracion.GetSection(OpcionesTwilio.Seccion));
        services.Configure<OpcionesFirebase>(configuracion.GetSection(OpcionesFirebase.Seccion));
        services.Configure<OpcionesTrabajos>(configuracion.GetSection(OpcionesTrabajos.Seccion));

        services.AddHttpClient<IEnviadorWhatsApp, EnviadorWhatsAppTwilio>(c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient<IEnviadorPush, EnviadorPushFcm>(c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient(nameof(CredencialFirebase), c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<CredencialFirebase>();

        services.AddScoped<ITareaMantenimiento, BorradoDeAvisos>();
        services.AddSingleton<PlanificadorTareas>();
        services.AddHostedService<ServicioNotificaciones>();
        return services;
    }
}
