using System.Security.Claims;
using Inventario.Api.Seguridad;
using Inventario.Compras.Application;
using Inventario.Compras.Domain;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Microsoft.AspNetCore.Mvc;

namespace Inventario.Api.Endpoints;

internal static class ComprasEndpoints
{
    private const string TipoExcel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public sealed record ExportarFaltantesRequest(
        Guid? SucursalId, Guid? ProveedorId, string? Proveedor, Guid? CategoriaId, Guid? MarcaId, List<Guid>? ProductoIds);

    public sealed record SeleccionRequest(Guid ProductoId, decimal? Cantidad, Guid? ProveedorId);

    public sealed record DesdeFaltantesRequest(Guid? SucursalId, List<SeleccionRequest>? Productos);

    public sealed record LineaOrdenRequest(Guid ProductoId, decimal Cantidad, decimal? CostoUnitario);

    public sealed record OrdenRequest(Guid ProveedorId, Guid? SucursalId, DateOnly? FechaEsperada, string? Notas, List<LineaOrdenRequest>? Lineas);

    public sealed record EditarOrdenRequest(DateOnly? FechaEsperada, string? Notas, List<LineaOrdenRequest>? Lineas);

    public sealed record LineaRecepcionRequest(
        Guid? ProductoId, decimal Cantidad, decimal? CostoUnitario, decimal? PrecioVentaNuevo, string? ReferenciaProveedor, bool? Incluida,
        string? DescripcionFactura);

    public sealed record RecepcionRequest(
        Guid ProveedorId, Guid? OrdenCompraId, Guid? SucursalId, DateOnly? Fecha, string? NumeroFacturaProveedor,
        DateOnly? FechaFactura, string? Notas, List<LineaRecepcionRequest>? Lineas, decimal? TotalFactura);

    public sealed record RevisionRequest(
        string? NumeroFacturaProveedor, DateOnly? FechaFactura, string? Notas, List<LineaRecepcionRequest>? Lineas, decimal? TotalFactura);

