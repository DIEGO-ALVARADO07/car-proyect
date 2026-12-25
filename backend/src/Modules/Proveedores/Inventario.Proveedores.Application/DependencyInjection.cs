using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Proveedores.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso del módulo Proveedores.</summary>
    public static IServiceCollection AddProveedoresApplication(this IServiceCollection services)
    {
        services.AddScoped<CrearProveedorHandler>();
        services.AddScoped<ActualizarProveedorHandler>();
        services.AddScoped<CambiarEstadoProveedorHandler>();
        services.AddScoped<ObtenerProveedorHandler>();
        services.AddScoped<ListarProveedoresHandler>();
        services.AddScoped<OpcionesProveedorHandler>();
        return services;
    }
}
