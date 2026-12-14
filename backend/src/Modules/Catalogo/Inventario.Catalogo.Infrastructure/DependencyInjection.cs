using Inventario.Catalogo.Application;
using Inventario.Catalogo.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Catalogo.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del módulo Catálogo.</summary>
    public static IServiceCollection AddCatalogoInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CatalogoDbContext>(options =>
            options.UseInventarioNpgsql(connectionString, CatalogoDbContext.Modulo));
        services.AddScoped<ICatalogoDbContext>(sp => sp.GetRequiredService<CatalogoDbContext>());
        services.AddScoped<IBuscadorProductos, BuscadorProductos>();
        return services;
    }
}
