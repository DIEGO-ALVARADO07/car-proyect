using Inventario.Compras.Application;
using Inventario.Compras.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Compras.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia del módulo Compras y el generador de Excel y el lector de PDF.</summary>
    public static IServiceCollection AddComprasInfrastructure(this IServiceCollection services)
    {
        services.AddModuloDbContext<ComprasDbContext>(ComprasDbContext.Modulo);
        services.AddScoped<IComprasDbContext>(sp => sp.GetRequiredService<ComprasDbContext>());
        services.AddSingleton<IExcelCompras, ExcelCompras>();
        services.AddSingleton<ILectorPdf, LectorPdf>();
        return services;
    }
}
