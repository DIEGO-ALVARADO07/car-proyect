using Inventario.Existencias.Application;
using Inventario.Existencias.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Existencias.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del módulo Inventario (kardex y existencias).</summary>
    public static IServiceCollection AddExistenciasInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ExistenciasDbContext>(options =>
            options.UseInventarioNpgsql(connectionString, ExistenciasDbContext.Modulo));
        services.AddScoped<IExistenciasDbContext>(sp => sp.GetRequiredService<ExistenciasDbContext>());
        services.AddScoped<IRegistroMovimientos, RegistroMovimientos>();
        return services;
    }
}
