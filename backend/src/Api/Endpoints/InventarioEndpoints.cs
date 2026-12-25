using System.Security.Claims;
using Inventario.Api.Seguridad;
using Inventario.Catalogo.Application;
using Inventario.Catalogo.Domain;
using Inventario.Existencias.Application;
using Inventario.Existencias.Domain;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Endpoints;

internal static class InventarioEndpoints
{
    /// <summary>Ajuste manual: cantidadFinal (lo contado) o diferencia (+/−), solo una de las dos.</summary>
    public sealed record ConteoRequest(
        Guid? SucursalId, string? Nombre, string? Alcance, Guid? CategoriaId, string? Ubicacion, List<Guid>? Productos, Guid? AsignadoA);

    public sealed record AjusteRequest(
        Guid ProductoId, Guid? SucursalId, decimal? CantidadFinal, decimal? Diferencia, string? Motivo);

    public static IEndpointRouteBuilder MapInventarioEndpoints(this IEndpointRouteBuilder app)
    {
        var productos = app.MapGroup("/api/v1/productos/{id:guid}").WithTags("Inventario");

        productos.MapGet("/existencias", async (Guid id, ExistenciasDeProductoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Stock del producto en cada sucursal y el total");

        productos.MapGet("/kardex", async (Guid id, Guid? sucursalId, DateTimeOffset? desde, DateTimeOffset? hasta,
                string? tipo, int? pagina, int? tamano, ClaimsPrincipal user, ConsultarKardexHandler handler, CancellationToken ct) =>
            {
                TipoMovimiento? filtroTipo = null;
                if (!string.IsNullOrWhiteSpace(tipo))
                {
                    // Llega como en el JSON ("ajuste_manual"), sin distinguir mayúsculas.
                    if (!Enum.TryParse<TipoMovimiento>(tipo.Replace("_", "", StringComparison.Ordinal), ignoreCase: true, out var valor)
                        || !Enum.IsDefined(valor))
                        return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                            title: "Tipo de movimiento no válido.",
                            extensions: new Dictionary<string, object?> { ["code"] = "inventario.tipo" });
                    filtroTipo = valor;
                }

                return Responder(await handler.HandleAsync(
                    new KardexQuery(id, sucursalId, desde, hasta, filtroTipo, pagina, tamano, VerCostos(user)), ct));
            })
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Kardex del producto (más reciente primero); el costo solo con permiso de ver costos");

        productos.MapGet("/kardex/excel", async (Guid id, Guid? sucursalId, DateTimeOffset? desde, DateTimeOffset? hasta, string? tipo,
                ClaimsPrincipal user, ExportarKardexHandler handler, TimeProvider clock, CancellationToken ct) =>
            {
                var filtroTipo = Filtros.Enum<TipoMovimiento>(tipo, "inventario.tipo", out var error);
                if (error is not null) return error;
                var result = await handler.HandleAsync(new KardexQuery(id, sucursalId, desde, hasta, filtroTipo, null, null, VerCostos(user)), ct);
                return result.IsSuccess ? Results.File(result.Value, Exportacion.TipoExcel, Exportacion.NombreArchivo("kardex", clock.GetUtcNow())) : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.ProductosVer)
            .WithSummary("Kardex del producto en Excel con los mismos filtros (RF-REP-01)")
            .RequireRateLimiting(Limites.Archivos);

        app.MapGet("/api/v1/inventario/valorizado/excel", async (string? buscar, Guid? categoriaId, Guid? marcaId, string? estado,
                ExportarInventarioValorizadoHandler handler, TimeProvider clock, CancellationToken ct) =>
            {
                var filtroEstado = Filtros.Enum<EstadoProducto>(estado, "producto.estado", out var error);
                if (error is not null) return error;
                var libro = await handler.HandleAsync(new ListarProductosQuery(buscar, categoriaId, marcaId, filtroEstado, null, null, true), ct);
                return Results.File(libro, Exportacion.TipoExcel, Exportacion.NombreArchivo("inventario-valorizado", clock.GetUtcNow()));
            })
            .WithTags("Inventario")
            .RequirePermiso(Permisos.ProductosVerCostos)
            .WithSummary("Inventario valorizado en Excel: stock × costo promedio y a precio de venta, con totales (RF-REP-01)")
            .RequireRateLimiting(Limites.Archivos);

        app.MapPost("/api/v1/inventario/ajustes", async (AjusteRequest r, ClaimsPrincipal user,
                AjustarInventarioHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(new AjusteInventarioCommand(
                    r.ProductoId, r.SucursalId, r.CantidadFinal, r.Diferencia, r.Motivo, VerCostos(user)), ct)))
            .WithTags("Inventario")
            .RequirePermiso(Permisos.InventarioAjustar)
            .WithSummary("Ajuste manual con motivo: cantidad contada o diferencia (no deja stock negativo)");

        app.MapGet("/api/v1/inventario/sin-movimiento", async (int? dias, Guid? sucursalId, ClaimsPrincipal user,
                ProductosSinMovimientoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(dias, sucursalId, VerCostos(user), ct)))
            .WithTags("Inventario")
            .RequirePermiso(Permisos.ReportesVer)
            .WithSummary("Productos con stock sin ventas en los últimos N días (90 por defecto) o nunca; valor inmovilizado con permiso de costos (RF-REP-02)");

        app.MapGet("/api/v1/inventario/sin-movimiento/excel", async (int? dias, Guid? sucursalId, ClaimsPrincipal user,
                ExportarSinMovimientoHandler handler, TimeProvider clock, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(dias, sucursalId, VerCostos(user), ct);
                return result.IsSuccess
                    ? Results.File(result.Value, Exportacion.TipoExcel, Exportacion.NombreArchivo("inventario-quieto", clock.GetUtcNow()))
                    : result.Error!.ToProblem();
            })
            .WithTags("Inventario")
            .RequirePermiso(Permisos.ReportesVer)
            .WithSummary("Inventario quieto en Excel (RF-REP-02)")
            .RequireRateLimiting(Limites.Archivos);

        var conteos = app.MapGroup("/api/v1/inventario/conteos").WithTags("Inventario");

        conteos.MapPost("", async (ConteoRequest r, CrearConteoHandler handler, CancellationToken ct) =>
            {
                var alcance = Filtros.Enum<AlcanceConteo>(r.Alcance, "conteo.alcance", out var error);
                if (error is not null) return error;
                var result = await handler.HandleAsync(new CrearConteoCommand(
                    r.SucursalId, r.Nombre, alcance ?? AlcanceConteo.Total, r.CategoriaId, r.Ubicacion, r.Productos, r.AsignadoA), ct);
                return result.IsSuccess ? Results.Created($"/api/v1/inventario/conteos/{result.Value.Id}", result.Value) : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.InventarioAjustar)
            .WithSummary("Crea un conteo físico (alcance total, categoria, ubicacion o seleccion) y lo asigna; toma la foto del stock (RF-INV-06)");

        conteos.MapGet("", async (string? estado, ClaimsPrincipal user, ListarConteosHandler handler, CancellationToken ct) =>
            {
                var filtro = Filtros.Enum<EstadoConteo>(estado, "conteo.estado", out var error);
                return error ?? Results.Ok(await handler.HandleAsync(filtro, Supervisa(user), ct));
            })
            .RequirePermiso(Permisos.InventarioContar)
            .WithSummary("Conteos; quien cuenta ve solo los que tiene asignados");

        conteos.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ObtenerConteoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, Supervisa(user), ct)))
            .RequirePermiso(Permisos.InventarioContar)
            .WithSummary("Conteo con sus productos; el stock del sistema y las diferencias solo los ve quien aprueba");

        conteos.MapPut("/{id:guid}/cantidades", async (Guid id, List<CantidadContadaCommand> r, ClaimsPrincipal user,
                RegistrarConteoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r, Supervisa(user), ct)))
            .RequirePermiso(Permisos.InventarioContar)
            .WithSummary("Registra lo contado (por productoId o referencia); se puede corregir mientras esté abierto (RF-INV-07)");

