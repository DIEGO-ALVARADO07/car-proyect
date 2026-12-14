using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Caja.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso del módulo Caja y el registro que usan los demás módulos.</summary>
    public static IServiceCollection AddCajaApplication(this IServiceCollection services)
    {
        services.AddScoped<IRegistroCaja, RegistroCaja>();
        services.AddScoped<AbrirCajaHandler>();
        services.AddScoped<ObtenerSesionCajaHandler>();
        services.AddScoped<ListarSesionesCajaHandler>();
        services.AddScoped<RegistrarMovimientoCajaHandler>();
        services.AddScoped<CerrarCajaHandler>();
        return services;
    }
}
