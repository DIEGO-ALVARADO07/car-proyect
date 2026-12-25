using System.Security.Claims;
using Inventario.Api.Seguridad;
using Inventario.Cartera.Application;
using Inventario.Catalogo.Application;
using Inventario.Existencias.Application;
using Inventario.Notificaciones.Application;
using Inventario.Plataforma.Application.Parametros;
using Inventario.Plataforma.Application.Sucursales;
using Inventario.Plataforma.Application.Usuarios;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Proveedores.Application;
using Inventario.Ventas.Application;

namespace Inventario.Api.Endpoints;

/// <summary>
/// Una pantalla, una petición: la web pide todo lo que muestra al abrir y aquí se llaman, en orden, los
/// casos de uso que lo tienen (sin repetir su lógica). Van de a uno porque comparten la conexión de la petición.
/// Lo que exige un permiso que el usuario no tiene llega en null, no se omite el control.
/// </summary>
internal static class PantallasEndpoints
{
    public sealed record GestionUsuariosResponse(List<UsuarioDto> Usuarios, List<RolDto> Roles, List<SucursalDto> Sucursales);

    /// <param name="Proveedores">Todos los activos; null sin permiso para gestionar proveedores.</param>
    public sealed record OpcionesCatalogoResponse(
        List<CategoriaDto> Categorias, List<MarcaDto> Marcas, PlantillaCatalogoDto Plantilla, List<ProveedorOpcionDto>? Proveedores);

    /// <param name="HistorialPrecios">Null sin permiso para ver costos.</param>
    public sealed record FichaProductoResponse(
        ProductoDto Producto, ExistenciasProductoDto Existencias, List<ProductoProveedorDto> Proveedores,
        List<CompatibilidadDto> Compatibilidades, PlantillaCatalogoDto Plantilla, List<HistorialPrecioDto>? HistorialPrecios);

    /// <param name="Marcas">Las que maneja el proveedor.</param>
    /// <param name="MarcasDisponibles">Todas las de la empresa, para elegir.</param>
    public sealed record FichaProveedorResponse(
        ProveedorDto Proveedor, List<MarcaDto> Marcas, List<MarcaDto> MarcasDisponibles, List<GrupoMarcaDto> Productos);

    /// <param name="Cartera">Créditos y saldo; null sin permiso para ver la cartera.</param>
    public sealed record FichaClienteResponse(ClienteDto Cliente, FichaClienteDto? Cartera);

    /// <summary>Cada sección llega solo si el usuario la puede cambiar.</summary>
    public sealed record AjustesResponse(ConfiguracionEmpresaDto? Configuracion, List<SucursalDto>? Sucursales, PoliticaCreditoDto? Politica);

    public sealed record AvisosEmpresaResponse(List<ReglaDto> Reglas, UsoWhatsappDto Whatsapp);

