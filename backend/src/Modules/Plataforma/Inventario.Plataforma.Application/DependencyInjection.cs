using Inventario.Plataforma.Application.Auth;
using Inventario.Plataforma.Application.Auditoria;
using Inventario.Plataforma.Application.Parametros;
using Inventario.Plataforma.Application.Sucursales;
using Inventario.Plataforma.Application.Tenants;
using Inventario.Plataforma.Application.Usuarios;
using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Plataforma.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso del módulo Plataforma.</summary>
    public static IServiceCollection AddPlataformaApplication(this IServiceCollection services)
    {
        services.AddScoped<SesionService>();
        services.AddScoped<LoginHandler>();
        services.AddScoped<RefreshHandler>();
        services.AddScoped<LogoutHandler>();
        services.AddScoped<CrearSuperAdminInicialHandler>();
        services.AddScoped<CrearEmpresaHandler>();
        services.AddScoped<ListarSucursalesHandler>();
        services.AddScoped<CrearSucursalHandler>();
        services.AddScoped<ActualizarSucursalHandler>();
        services.AddScoped<CambiarEstadoSucursalHandler>();
        services.AddScoped<ListarEmpresasHandler>();
        services.AddScoped<CambiarEstadoEmpresaHandler>();
        services.AddScoped<SharedKernel.Application.IZonaHorariaEmpresa, ZonaHorariaEmpresa>();
        services.AddScoped<ObtenerConfiguracionEmpresaHandler>();
        services.AddScoped<CambiarConfiguracionEmpresaHandler>();
        services.AddScoped<ListarValoresUvtHandler>();
        services.AddScoped<GuardarValorUvtHandler>();
        services.AddScoped<ListarFestivosHandler>();
        services.AddScoped<GuardarFestivosHandler>();
        services.AddScoped<ListarTasasUsuraHandler>();
        services.AddScoped<GuardarTasaUsuraHandler>();
        services.AddScoped<ConsultarAuditoriaHandler>();
        services.AddScoped<DefinirDescuentoMaximoHandler>();
        services.AddScoped<EmisorTokensCuenta>();
        services.AddScoped<InvitacionesCuenta>();
        services.AddScoped<ListarUsuariosHandler>();
        services.AddScoped<ObtenerUsuarioHandler>();
        services.AddScoped<ListarRolesHandler>();
        services.AddScoped<CrearUsuarioHandler>();
        services.AddScoped<ReenviarInvitacionHandler>();
        services.AddScoped<ActualizarUsuarioHandler>();
        services.AddScoped<BloquearUsuarioHandler>();
        services.AddScoped<ActivarCuentaHandler>();
        services.AddScoped<SolicitarRecuperacionHandler>();
        services.AddScoped<RestablecerPasswordHandler>();
        services.AddScoped<CambiarPasswordHandler>();
        return services;
    }
}
