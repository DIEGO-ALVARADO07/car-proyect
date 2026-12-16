using Inventario.SharedKernel.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Finanzas.Application;

public static class DependencyInjection
{
    /// <summary>Registra el panel de finanzas y la exportación del flujo de caja.</summary>
    public static IServiceCollection AddFinanzasApplication(this IServiceCollection services)
    {
        services.AddScoped<PanelFinanzasHandler>();
        services.AddScoped<ExportarFlujoCajaHandler>();
        services.AddScoped<ITareaProgramada, AvisosFinancieros>();
        return services;
    }
}