    public static IEndpointRouteBuilder MapPantallasEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/usuarios/gestion", async (ListarUsuariosHandler usuarios, ListarRolesHandler roles,
                ListarSucursalesHandler sucursales, CancellationToken ct) =>
                Results.Ok(new GestionUsuariosResponse(
                    await usuarios.HandleAsync(ct), await roles.HandleAsync(ct), await sucursales.HandleAsync(ct))))
            .WithTags("Usuarios")
            .RequirePermiso(Permisos.UsuariosGestionar)
            .WithSummary("Pantalla de usuarios: usuarios, roles que se pueden asignar (con sus permisos) y sucursales");

        app.MapGet("/api/v1/catalogo/opciones", async (ClaimsPrincipal user, ListarCategoriasHandler categorias, ListarMarcasHandler marcas,
                ObtenerPlantillaCatalogoHandler plantilla, OpcionesProveedorHandler proveedores, CancellationToken ct) =>
            {
                var industria = await plantilla.HandleAsync(ct);
                if (!industria.IsSuccess) return industria.Error!.ToProblem();
                return Results.Ok(new OpcionesCatalogoResponse(
                    await categorias.HandleAsync(null, ct), await marcas.HandleAsync(null, ct), industria.Value,
                    user.TienePermiso(Permisos.ProveedoresGestionar) ? await proveedores.HandleAsync(ct) : null));
            })
            .WithTags("Catálogo")
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Listas de los formularios de productos: categorías, marcas, atributos de la plantilla de industria y proveedores activos");

        app.MapGet("/api/v1/productos/{id:guid}/ficha", async (Guid id, ClaimsPrincipal user, ObtenerProductoHandler productos,
                ExistenciasDeProductoHandler existencias, ListarProveedoresDeProductoHandler proveedores,
                ListarCompatibilidadesHandler compatibilidades, ObtenerPlantillaCatalogoHandler plantilla,
                ListarHistorialPreciosHandler historial, CancellationToken ct) =>
            {
                var producto = await productos.HandleAsync(id, user.VerCostos(), ct);
                if (!producto.IsSuccess) return producto.Error!.ToProblem();
                return Results.Ok(new FichaProductoResponse(
                    producto.Value,
                    (await existencias.HandleAsync(id, ct)).Value,
                    (await proveedores.HandleAsync(id, user.VerCostos(), ct)).Value,
                    (await compatibilidades.HandleAsync(id, ct)).Value,
                    (await plantilla.HandleAsync(ct)).Value,
                    user.VerCostos() ? (await historial.HandleAsync(id, ct)).Value : null));
            })
            .WithTags("Catálogo")
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Ficha del producto: datos, stock por sucursal, proveedores, vehículos y, con permiso de costos, historial de precios");

        app.MapGet("/api/v1/proveedores/{id:guid}/ficha", async (Guid id, ClaimsPrincipal user, ObtenerProveedorHandler proveedores,
                ListarMarcasDeProveedorHandler marcas, ListarMarcasHandler todas, ProductosDeProveedorHandler productos, CancellationToken ct) =>
            {
                var proveedor = await proveedores.HandleAsync(id, ct);
                if (!proveedor.IsSuccess) return proveedor.Error!.ToProblem();
                return Results.Ok(new FichaProveedorResponse(
                    proveedor.Value,
                    (await marcas.HandleAsync(id, ct)).Value,
                    await todas.HandleAsync(null, ct),
                    (await productos.HandleAsync(id, user.VerCostos(), ct)).Value));
            })
            .WithTags("Proveedores")
            .RequirePermiso(Permisos.ProveedoresGestionar)
            .WithSummary("Ficha del proveedor: datos, marcas que maneja y productos que surte agrupados por marca");

        app.MapGet("/api/v1/clientes/{id:guid}/ficha", async (Guid id, ClaimsPrincipal user, ObtenerClienteHandler clientes,
                FichaClienteHandler cartera, CancellationToken ct) =>
            {
                var cliente = await clientes.HandleAsync(id, ct);
                if (!cliente.IsSuccess) return cliente.Error!.ToProblem();
                return Results.Ok(new FichaClienteResponse(
                    cliente.Value, user.TienePermiso(Permisos.CarteraVer) ? (await cartera.HandleAsync(id, ct)).Value : null));
            })
            .WithTags("Clientes")
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Ficha del cliente: datos y, con permiso de cartera, créditos, cuotas, abonos, gestiones y saldo (RF-CAR-06)");

        app.MapGet("/api/v1/empresa/ajustes", async (ClaimsPrincipal user, ObtenerConfiguracionEmpresaHandler configuracion,
                ListarSucursalesHandler sucursales, ObtenerPoliticaCreditoHandler politica, CancellationToken ct) =>
            {
                var reglas = user.TienePermiso(Permisos.EmpresaConfigurar) ? await configuracion.HandleAsync(ct) : null;
                var credito = user.TienePermiso(Permisos.CarteraPoliticas) ? await politica.HandleAsync(ct) : null;
                if ((reglas?.Error ?? credito?.Error) is { } error) return error.ToProblem(); // el Super Admin no tiene empresa
                return Results.Ok(new AjustesResponse(
                    reglas?.Value, user.TienePermiso(Permisos.SucursalesGestionar) ? await sucursales.HandleAsync(ct) : null, credito?.Value));
            })
            .WithTags("Empresa")
            .RequireAlgunPermiso(Permisos.EmpresaConfigurar, Permisos.SucursalesGestionar, Permisos.CarteraPoliticas)
            .WithSummary("Pantalla de ajustes: reglas del negocio, sucursales y política de crédito (cada una con su permiso)");

        app.MapGet("/api/v1/notificaciones/reglas", async (ListarReglasHandler reglas, UsoWhatsappHandler uso, CancellationToken ct) =>
            {
                var whatsapp = await uso.HandleAsync(ct);
                return whatsapp.IsSuccess
                    ? Results.Ok(new AvisosEmpresaResponse(await reglas.HandleAsync(ct), whatsapp.Value))
                    : whatsapp.Error!.ToProblem();
            })
            .WithTags("Notificaciones")
            .RequirePermiso(Permisos.NotificacionesConfigurar)
            .WithSummary("Matriz evento → canales de la empresa y mensajes de WhatsApp del mes contra el tope del plan (RF-NOT-04, 06)");

        return app;
    }
}