    public static IEndpointRouteBuilder MapComprasEndpoints(this IEndpointRouteBuilder app)
    {
        var compras = app.MapGroup("/api/v1/compras").WithTags("Compras").RequirePermiso(Permisos.ComprasGestionar);

        // ---------- Faltantes ----------

        compras.MapGet("/faltantes", async (Guid? sucursalId, Guid? proveedorId, string? proveedor, Guid? categoriaId, Guid? marcaId,
                bool? agrupado, ClaimsPrincipal user, ListarFaltantesHandler lista, FaltantesPorProveedorHandler grupos, CancellationToken ct) =>
            {
                var query = new FaltantesQuery(sucursalId, proveedorId, proveedor, categoriaId, marcaId, null, VerCostos(user));
                return agrupado == true ? Responder(await grupos.HandleAsync(query, ct)) : Responder(await lista.HandleAsync(query, ct));
            })
            .WithSummary("Productos con stock en o por debajo del mínimo y cantidad sugerida; agrupado=true los agrupa por proveedor (RF-COM-01, 02)");

        compras.MapGet("/faltantes/excel", async (Guid? sucursalId, Guid? proveedorId, string? proveedor, Guid? categoriaId, Guid? marcaId,
                ClaimsPrincipal user, ExportarFaltantesHandler handler, CancellationToken ct) =>
                Archivo(await handler.HandleAsync(new FaltantesQuery(sucursalId, proveedorId, proveedor, categoriaId, marcaId, null, VerCostos(user)), ct)))
            .WithSummary("Excel de los faltantes filtrados, con código y referencia del proveedor (RF-COM-03)")
            .RequireRateLimiting(Limites.Archivos);

        compras.MapPost("/faltantes/excel", async (ExportarFaltantesRequest r, ClaimsPrincipal user, ExportarFaltantesHandler handler, CancellationToken ct) =>
                Archivo(await handler.HandleAsync(new FaltantesQuery(
                    r.SucursalId, r.ProveedorId, r.Proveedor, r.CategoriaId, r.MarcaId, r.ProductoIds, VerCostos(user)), ct)))
            .WithSummary("Excel solo de los faltantes seleccionados (RF-COM-03)")
            .RequireRateLimiting(Limites.Archivos);

        // ---------- Órdenes de compra ----------

        compras.MapPost("/ordenes/desde-faltantes", async (DesdeFaltantesRequest r, OrdenesDesdeFaltantesHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(
                    [.. (r.Productos ?? []).Select(p => new SeleccionFaltante(p.ProductoId, p.Cantidad, p.ProveedorId))], r.SucursalId, ct);
                return result.IsSuccess ? Results.Created("/api/v1/compras/ordenes", result.Value) : result.Error!.ToProblem();
            })
            .WithSummary("Genera una orden por proveedor con los faltantes seleccionados (RF-COM-04)");

        compras.MapPost("/ordenes", async (OrdenRequest r, CrearOrdenHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new CrearOrdenCommand(
                    r.ProveedorId, r.SucursalId, r.FechaEsperada, r.Notas, Lineas(r.Lineas)), ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/compras/ordenes/{result.Value.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .WithSummary("Crea una orden de compra a un proveedor (queda en borrador)");

        compras.MapGet("/ordenes", async (Guid? proveedorId, string? estado, DateOnly? desde, DateOnly? hasta, int? pagina, int? tamano,
                ListarOrdenesHandler handler, CancellationToken ct) =>
            {
                var filtro = Filtros.Enum<EstadoOrdenCompra>(estado, "orden_compra.estado", out var error);
                return error ?? Results.Ok(await handler.HandleAsync(new OrdenesQuery(proveedorId, filtro, desde, hasta, pagina, tamano), ct));
            })
            .WithSummary("Órdenes de compra con filtros, la más reciente primero");

        compras.MapGet("/ordenes/{id:guid}", async (Guid id, ObtenerOrdenHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Orden con sus líneas: pedido, recibido y pendiente");

        compras.MapPut("/ordenes/{id:guid}", async (Guid id, EditarOrdenRequest r, EditarOrdenHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, new EditarOrdenCommand(r.FechaEsperada, r.Notas, Lineas(r.Lineas)), ct)))
            .WithSummary("Edita una orden en borrador");

        compras.MapPost("/ordenes/{id:guid}/enviada", async (Guid id, CambiarEstadoOrdenHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, AccionOrden.MarcarEnviada, ct)))
            .WithSummary("Marca la orden como enviada al proveedor (RF-COM-05)");

        compras.MapPost("/ordenes/{id:guid}/cancelar", async (Guid id, CambiarEstadoOrdenHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, AccionOrden.Cancelar, ct)))
            .WithSummary("Cancela la orden si todavía no ha llegado nada");

        compras.MapGet("/ordenes/{id:guid}/excel", async (Guid id, ClaimsPrincipal user, ExportarOrdenHandler handler, CancellationToken ct) =>
                Archivo(await handler.HandleAsync(id, VerCostos(user), ct)))
            .WithSummary("La orden en Excel para enviársela al proveedor (RF-COM-05)")
            .RequireRateLimiting(Limites.Archivos);

        // ---------- Recepciones ----------

        compras.MapPost("/recepciones", async (RecepcionRequest r, CrearRecepcionHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new CrearRecepcionCommand(
                    r.ProveedorId, r.OrdenCompraId, r.SucursalId, r.Fecha, r.NumeroFacturaProveedor, r.FechaFactura, r.Notas,
                    r.Lineas is null ? null : LineasRecepcion(r.Lineas), r.TotalFactura), ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/compras/recepciones/{result.Value.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .WithSummary("Carga una recepción en revisión (con o sin orden); todavía no cambia stock ni precios (RF-COM-06, RN-27)");

        compras.MapPost("/recepciones/factura-pdf", async (IFormFile archivo, [FromForm] Guid proveedorId, [FromForm] Guid? sucursalId,
                [FromForm] Guid? ordenCompraId, CargarFacturaPdfHandler handler, CancellationToken ct) =>
            {
                if (archivo.Length > CargarFacturaPdfHandler.MaxBytes)
                    return ComprasErrores.Archivo("El archivo está vacío o supera 10 MB.").ToProblem();
                using var memoria = new MemoryStream((int)archivo.Length);
                await archivo.CopyToAsync(memoria, ct);
                var result = await handler.HandleAsync(
                    new CargarFacturaPdfCommand(proveedorId, sucursalId, ordenCompraId, memoria.ToArray(), archivo.FileName), ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/compras/recepciones/{result.Value.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .DisableAntiforgery() // API con token JWT: no usa cookies
            .RequireRateLimiting(Limites.Archivos)
            .WithSummary("Carga la factura PDF del proveedor (campos 'archivo' y 'proveedorId'): la lee y deja la recepción en revisión con el PDF guardado (RF-COM-08 a 12)");

        compras.MapGet("/recepciones", async (Guid? proveedorId, string? estado, DateOnly? desde, DateOnly? hasta, string? factura,
                int? pagina, int? tamano, ListarRecepcionesHandler handler, CancellationToken ct) =>
            {
                var filtro = Filtros.Enum<EstadoRecepcion>(estado, "recepcion.estado", out var error);
                return error ?? Results.Ok(await handler.HandleAsync(
                    new RecepcionesQuery(proveedorId, filtro, desde, hasta, factura, pagina, tamano), ct));
            })
            .WithSummary("Recepciones con filtros, con su fecha de pago");

        compras.MapGet("/recepciones/{id:guid}", async (Guid id, ObtenerRecepcionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Pantalla de revisión: líneas con costo de la factura, costo promedio y precio de venta vigente (RF-COM-10)");

        compras.MapPut("/recepciones/{id:guid}", async (Guid id, RevisionRequest r, RevisarRecepcionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, new RevisarRecepcionCommand(
                    r.NumeroFacturaProveedor, r.FechaFactura, r.Notas, LineasRecepcion(r.Lineas), r.TotalFactura), ct)))
            .WithSummary("Corrige la recepción en revisión: cantidades, costos, precio de venta y líneas que no llegaron (RF-COM-10)");

        compras.MapGet("/recepciones/{id:guid}/factura-pdf", async (Guid id, DescargarFacturaPdfHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, ct);
                return result.IsSuccess
                    ? Results.File(result.Value.Contenido, "application/pdf", result.Value.Nombre)
                    : result.Error!.ToProblem();
            })
            .WithSummary("El PDF original de la factura del proveedor (RF-COM-12)");

        compras.MapPost("/recepciones/{id:guid}/confirmar", async (Guid id, ConfirmarRecepcionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Guardar: suma stock, actualiza costo promedio, precio y costo del proveedor, y fija la fecha de pago (RF-COM-06, RN-28, RN-30)");

        compras.MapPost("/recepciones/{id:guid}/descartar", async (Guid id, DescartarRecepcionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Descarta la recepción en revisión sin dejar ningún efecto (RN-27)");

        return app;
    }

    private static List<LineaOrdenCommand> Lineas(List<LineaOrdenRequest>? lineas) =>
        [.. (lineas ?? []).Select(l => new LineaOrdenCommand(l.ProductoId, l.Cantidad, l.CostoUnitario))];

    private static List<LineaRecepcionCommand> LineasRecepcion(List<LineaRecepcionRequest>? lineas) =>
        [.. (lineas ?? []).Select(l => new LineaRecepcionCommand(
            l.ProductoId, l.Cantidad, l.CostoUnitario, l.PrecioVentaNuevo, l.ReferenciaProveedor, l.Incluida, l.DescripcionFactura))];

    private static bool VerCostos(ClaimsPrincipal user) => user.TienePermiso(Permisos.ProductosVerCostos);

    private static IResult Archivo(Result<ArchivoDto> result) =>
        result.IsSuccess ? Results.File(result.Value.Contenido, TipoExcel, result.Value.Nombre) : result.Error!.ToProblem();

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
