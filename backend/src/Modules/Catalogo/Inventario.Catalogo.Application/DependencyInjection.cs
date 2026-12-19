using Microsoft.Extensions.DependencyInjection;

namespace Inventario.Catalogo.Application;

public static class DependencyInjection
{
    /// <summary>Registra los casos de uso del módulo Catálogo.</summary>
    public static IServiceCollection AddCatalogoApplication(this IServiceCollection services)
    {
        services.AddScoped<ListarCategoriasHandler>();
        services.AddScoped<ExportarProductosHandler>();
        services.AddScoped<ExportarInventarioValorizadoHandler>();
        services.AddScoped<CrearCategoriaHandler>();
        services.AddScoped<ActualizarCategoriaHandler>();
        services.AddScoped<CambiarEstadoCategoriaHandler>();

        services.AddScoped<ListarMarcasHandler>();
        services.AddScoped<CrearMarcaHandler>();
        services.AddScoped<RenombrarMarcaHandler>();

        services.AddScoped<CrearProductoHandler>();
        services.AddScoped<ActualizarProductoHandler>();
        services.AddScoped<CambiarEstadoProductoHandler>();
        services.AddScoped<ObtenerProductoHandler>();
        services.AddScoped<ListarProductosHandler>();
        services.AddScoped<ListarHistorialPreciosHandler>();
        services.AddScoped<BuscarProductosHandler>();
        services.AddScoped<CompletarProductosHandler>();
        services.AddScoped<ResumenPendientesHandler>();
        services.AddScoped<ImportacionCatalogo>();
        services.AddScoped<RecepcionCatalogo>();

        services.AddScoped<ObtenerPlantillaCatalogoHandler>();
        services.AddScoped<ListarCompatibilidadesHandler>();
        services.AddScoped<AgregarCompatibilidadHandler>();
        services.AddScoped<ActualizarCompatibilidadHandler>();
        services.AddScoped<QuitarCompatibilidadHandler>();

        services.AddScoped<ListarProveedoresDeProductoHandler>();
        services.AddScoped<AsignarProveedorAProductoHandler>();
        services.AddScoped<QuitarProveedorDeProductoHandler>();
        services.AddScoped<SugerirProveedoresHandler>();
        services.AddScoped<ListarMarcasDeProveedorHandler>();
        services.AddScoped<DefinirMarcasDeProveedorHandler>();
        services.AddScoped<ProductosDeProveedorHandler>();
        return services;
    }
}
