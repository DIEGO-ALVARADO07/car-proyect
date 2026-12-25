using System.Security.Claims;
using System.Text.Json;
using Inventario.Api.Seguridad;
using Inventario.SharedKernel.Application;
using Inventario.Catalogo.Application;
using Inventario.Catalogo.Domain;
using Inventario.Plataforma.Domain.Seguridad;

namespace Inventario.Api.Endpoints;

internal static class CatalogoEndpoints
{
    public sealed record CategoriaRequest(string Nombre, Guid? CategoriaPadreId);

    public sealed record MarcaRequest(string Nombre);

    public sealed record MarcasDeProveedorRequest(List<Guid> MarcaIds);

    /// <summary>Condiciones de un proveedor para un producto. Al crear el producto incluye ProveedorId.</summary>
    public sealed record ProveedorDeProductoRequest(
        Guid? ProveedorId, string? ReferenciaProveedor, decimal? Costo, bool? EsPrincipal, int? TiempoEntregaDias)
    {
        public CondicionesProveedor ACondiciones(Guid proveedorId) =>
            new(proveedorId, ReferenciaProveedor, Costo, EsPrincipal ?? false, TiempoEntregaDias);
    }

    public sealed record ProductoRequest(
        string Referencia,
        string? Nombre,
        string? Descripcion,
        Guid? CategoriaId,
        Guid? MarcaId,
        string? UnidadMedida,
        decimal? PrecioVenta,
        decimal? Costo,
        decimal? StockMinimo,
        decimal? StockMaximo,
        string? Ubicacion,
        List<ProveedorDeProductoRequest>? Proveedores,
        Dictionary<string, JsonElement>? Atributos)
    {
        public ProductoCommand ACommand(bool puedeVerCostos) => new(
            new DatosProducto(Referencia, Nombre, Descripcion, CategoriaId, MarcaId, UnidadMedida,
                StockMinimo ?? 0, StockMaximo, Ubicacion),
            PrecioVenta, Costo, puedeVerCostos,
            Proveedores?.Where(p => p.ProveedorId is not null).Select(p => p.ACondiciones(p.ProveedorId!.Value)).ToList(),
            Atributos);
    }

    /// <summary>Completar pendientes: los campos que lleguen se aplican a todos los productos.</summary>
    public sealed record CompletarProductosRequest(
        List<Guid> ProductoIds, string? Nombre, Guid? CategoriaId, Guid? MarcaId, Guid? ProveedorId,
        decimal? PrecioVenta, decimal? Costo);

    public sealed record CompatibilidadRequest(
        string MarcaVehiculo, string? LineaModelo, int? AnioDesde, int? AnioHasta, string? Motor, string? Nota)
    {
        public DatosCompatibilidad ADatos() => new(MarcaVehiculo, LineaModelo, AnioDesde, AnioHasta, Motor, Nota);
    }

    public static IEndpointRouteBuilder MapCatalogoEndpoints(this IEndpointRouteBuilder app)
    {
        MapCategorias(app.MapGroup("/api/v1/categorias").WithTags("Catálogo"));
        MapMarcas(app.MapGroup("/api/v1/marcas").WithTags("Catálogo"));
        MapProductos(app.MapGroup("/api/v1/productos").WithTags("Catálogo"));
        MapProveedoresDeProductos(app);
        MapCompatibilidades(app.MapGroup("/api/v1/productos/{id:guid}/compatibilidades").WithTags("Catálogo"));

        app.MapGet("/api/v1/catalogo/plantilla", async (ObtenerPlantillaCatalogoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(ct)))
            .WithTags("Catálogo")
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Atributos extra y uso de compatibilidad según la plantilla de industria de la empresa");
        return app;
    }

