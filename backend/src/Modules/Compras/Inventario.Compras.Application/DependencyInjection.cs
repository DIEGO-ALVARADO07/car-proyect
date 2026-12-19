using Inventario.SharedKernel.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Compras.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso de Compras: faltantes, órdenes de compra y recepciones.</summary>
    public static IServiceCollection AddComprasApplication(this IServiceCollection services)
    {
        services.AddScoped<ListarFaltantesHandler>();
        services.AddScoped<FaltantesPorProveedorHandler>();
        services.AddScoped<ExportarFaltantesHandler>();

        services.AddScoped<ServicioOrdenes>();
        services.AddScoped<CrearOrdenHandler>();
        services.AddScoped<OrdenesDesdeFaltantesHandler>();
        services.AddScoped<EditarOrdenHandler>();
        services.AddScoped<CambiarEstadoOrdenHandler>();
        services.AddScoped<ObtenerOrdenHandler>();
        services.AddScoped<ListarOrdenesHandler>();
        services.AddScoped<ExportarOrdenHandler>();

        services.AddScoped<ServicioRecepciones>();
        services.AddScoped<CrearRecepcionHandler>();
        services.AddScoped<RevisarRecepcionHandler>();
        services.AddScoped<ConfirmarRecepcionHandler>();
        services.AddScoped<DescartarRecepcionHandler>();
        services.AddScoped<ObtenerRecepcionHandler>();
        services.AddScoped<ListarRecepcionesHandler>();
        services.AddScoped<CargarFacturaPdfHandler>();
        services.AddScoped<DescargarFacturaPdfHandler>();
        services.AddScoped<ITareaProgramada, AvisoStockBajo>();
        return services;
    }
}
