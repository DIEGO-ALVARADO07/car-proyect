using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Existencias.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso del módulo Inventario (kardex y existencias).</summary>
    public static IServiceCollection AddExistenciasApplication(this IServiceCollection services)
    {
        services.AddScoped<AjustarInventarioHandler>();
        services.AddScoped<ConsultarKardexHandler>();
        services.AddScoped<ExportarKardexHandler>();
        services.AddScoped<ExistenciasDeProductoHandler>();
        return services;
    }
}
