using Inventario.SharedKernel.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Notificaciones.Application;

public static class DependencyInjection
{
    /// <summary>Registra el notificador (contrato que usan los demás módulos), el despachador y la campanita.</summary>
    public static IServiceCollection AddNotificacionesApplication(this IServiceCollection services)
    {
        services.AddScoped<INotificador, Notificador>();
        services.AddScoped<DespachadorEnvios>();
        services.AddScoped<CupoWhatsApp>();
        services.AddScoped<IWhatsAppClientes, WhatsAppClientes>();
        services.AddScoped<IEstadoWhatsApp, EstadoWhatsAppAvisos>();

        services.AddScoped<ListarNotificacionesHandler>();
        services.AddScoped<ContarNoLeidasHandler>();
        services.AddScoped<MarcarLeidaHandler>();
        services.AddScoped<RegistrarDispositivoHandler>();
        services.AddScoped<QuitarDispositivoHandler>();
        services.AddScoped<ObtenerPreferenciasHandler>();
        services.AddScoped<GuardarPreferenciasHandler>();
        services.AddScoped<ListarReglasHandler>();
        services.AddScoped<GuardarReglasHandler>();
        services.AddScoped<ListarEnviosHandler>();
        services.AddScoped<UsoWhatsappHandler>();
        return services;
    }
}
