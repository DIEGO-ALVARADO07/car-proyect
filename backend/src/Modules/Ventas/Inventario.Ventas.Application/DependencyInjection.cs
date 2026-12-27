using Inventario.SharedKernel.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Ventas.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso del módulo Ventas (ventas, solicitudes de crédito y clientes).</summary>
    public static IServiceCollection AddVentasApplication(this IServiceCollection services)
    {
        services.AddScoped<ServicioVentas>();
        services.AddScoped<RegistrarVentaHandler>();
        services.AddScoped<ObtenerVentaHandler>();
        services.AddScoped<DetalleVentaPdfHandler>();
        services.AddScoped<ListarVentasHandler>();
        services.AddScoped<ExportarVentasHandler>();
        services.AddScoped<RegistrarDevolucionHandler>();
        services.AddScoped<AnularVentaHandler>();
        services.AddScoped<FacturarVentaHandler>();
        services.AddScoped<CrearClienteHandler>();
        services.AddScoped<ActualizarClienteHandler>();
        services.AddScoped<ObtenerClienteHandler>();
        services.AddScoped<ListarAutorizacionesClienteHandler>();
        services.AddScoped<TextoAutorizacionHandler>();
        services.AddScoped<BuscarClientesHandler>();
        services.AddScoped<ConfigurarCreditoClienteHandler>();
        services.AddScoped<AprobarSolicitudCreditoHandler>();
        services.AddScoped<RechazarSolicitudCreditoHandler>();
        services.AddScoped<CancelarSolicitudCreditoHandler>();
        services.AddScoped<ListarSolicitudesCreditoHandler>();
        services.AddScoped<ObtenerSolicitudCreditoHandler>();
        services.AddScoped<IBajaWhatsApp, BajaWhatsApp>();
        return services;
    }
}
