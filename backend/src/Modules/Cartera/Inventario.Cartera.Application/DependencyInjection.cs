using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Cartera.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso de la Cartera y el registro de créditos que usa Ventas.</summary>
    public static IServiceCollection AddCarteraApplication(this IServiceCollection services)
    {
        services.AddScoped<IRegistroCreditos, RegistroCreditos>();
        services.AddScoped<ObtenerPoliticaCreditoHandler>();
        services.AddScoped<CambiarPoliticaCreditoHandler>();
        services.AddScoped<SimularPlanHandler>();
        services.AddScoped<ListarCreditosHandler>();
        services.AddScoped<ObtenerCreditoHandler>();
        services.AddScoped<FichaClienteHandler>();
        services.AddScoped<RegistrarAbonoHandler>();
        services.AddScoped<RegistrarGestionHandler>();
        return services;
    }
}
