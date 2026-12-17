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
            .WithSummary("Kardex del producto en Excel con los mismos filtros (RF-REP-01)");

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
            .WithSummary("Inventario valorizado en Excel: stock × costo promedio y a precio de venta, con totales (RF-REP-01)");

        app.MapPost("/api/v1/inventario/ajustes", async (AjusteRequest r, ClaimsPrincipal user,
                AjustarInventarioHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(new AjusteInventarioCommand(
                    r.ProductoId, r.SucursalId, r.CantidadFinal, r.Diferencia, r.Motivo, VerCostos(user)), ct)))
            .WithTags("Inventario")
            .RequirePermiso(Permisos.InventarioAjustar)
            .WithSummary("Ajuste manual con motivo: cantidad contada o diferencia (no deja stock negativo)");

        return app;
    }

    private static bool VerCostos(ClaimsPrincipal user) => user.TienePermiso(Permisos.ProductosVerCostos);

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
