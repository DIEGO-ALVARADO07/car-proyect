using System.Security.Claims;
using Inventario.Api.Seguridad;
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
