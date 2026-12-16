using Inventario.Finanzas.Application;
using Inventario.Finanzas.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Finanzas.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la lectura de las tablas que alimentan el panel y el generador de Excel.</summary>
    public static IServiceCollection AddFinanzasInfrastructure(this IServiceCollection services)
    {
        services.AddModuloDbContext<FinanzasDbContext>(FinanzasDbContext.Modulo);
        services.AddScoped<IFinanzasDbContext>(sp => sp.GetRequiredService<FinanzasDbContext>());
        services.AddSingleton<IExcelFinanzas, ExcelFinanzas>();
        return services;
    }
}
