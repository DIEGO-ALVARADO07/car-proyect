using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Finanzas.Application;

public static class DependencyInjection
{
    /// <summary>Registra el panel de finanzas y la exportación del flujo de caja.</summary>
    public static IServiceCollection AddFinanzasApplication(this IServiceCollection services)
    {
        services.AddScoped<PanelFinanzasHandler>();
        services.AddScoped<ExportarFlujoCajaHandler>();
        return services;
    }
}
