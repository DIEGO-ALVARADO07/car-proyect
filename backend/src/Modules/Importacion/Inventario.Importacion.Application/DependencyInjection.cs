using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Importacion.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso de la importación de inventario por Excel.</summary>
    public static IServiceCollection AddImportacionApplication(this IServiceCollection services)
    {
        services.AddScoped<ValidadorFilas>();
        services.AddScoped<DescargarPlantillaHandler>();
        services.AddScoped<SubirImportacionHandler>();
        services.AddScoped<ObtenerImportacionHandler>();
        services.AddScoped<ListarImportacionesHandler>();
        services.AddScoped<ListarFilasHandler>();
        services.AddScoped<ElegirAccionDuplicadosHandler>();
        services.AddScoped<RevalidarImportacionHandler>();
        services.AddScoped<CancelarImportacionHandler>();
        services.AddScoped<ConfirmarImportacionHandler>();
        services.AddScoped<GuardarImportacionHandler>();
        services.AddSingleton<AvisoImportaciones>();
        services.AddScoped<ReporteImportacionHandler>();
        services.AddScoped<EliminarImportacionHandler>();
        services.AddScoped<ListarEliminadasHandler>();
        services.AddScoped<ReactivarImportacionHandler>();
        services.AddScoped<PlanDeshacerHandler>();
        services.AddScoped<DeshacerImportacionHandler>();
        return services;
    }
}
