using System.Globalization;
using System.Security.Claims;
using Inventario.Api.Seguridad;
using Inventario.Caja.Application;
using Inventario.Calendario.Application;
using Inventario.Calendario.Domain;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;

namespace Inventario.Api.Endpoints;

internal static class CalendarioEndpoints
{
    public sealed record CategoriaRequest(string? Nombre, bool? Activa);

    /// <param name="DesdeCaja">Null = sale de la caja si el método es efectivo.</param>
    public sealed record GastoRequest(
        Guid CategoriaGastoId, string? Descripcion, decimal Valor, MetodoPago? MetodoPago, DateOnly? Fecha, bool? DesdeCaja, Guid? SucursalId);

    /// <param name="Tipo">Null = recurrente si trae frecuencia; si no, única.</param>
    public sealed record ObligacionRequest(
        string? Nombre, string? Descripcion, Guid CategoriaGastoId, Guid? ProveedorId, Guid? SucursalId, decimal MontoEstimado,
        TipoObligacion? Tipo, FrecuenciaObligacion? Frecuencia, DateOnly FechaInicio, DateOnly? FechaFin, int? DiasAviso,
        bool? NotificarWhatsapp)
    {
        public DatosObligacion ADatos() => new(
            Nombre, Descripcion, CategoriaGastoId, ProveedorId, SucursalId, MontoEstimado,
            Tipo ?? (Frecuencia is null ? TipoObligacion.Unica : TipoObligacion.Recurrente), Frecuencia, FechaInicio, FechaFin,
            DiasAviso ?? 3, NotificarWhatsapp ?? true);
    }

    public sealed record AjusteRequest(decimal? Monto, DateOnly? FechaVencimiento);

    public sealed record PagoRequest(decimal? MontoPagado, MetodoPago? MetodoPago, bool? DesdeCaja, DateOnly? FechaPago);

    public static IEndpointRouteBuilder MapCalendarioEndpoints(this IEndpointRouteBuilder app)
    {
        // ---------- Gastos (RF-CAJ-05, 06) ----------

        var gastos = app.MapGroup("/api/v1/gastos").WithTags("Gastos");

        gastos.MapGet("/categorias", async (bool? soloActivas, ListarCategoriasGastoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(soloActivas ?? false, ct)))
            .RequirePermiso(Permisos.GastosRegistrar)
            .WithSummary("Categorías de gasto; la primera vez se crean las de uso común (RF-CAJ-06)");

        gastos.MapPost("/categorias", async (CategoriaRequest r, GuardarCategoriaGastoHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(null, r.Nombre, r.Activa ?? true, ct);
                return result.IsSuccess ? Results.Created($"/api/v1/gastos/categorias/{result.Value.Id}", result.Value) : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.EmpresaConfigurar)
            .WithSummary("Crea una categoría de gasto");

        gastos.MapPut("/categorias/{id:guid}", async (Guid id, CategoriaRequest r, GuardarCategoriaGastoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.Nombre, r.Activa ?? true, ct)))
            .RequirePermiso(Permisos.EmpresaConfigurar)
            .WithSummary("Renombra o desactiva una categoría de gasto");

        gastos.MapPost("", async (GastoRequest r, RegistrarGastoHandler handler, CancellationToken ct) =>
            {
                var metodo = r.MetodoPago ?? MetodoPago.Efectivo;
                var result = await handler.HandleAsync(new GastoNuevo(
                    r.CategoriaGastoId, r.Descripcion, r.Valor, metodo, r.Fecha, r.DesdeCaja ?? metodo == MetodoPago.Efectivo, r.SucursalId), ct);
                return result.IsSuccess ? Results.Created($"/api/v1/gastos/{result.Value.Id}", result.Value) : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.GastosRegistrar)
            .WithSummary("Registra un gasto; en efectivo sale por defecto de la caja abierta (RF-CAJ-05)");

        gastos.MapGet("", async (DateOnly? desde, DateOnly? hasta, Guid? categoriaGastoId, string? metodoPago, int? pagina, int? tamano,
                ClaimsPrincipal user, ListarGastosHandler handler, CancellationToken ct) =>
            {
                var metodo = Filtros.Enum<MetodoPago>(metodoPago, "gasto.metodo_pago", out var error);
                return error ?? Responder(await handler.HandleAsync(
                    new GastosQuery(desde, hasta, categoriaGastoId, metodo, pagina, tamano, VerTodos(user)), ct));
            })
            .RequirePermiso(Permisos.GastosRegistrar)
            .WithSummary("Gastos con filtros y su total; el vendedor ve los suyos, el Dueño todos");

        gastos.MapGet("/excel", async (DateOnly? desde, DateOnly? hasta, Guid? categoriaGastoId, string? metodoPago,
                ClaimsPrincipal user, ExportarGastosHandler handler, TimeProvider clock, CancellationToken ct) =>
            {
                var metodo = Filtros.Enum<MetodoPago>(metodoPago, "gasto.metodo_pago", out var error);
                if (error is not null) return error;
                var result = await handler.HandleAsync(new GastosQuery(desde, hasta, categoriaGastoId, metodo, null, null, VerTodos(user)), ct);
                return result.IsSuccess ? Results.File(result.Value, Exportacion.TipoExcel, Exportacion.NombreArchivo("gastos", clock.GetUtcNow())) : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.GastosRegistrar)
            .WithSummary("Gastos en Excel con los mismos filtros y el total; el vendedor, solo los suyos (RF-REP-01)")
            .RequireRateLimiting(Limites.Archivos);

        gastos.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ObtenerGastoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, VerTodos(user), ct)))
            .RequirePermiso(Permisos.GastosRegistrar)
            .WithSummary("Detalle de un gasto");

