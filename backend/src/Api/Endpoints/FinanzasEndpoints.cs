using Inventario.Api.Seguridad;
using Inventario.Finanzas.Application;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Endpoints;

internal static class FinanzasEndpoints
{
    private const string TipoExcel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static IEndpointRouteBuilder MapFinanzasEndpoints(this IEndpointRouteBuilder app)
    {
        var finanzas = app.MapGroup("/api/v1/finanzas").WithTags("Finanzas").RequirePermiso(Permisos.FinanzasVer);

        finanzas.MapGet("/panel", async (string? periodo, DateOnly? fecha, DateOnly? desde, DateOnly? hasta, Guid? sucursalId,
                PanelFinanzasHandler handler, CancellationToken ct) =>
            {
                var filtro = Filtros.Enum<Periodo>(periodo, "finanzas.periodo", out var error);
                if (error is not null) return error;
                var result = await handler.HandleAsync(new PanelQuery(filtro, fecha, desde, hasta, sucursalId), ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .WithSummary("Panel del Dueño (periodo=dia|semana|mes con fecha, o desde y hasta): ventas, margen, gastos, utilidad, abonos y flujo, con desgloses y comparación con el periodo anterior (RF-FIN-01 a 03)");

        finanzas.MapGet("/flujo-caja/excel", async (string? periodo, DateOnly? fecha, DateOnly? desde, DateOnly? hasta, Guid? sucursalId,
                ExportarFlujoCajaHandler handler, CancellationToken ct) =>
            {
                var filtro = Filtros.Enum<Periodo>(periodo, "finanzas.periodo", out var error);
                if (error is not null) return error;
                var result = await handler.HandleAsync(new PanelQuery(filtro, fecha, desde, hasta, sucursalId), ct);
                return result.IsSuccess ? Results.File(result.Value.Contenido, TipoExcel, result.Value.Nombre) : result.Error!.ToProblem();
            })
            .WithSummary("Flujo de caja del periodo en Excel: resumen, por día y cada movimiento de dinero (RF-FIN-06)")
            .RequireRateLimiting(Limites.Archivos);

        return app;
    }
}