    private static void MapCategorias(RouteGroupBuilder grupo)
    {
        grupo.MapGet("/", async (bool? activa, ListarCategoriasHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(activa, ct)))
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Categorías y subcategorías de la empresa");

        grupo.MapPost("/", async (CategoriaRequest r, CrearCategoriaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(new CategoriaCommand(r.Nombre, r.CategoriaPadreId), ct),
                    c => $"/api/v1/categorias/{c.Id}"))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Crear categoría (con categoriaPadreId para una subcategoría)");

        grupo.MapPut("/{id:guid}", async (Guid id, CategoriaRequest r, ActualizarCategoriaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, new CategoriaCommand(r.Nombre, r.CategoriaPadreId), ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Renombrar o mover una categoría");

        grupo.MapPost("/{id:guid}/inactivar", async (Guid id, CambiarEstadoCategoriaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, activa: false, ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Inactivar categoría");

        grupo.MapPost("/{id:guid}/activar", async (Guid id, CambiarEstadoCategoriaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, activa: true, ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Reactivar categoría");
    }

    private static void MapMarcas(RouteGroupBuilder grupo)
    {
        grupo.MapGet("/", async (string? buscar, ListarMarcasHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(buscar, ct)))
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Marcas de la empresa");

        grupo.MapPost("/", async (MarcaRequest r, CrearMarcaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(r.Nombre, ct), m => $"/api/v1/marcas/{m.Id}"))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Crear marca");

        grupo.MapPut("/{id:guid}", async (Guid id, MarcaRequest r, RenombrarMarcaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.Nombre, ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Renombrar marca");
    }

    private static void MapProductos(RouteGroupBuilder grupo)
    {
        grupo.MapGet("/", async (string? buscar, Guid? categoriaId, Guid? marcaId, string? estado,
                int? pagina, int? tamano, ClaimsPrincipal user, ListarProductosHandler handler, CancellationToken ct) =>
            {
                // El estado llega como en el JSON ("pendiente"); sin distinguir mayúsculas.
                EstadoProducto? filtroEstado = null;
                if (!string.IsNullOrWhiteSpace(estado))
                {
                    if (!Enum.TryParse<EstadoProducto>(estado, ignoreCase: true, out var valor) || !Enum.IsDefined(valor))
                        return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                            title: "Estado no válido: use activo, pendiente o inactivo.",
                            extensions: new Dictionary<string, object?> { ["code"] = "producto.estado" });
                    filtroEstado = valor;
                }

                return Results.Ok(await handler.HandleAsync(new ListarProductosQuery(
                    buscar, categoriaId, marcaId, filtroEstado, pagina, tamano, VerCostos(user)), ct));
            })
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Buscar productos por referencia o nombre, categoría, marca y estado");

        grupo.MapGet("/excel", async (string? buscar, Guid? categoriaId, Guid? marcaId, string? estado, ClaimsPrincipal user,
                ExportarProductosHandler handler, TimeProvider clock, CancellationToken ct) =>
            {
                var filtroEstado = Filtros.Enum<EstadoProducto>(estado, "producto.estado", out var error);
                if (error is not null) return error;
                var libro = await handler.HandleAsync(
                    new ListarProductosQuery(buscar, categoriaId, marcaId, filtroEstado, null, null, VerCostos(user)), ct);
                return Results.File(libro, Exportacion.TipoExcel, Exportacion.NombreArchivo("productos", clock.GetUtcNow()));
            })
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Productos en Excel con los mismos filtros del listado; costo y margen solo con permiso (RF-REP-01)")
            .RequireRateLimiting(Limites.Archivos);

        grupo.MapGet("/pendientes/resumen", async (ResumenPendientesHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(ct)))
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Contador de productos pendientes y qué les falta (panel del Dueño)");

        grupo.MapPatch("/lote", async (CompletarProductosRequest r, ClaimsPrincipal user,
                CompletarProductosHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(new CompletarProductosCommand(r.ProductoIds ?? [], r.Nombre, r.CategoriaId,
                    r.MarcaId, r.ProveedorId, r.PrecioVenta, r.Costo, VerCostos(user)), ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Completar uno o varios productos (bandeja de pendientes); los completos pasan solos a activo");

        grupo.MapGet("/buscar", async (string? q, int? limite, ClaimsPrincipal user,
                BuscarProductosHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(new BuscarProductosQuery(q, limite, VerCostos(user)), ct)))
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Búsqueda rápida para vender y autocompletar: tolera errores de tipeo y entiende vehículo y año");

        grupo.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ObtenerProductoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, VerCostos(user), ct)))
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Detalle de un producto (costo y margen solo con permiso de ver costos)");

        grupo.MapPost("/", async (ProductoRequest r, ClaimsPrincipal user, CrearProductoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(r.ACommand(VerCostos(user)), ct), p => $"/api/v1/productos/{p.Id}"))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Crear producto (si le faltan datos queda pendiente)");

        grupo.MapPut("/{id:guid}", async (Guid id, ProductoRequest r, ClaimsPrincipal user,
                ActualizarProductoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.ACommand(VerCostos(user)), ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Editar producto (los cambios de precio y costo quedan en el historial)");

        grupo.MapPost("/{id:guid}/inactivar", async (Guid id, ClaimsPrincipal user,
                CambiarEstadoProductoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, activo: false, VerCostos(user), ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Inactivar producto (no se borra)");

        grupo.MapPost("/{id:guid}/activar", async (Guid id, ClaimsPrincipal user,
                CambiarEstadoProductoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, activo: true, VerCostos(user), ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Reactivar producto (vuelve a pendiente si le faltan datos)");

        grupo.MapGet("/{id:guid}/historial-precios", async (Guid id, ListarHistorialPreciosHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.ProductosVerCostos)
            .WithSummary("Historial de cambios de precio y costo");
    }

    private static void MapProveedoresDeProductos(IEndpointRouteBuilder app)
    {
        var productos = app.MapGroup("/api/v1/productos/{id:guid}/proveedores").WithTags("Catálogo");

        productos.MapGet("/", async (Guid id, ClaimsPrincipal user, ListarProveedoresDeProductoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, VerCostos(user), ct)))
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Proveedores del producto (principal primero; costo solo con permiso)");

        productos.MapGet("/sugeridos", async (Guid id, SugerirProveedoresHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Proveedores que manejan la marca del producto y aún no lo surten (sugerencia, no obligación)");

        productos.MapPut("/{proveedorId:guid}", async (Guid id, Guid proveedorId, ProveedorDeProductoRequest r,
                ClaimsPrincipal user, AsignarProveedorAProductoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.ACondiciones(proveedorId), VerCostos(user), ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Agregar o actualizar un proveedor del producto (si no tenía la marca, se le agrega)");

        productos.MapDelete("/{proveedorId:guid}", async (Guid id, Guid proveedorId, ClaimsPrincipal user,
                QuitarProveedorDeProductoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, proveedorId, VerCostos(user), ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Quitar un proveedor del producto");

        var proveedores = app.MapGroup("/api/v1/proveedores/{id:guid}").WithTags("Proveedores")
            .RequirePermiso(Permisos.ProveedoresGestionar);

        proveedores.MapGet("/marcas", async (Guid id, ListarMarcasDeProveedorHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Marcas que maneja el proveedor");

        proveedores.MapPut("/marcas", async (Guid id, MarcasDeProveedorRequest r, DefinirMarcasDeProveedorHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.MarcaIds ?? [], ct)))
            .WithSummary("Definir las marcas que maneja el proveedor (reemplaza la lista)");

        proveedores.MapGet("/productos", async (Guid id, ClaimsPrincipal user, ProductosDeProveedorHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, VerCostos(user), ct)))
            .WithSummary("Productos que surte el proveedor, agrupados por marca");
    }

    private static void MapCompatibilidades(RouteGroupBuilder grupo)
    {
        grupo.MapGet("/", async (Guid id, ListarCompatibilidadesHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Vehículos compatibles con el producto");

        grupo.MapPost("/", async (Guid id, CompatibilidadRequest r, AgregarCompatibilidadHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.ADatos(), ct), c => $"/api/v1/productos/{id}/compatibilidades/{c.Id}"))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Agregar un vehículo compatible (marca, línea, años desde-hasta, motor)");

        grupo.MapPut("/{compatibilidadId:guid}", async (Guid id, Guid compatibilidadId, CompatibilidadRequest r,
                ActualizarCompatibilidadHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, compatibilidadId, r.ADatos(), ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Corregir un vehículo compatible");

        grupo.MapDelete("/{compatibilidadId:guid}", async (Guid id, Guid compatibilidadId,
                QuitarCompatibilidadHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, compatibilidadId, ct)))
            .RequirePermiso(Permisos.ProductosGestionar)
            .WithSummary("Quitar un vehículo compatible");
    }

    private static bool VerCostos(ClaimsPrincipal user) => user.TienePermiso(Permisos.ProductosVerCostos);

    private static IResult Responder<T>(Inventario.SharedKernel.Application.Result<T> result, Func<T, string>? ubicacion = null)
    {
        if (!result.IsSuccess) return result.Error!.ToProblem();
        return ubicacion is null ? Results.Ok(result.Value) : Results.Created(ubicacion(result.Value), result.Value);
    }
}
