using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Plataforma.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del módulo Plataforma.</summary>
    public static IServiceCollection AddPlataformaInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<PlataformaDbContext>(options =>
            options.UseInventarioNpgsql(connectionString, PlataformaDbContext.Modulo));

        return services;
    }
}
