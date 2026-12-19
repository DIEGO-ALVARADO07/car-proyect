using Inventario.SharedKernel.Infrastructure.Persistence;
using Inventario.Ventas.Application;
using Inventario.Ventas.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Ventas.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del módulo Ventas.</summary>
    public static IServiceCollection AddVentasInfrastructure(this IServiceCollection services)
    {
        services.AddModuloDbContext<VentasDbContext>(VentasDbContext.Modulo);
        services.AddScoped<IVentasDbContext>(sp => sp.GetRequiredService<VentasDbContext>());
        return services;
    }
}