        conteos.MapGet("/{id:guid}/excel", async (Guid id, ClaimsPrincipal user, ExportarConteoHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, Supervisa(user), ct);
                return result.IsSuccess
                    ? Results.File(result.Value.Libro, Exportacion.TipoExcel, $"conteo-{result.Value.Numero}.xlsx")
                    : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.InventarioContar)
            .WithSummary("Lista para contar en Excel, sin el stock del sistema (RF-INV-07)")
            .RequireRateLimiting(Limites.Archivos);

        conteos.MapPost("/{id:guid}/excel", async (Guid id, IFormFile archivo, ClaimsPrincipal user, ImportarConteoHandler handler,
                CancellationToken ct) =>
            {
                await using var stream = archivo.OpenReadStream();
                return Responder(await handler.HandleAsync(id, new ArchivoConteo(stream, archivo.FileName, archivo.Length), Supervisa(user), ct));
            })
            .RequirePermiso(Permisos.InventarioContar)
            .DisableAntiforgery() // API con token JWT: no usa cookies
            .RequireRateLimiting(Limites.Archivos)
            .WithSummary("Sube el Excel del conteo lleno (columnas Referencia y Cantidad contada; campo 'archivo') (RF-INV-07)");

        conteos.MapPost("/{id:guid}/terminar", async (Guid id, ClaimsPrincipal user, CambiarEstadoConteoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, CambiarEstadoConteoHandler.Accion.Terminar, Supervisa(user), ct)))
            .RequirePermiso(Permisos.InventarioContar)
            .WithSummary("Terminé de contar: pasa a revisión");

        conteos.MapPost("/{id:guid}/reabrir", async (Guid id, CambiarEstadoConteoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, CambiarEstadoConteoHandler.Accion.Reabrir, true, ct)))
            .RequirePermiso(Permisos.InventarioAjustar)
            .WithSummary("Devuelve el conteo para contar de nuevo");

        conteos.MapPost("/{id:guid}/cancelar", async (Guid id, CambiarEstadoConteoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, CambiarEstadoConteoHandler.Accion.Cancelar, true, ct)))
            .RequirePermiso(Permisos.InventarioAjustar)
            .WithSummary("Cancela el conteo sin ajustar nada");

        conteos.MapPost("/{id:guid}/aprobar", async (Guid id, AprobarConteoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.InventarioAjustar)
            .WithSummary("Aprueba las diferencias: cada una entra al kardex como ajuste de conteo (RF-INV-08)");

        return app;
    }

    private static bool VerCostos(ClaimsPrincipal user) => user.TienePermiso(Permisos.ProductosVerCostos);

    /// <summary>Quien aprueba conteos ve la foto del sistema y cualquier conteo.</summary>
    private static bool Supervisa(ClaimsPrincipal user) => user.TienePermiso(Permisos.InventarioAjustar);

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
