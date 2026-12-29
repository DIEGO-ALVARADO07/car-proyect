using Inventario.Importacion.Application;
using Inventario.Importacion.Infrastructure.Persistence;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Importacion.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia, la lectura/escritura de Excel y el servicio que guarda las importaciones en segundo plano.</summary>
    public static IServiceCollection AddImportacionInfrastructure(this IServiceCollection services, IConfiguration configuracion)
    {
        services.AddModuloDbContext<ImportacionDbContext>(ImportacionDbContext.Modulo);
        services.AddScoped<IImportacionDbContext>(sp => sp.GetRequiredService<ImportacionDbContext>());
        services.AddSingleton<IArchivosExcel, ArchivosExcel>();
        services.AddScoped<ITareaMantenimiento, BorradoDeImportaciones>();

        services.Configure<OpcionesImportacion>(configuracion.GetSection(OpcionesImportacion.Seccion));
        services.AddSingleton<ProcesadorImportaciones>();
        services.AddHostedService<ServicioImportaciones>();
        return services;
    }
}
