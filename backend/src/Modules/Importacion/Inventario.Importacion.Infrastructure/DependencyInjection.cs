using Inventario.Importacion.Application;
using Inventario.Importacion.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Importacion.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia y la lectura/escritura de Excel del módulo Importación.</summary>
    public static IServiceCollection AddImportacionInfrastructure(this IServiceCollection services)
    {
        services.AddModuloDbContext<ImportacionDbContext>(ImportacionDbContext.Modulo);
        services.AddScoped<IImportacionDbContext>(sp => sp.GetRequiredService<ImportacionDbContext>());
        services.AddSingleton<IArchivosExcel, ArchivosExcel>();
        return services;
    }
}
