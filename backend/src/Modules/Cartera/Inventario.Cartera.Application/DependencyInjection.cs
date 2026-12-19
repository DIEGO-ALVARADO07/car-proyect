using Inventario.SharedKernel.Application;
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
        services.AddScoped<ExportarCarteraHandler>();
        services.AddScoped<ObtenerCreditoHandler>();
        services.AddScoped<FichaClienteHandler>();
        services.AddScoped<RegistrarAbonoHandler>();
        services.AddScoped<RegistrarGestionHandler>();
        // Primero los recargos: los avisos y recordatorios del día ya los incluyen.
        services.AddScoped<ITareaProgramada, RecargosPorMora>();
        services.AddScoped<ITareaProgramada, AvisosDeCartera>();
        services.AddScoped<ITareaProgramada, RecordatoriosDeCobro>();
        services.AddScoped<IEstadoWhatsApp, EstadoWhatsAppRecordatorios>();
        services.AddScoped<ListarRecordatoriosHandler>();
        services.AddScoped<ListarCargosHandler>();
        services.AddScoped<CondonarCargoHandler>();
        services.AddScoped<AgendaCobroHandler>();
        services.AddScoped<ComprobanteAbonoHandler>();
        return services;
    }
}
