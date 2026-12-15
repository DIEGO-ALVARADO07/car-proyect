using Inventario.Calendario.Application;
using Inventario.Calendario.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Calendario.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del calendario de pagos.</summary>
    public static IServiceCollection AddCalendarioInfrastructure(this IServiceCollection services)
    {
        services.AddModuloDbContext<CalendarioDbContext>(CalendarioDbContext.Modulo);
        services.AddScoped<ICalendarioDbContext>(sp => sp.GetRequiredService<CalendarioDbContext>());
        return services;
    }
}
