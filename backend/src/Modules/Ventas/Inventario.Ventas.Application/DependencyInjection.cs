using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Ventas.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso del módulo Ventas (ventas de contado y clientes).</summary>
    public static IServiceCollection AddVentasApplication(this IServiceCollection services)
    {
        services.AddScoped<RegistrarVentaHandler>();
        services.AddScoped<ObtenerVentaHandler>();
        services.AddScoped<ListarVentasHandler>();
        services.AddScoped<AnularVentaHandler>();
        services.AddScoped<FacturarVentaHandler>();
        services.AddScoped<CrearClienteHandler>();
        services.AddScoped<ActualizarClienteHandler>();
        services.AddScoped<ObtenerClienteHandler>();
        services.AddScoped<BuscarClientesHandler>();
        return services;
    }
}
