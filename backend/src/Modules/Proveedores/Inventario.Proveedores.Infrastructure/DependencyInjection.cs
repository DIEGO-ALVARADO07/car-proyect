using Inventario.Proveedores.Application;
using Inventario.Proveedores.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Proveedores.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del módulo Proveedores.</summary>
    public static IServiceCollection AddProveedoresInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ProveedoresDbContext>(options =>
            options.UseInventarioNpgsql(connectionString, ProveedoresDbContext.Modulo));
        services.AddScoped<IProveedoresDbContext>(sp => sp.GetRequiredService<ProveedoresDbContext>());
        return services;
    }
}
