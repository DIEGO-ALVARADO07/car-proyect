using Inventario.SharedKernel.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Calendario.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso del calendario de pagos y el registro que usa Compras.</summary>
    public static IServiceCollection AddCalendarioApplication(this IServiceCollection services)
    {
        services.AddScoped<IRegistroObligaciones, RegistroObligaciones>();
        services.AddScoped<CrearObligacionHandler>();
        services.AddScoped<ActualizarObligacionHandler>();
        services.AddScoped<CambiarEstadoObligacionHandler>();
        services.AddScoped<ObtenerObligacionHandler>();
        services.AddScoped<ListarObligacionesHandler>();
        services.AddScoped<CalendarioHandler>();
        services.AddScoped<ProximosPagosHandler>();
        services.AddScoped<AjustarOcurrenciaHandler>();
        services.AddScoped<OmitirOcurrenciaHandler>();
        services.AddScoped<PagarOcurrenciaHandler>();
        services.AddScoped<ITareaProgramada, AvisosDePagos>();
        return services;
    }
}