        // ---------- Calendario de pagos (RF-CAL-01 a 04) ----------

        var calendario = app.MapGroup("/api/v1/calendario").WithTags("Calendario de pagos");

        calendario.MapGet("", async (DateOnly? desde, DateOnly? hasta, string? mes, CalendarioHandler handler, CancellationToken ct) =>
            {
                if (mes is not null)
                {
                    if (!DateOnly.TryParseExact($"{mes}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var primero))
                        return Results.Problem(statusCode: 400, title: "El mes debe venir como aaaa-mm.",
                            extensions: new Dictionary<string, object?> { ["code"] = "calendario.rango" });
                    desde = primero;
                    hasta = primero.AddMonths(1).AddDays(-1);
                }
                if (desde is null || hasta is null)
                    return Results.Problem(statusCode: 400, title: "Indique el mes (aaaa-mm) o desde y hasta.",
                        extensions: new Dictionary<string, object?> { ["code"] = "calendario.rango" });
                return Responder(await handler.HandleAsync(desde.Value, hasta.Value, ct));
            })
            .RequirePermiso(Permisos.CalendarioVer)
            .WithSummary("Vencimientos de un mes (mes=aaaa-mm) o de un rango, con totales pendiente, vencido y pagado (RF-CAL-02)");

        calendario.MapGet("/proximos", async (int? dias, ProximosPagosHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(dias, ct)))
            .RequirePermiso(Permisos.CalendarioVer)
            .WithSummary("Lo vencido sin pagar y lo que vence en los próximos días (30 por defecto)");

        var obligaciones = calendario.MapGroup("/obligaciones");

        obligaciones.MapGet("", async (bool? activa, Guid? proveedorId, ListarObligacionesHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(activa, proveedorId, ct)))
            .RequirePermiso(Permisos.CalendarioVer)
            .WithSummary("Obligaciones del negocio con su próximo vencimiento");

        obligaciones.MapGet("/{id:guid}", async (Guid id, ObtenerObligacionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.CalendarioVer)
            .WithSummary("Detalle de una obligación");

        obligaciones.MapPost("", async (ObligacionRequest r, CrearObligacionHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(r.ADatos(), ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/calendario/obligaciones/{result.Value.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.CalendarioGestionar)
            .WithSummary("Crea una obligación única o recurrente (RF-CAL-01)");

        obligaciones.MapPut("/{id:guid}", async (Guid id, ObligacionRequest r, ActualizarObligacionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.ADatos(), ct)))
            .RequirePermiso(Permisos.CalendarioGestionar)
            .WithSummary("Cambia la obligación; lo pagado, ajustado u omitido se conserva");

        obligaciones.MapPost("/{id:guid}/activar", async (Guid id, CambiarEstadoObligacionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, true, ct)))
            .RequirePermiso(Permisos.CalendarioGestionar)
            .WithSummary("Vuelve a generar vencimientos");

        obligaciones.MapPost("/{id:guid}/desactivar", async (Guid id, CambiarEstadoObligacionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, false, ct)))
            .RequirePermiso(Permisos.CalendarioGestionar)
            .WithSummary("Deja de generar vencimientos (lo ya pagado se conserva)");

        obligaciones.MapPut("/{id:guid}/ocurrencias/{fecha}", async (Guid id, DateOnly fecha, AjusteRequest r,
                AjustarOcurrenciaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, fecha, r.Monto, r.FechaVencimiento, ct)))
            .RequirePermiso(Permisos.CalendarioGestionar)
            .WithSummary("Ajusta el monto o la fecha de UNA ocurrencia ({fecha} = la fecha original) (RF-CAL-03)");

        obligaciones.MapPost("/{id:guid}/ocurrencias/{fecha}/pagar", async (Guid id, DateOnly fecha, PagoRequest r,
                PagarOcurrenciaHandler handler, CancellationToken ct) =>
            {
                var metodo = r.MetodoPago ?? MetodoPago.Transferencia;
                return Responder(await handler.HandleAsync(id, fecha, new PagoOcurrenciaCommand(
                    r.MontoPagado, metodo, r.DesdeCaja ?? metodo == MetodoPago.Efectivo, r.FechaPago), ct));
            })
            .RequirePermiso(Permisos.CalendarioGestionar)
            .WithSummary("Marca la ocurrencia como pagada y registra el gasto en el flujo de caja (RF-CAL-04)");

        obligaciones.MapPost("/{id:guid}/ocurrencias/{fecha}/omitir", async (Guid id, DateOnly fecha,
                OmitirOcurrenciaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, fecha, ct)))
            .RequirePermiso(Permisos.CalendarioGestionar)
            .WithSummary("Esta vez no se paga: la ocurrencia queda omitida");

        return app;
    }

    /// <summary>El vendedor ve sus gastos; quien supervisa cajas (Dueño) ve todos.</summary>
    private static bool VerTodos(ClaimsPrincipal user) => user.TienePermiso(Permisos.CajaSupervisar);

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
