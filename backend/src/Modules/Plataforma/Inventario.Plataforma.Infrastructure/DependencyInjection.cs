using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.Plataforma.Infrastructure.Seguridad;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Plataforma.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la persistencia y los servicios técnicos del módulo Plataforma.</summary>
    public static IServiceCollection AddPlataformaInfrastructure(this IServiceCollection services)
    {
        services.AddModuloDbContext<PlataformaDbContext>(PlataformaDbContext.Modulo);
        services.AddScoped<IPlataformaDbContext>(sp => sp.GetRequiredService<PlataformaDbContext>());
        services.AddSingleton<IPasswordHasher, PasswordHasherService>();
        services.AddScoped<IConsecutivos, Consecutivos>();
        services.AddScoped<ITareaMantenimiento, BorradoDeAccesos>();
        services.AddScoped<ITareaMantenimiento, BorradoDeAuditoria>();

        return services;
    }
}
