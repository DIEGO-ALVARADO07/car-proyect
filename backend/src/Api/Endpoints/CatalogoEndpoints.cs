using System.Security.Claims;
using Inventario.Api.Seguridad;
using Inventario.Catalogo.Application;
using Inventario.Catalogo.Domain;
using Inventario.Plataforma.Domain.Seguridad;

namespace Inventario.Api.Endpoints;

internal static class CatalogoEndpoints
{
    public sealed record CategoriaRequest(string Nombre, Guid? CategoriaPadreId);

    public sealed record MarcaRequest(string Nombre);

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
        string? Ubicacion)
    {
        public ProductoCommand ACommand(bool puedeVerCostos) => new(
            new DatosProducto(Referencia, Nombre, Descripcion, CategoriaId, MarcaId, UnidadMedida,
                StockMinimo ?? 0, StockMaximo, Ubicacion),
            PrecioVenta, Costo, puedeVerCostos);
    }

    public static IEndpointRouteBuilder MapCatalogoEndpoints(this IEndpointRouteBuilder app)
    {
        MapCategorias(app.MapGroup("/api/v1/categorias").WithTags("Catálogo"));
        MapMarcas(app.MapGroup("/api/v1/marcas").WithTags("Catálogo"));
        MapProductos(app.MapGroup("/api/v1/productos").WithTags("Catálogo"));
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

    private static bool VerCostos(ClaimsPrincipal user) => user.TienePermiso(Permisos.ProductosVerCostos);

    private static IResult Responder<T>(Inventario.SharedKernel.Application.Result<T> result, Func<T, string>? ubicacion = null)
    {
        if (!result.IsSuccess) return result.Error!.ToProblem();
        return ubicacion is null ? Results.Ok(result.Value) : Results.Created(ubicacion(result.Value), result.Value);
    }
}
