using Inventario.Api.Seguridad;
using Inventario.Importacion.Application;
using Inventario.Importacion.Domain;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Endpoints;

internal static class ImportacionEndpoints
{
    public sealed record AccionDuplicadosRequest(string Accion, List<int>? Filas);

    public static IEndpointRouteBuilder MapImportacionEndpoints(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/api/v1/importaciones").WithTags("Importación")
            .RequirePermiso(Permisos.InventarioImportar);

        grupo.MapGet("/plantilla", async (DescargarPlantillaHandler handler, CancellationToken ct) =>
            {
                var archivo = await handler.HandleAsync(ct);
                return Results.File(archivo.Contenido, Exportacion.TipoExcel, archivo.Nombre);
            })
            .WithSummary("Plantilla .xlsx con las columnas de la plantilla de industria, instrucciones y ejemplos");

        grupo.MapPost("/", async (IFormFile archivo, Guid? sucursalId, SubirImportacionHandler handler, CancellationToken ct) =>
            {
                await using var stream = archivo.OpenReadStream();
                var resultado = await handler.HandleAsync(
                    new SubirImportacionCommand(stream, archivo.FileName, archivo.Length, sucursalId), ct);
                return Responder(resultado, v => $"/api/v1/importaciones/{v.Id}");
            })
            .DisableAntiforgery() // API con token JWT: no usa cookies
            .RequireRateLimiting(Limites.Archivos)
            .WithSummary("Subir el Excel (campo 'archivo'): valida fila por fila y deja la vista previa, sin guardar nada");

        grupo.MapGet("/", async (int? pagina, int? tamano, ListarImportacionesHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(pagina, tamano, ct)))
            .WithSummary("Historial de importaciones");

        grupo.MapGet("/{id:guid}", async (Guid id, ObtenerImportacionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Resumen: filas ok, pendientes, duplicadas y con error; proveedores que no existen");

        grupo.MapGet("/{id:guid}/filas", async (Guid id, string? resultado, int? pagina, int? tamano,
                ListarFilasHandler handler, CancellationToken ct) =>
            {
                var filtro = Filtros.Enum<ResultadoFila>(resultado, "importacion.resultado", out var error);
                if (error is not null) return error;
                return Responder(await handler.HandleAsync(id, filtro, pagina, tamano, ct));
            })
            .WithSummary("Filas de la vista previa (filtro opcional por resultado)");

        grupo.MapPut("/{id:guid}/duplicados", async (Guid id, AccionDuplicadosRequest r,
                ElegirAccionDuplicadosHandler handler, CancellationToken ct) =>
            {
                var accion = Filtros.Enum<AccionDuplicado>(r.Accion, "importacion.accion", out var error);
                if (error is not null) return error;
                return accion is null
                    ? AppError.Validation("importacion.accion", "Indique la acción: omitir, actualizar o crear_nuevo.").ToProblem()
                    : Responder(await handler.HandleAsync(id, new AccionDuplicadosCommand(accion.Value, r.Filas), ct));
            })
            .WithSummary("Qué hacer con las duplicadas: omitir, actualizar o crear_nuevo (todas, o las filas indicadas)");

        grupo.MapPost("/{id:guid}/revalidar", async (Guid id, RevalidarImportacionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Validar de nuevo (por ejemplo, después de crear los proveedores que faltaban)");

        grupo.MapPost("/{id:guid}/confirmar", async (Guid id, ConfirmarImportacionHandler handler, CancellationToken ct) =>
            {
                var resultado = await handler.HandleAsync(id, ct);
                return resultado.IsSuccess ? Results.Accepted($"/api/v1/importaciones/{id}", resultado.Value) : resultado.Error!.ToProblem();
            })
            .WithSummary("Guardar en segundo plano: crea o actualiza productos y registra la carga inicial en el kardex. Responde de inmediato; el avance se consulta en la importación (filasProcesadas de totalFilas)");

        grupo.MapPost("/{id:guid}/cancelar", async (Guid id, CancelarImportacionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Descartar la importación sin guardar nada");

        grupo.MapGet("/{id:guid}/reporte", async (Guid id, ReporteImportacionHandler handler, CancellationToken ct) =>
            {
                var resultado = await handler.HandleAsync(id, ct);
                return resultado.IsSuccess
                    ? Results.File(resultado.Value.Contenido, Exportacion.TipoExcel, resultado.Value.Nombre)
                    : resultado.Error!.ToProblem();
            })
            .WithSummary("Excel con las filas con problemas y el motivo");

        return app;
    }
}
