using Inventario.Existencias.Application;
using Inventario.Existencias.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Existencias.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del módulo Inventario (kardex y existencias).</summary>
    public static IServiceCollection AddExistenciasInfrastructure(this IServiceCollection services)
    {
        services.AddModuloDbContext<ExistenciasDbContext>(ExistenciasDbContext.Modulo);
        services.AddScoped<IExistenciasDbContext>(sp => sp.GetRequiredService<ExistenciasDbContext>());
        services.AddScoped<IRegistroMovimientos, RegistroMovimientos>();
        return services;
    }
}
