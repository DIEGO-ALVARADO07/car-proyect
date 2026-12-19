using Inventario.Cartera.Application;
using Inventario.Cartera.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Cartera.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del módulo Cartera.</summary>
    public static IServiceCollection AddCarteraInfrastructure(this IServiceCollection services)
    {
        services.AddModuloDbContext<CarteraDbContext>(CarteraDbContext.Modulo);
        services.AddScoped<ICarteraDbContext>(sp => sp.GetRequiredService<CarteraDbContext>());
        return services;
    }
}
