using Inventario.Caja.Application;
using Inventario.Caja.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Caja.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del módulo Caja.</summary>
    public static IServiceCollection AddCajaInfrastructure(this IServiceCollection services)
    {
        services.AddModuloDbContext<CajaDbContext>(CajaDbContext.Modulo);
        services.AddScoped<ICajaDbContext>(sp => sp.GetRequiredService<CajaDbContext>());
        return services;
    }
}
