using System.Security.Claims;
using Inventario.Api.Seguridad;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Inventario.Ventas.Application;
using Inventario.Ventas.Domain;

namespace Inventario.Api.Endpoints;

internal static class VentasEndpoints
{
    public sealed record LineaRequest(Guid ProductoId, decimal Cantidad, decimal? Descuento);

    public sealed record PagoRequest(MetodoPago MetodoPago, decimal Valor, string? Referencia);

    public sealed record ClienteRequest(
        TipoDocumento? TipoDocumento,
        string NumeroDocumento,
        string Nombre,
        string? Telefono,
        string? Whatsapp,
        string? Email,
        string? Direccion,
        string? Ciudad,
        bool AutorizaDatos,
        bool AutorizaWhatsapp,
        string? Notas)
    {
        public DatosCliente ADatos() => new(
            TipoDocumento ?? Ventas.Domain.TipoDocumento.Cc, NumeroDocumento, Nombre, Telefono, Whatsapp, Email,
            Direccion, Ciudad, AutorizaDatos, AutorizaWhatsapp, Notas);
    }

    public sealed record CreditoRequest(int NumeroCuotas, FrecuenciaCuotas? Frecuencia, DateOnly FechaPrimerVencimiento);

    /// <param name="Tipo">contado (por defecto) o credito.</param>
    /// <param name="Pagos">Contado: los pagos. Crédito: la cuota inicial (opcional).</param>
    /// <param name="Credito">Solo en crédito: número de cuotas, frecuencia y primer vencimiento (RF-CAR-01).</param>
    public sealed record VentaRequest(
        TipoVenta? Tipo,
        Guid? ClienteId,
        ClienteRequest? Cliente,
        List<LineaRequest>? Lineas,
        decimal? DescuentoGeneral,
        List<PagoRequest>? Pagos,
        string? Notas,
        CreditoRequest? Credito);

    public sealed record CreditoClienteRequest(bool? CreditoHabilitado, decimal? CupoCredito);

    public sealed record RechazoRequest(string? Motivo);

    public sealed record AnularRequest(string? Motivo);

    public sealed record FacturacionRequest(string? NumeroFactura);

    public sealed record DevolucionRequest(string? Motivo, bool? ReintegraStock, string? MetodoReembolso, List<LineaDevolucionCommand>? Lineas);

    public static IEndpointRouteBuilder MapVentasEndpoints(this IEndpointRouteBuilder app)
    {
        var ventas = app.MapGroup("/api/v1/ventas").WithTags("Ventas");

        ventas.MapPost("", async (VentaRequest r, ClaimsPrincipal user, RegistrarVentaHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new RegistrarVentaCommand(
                    r.Tipo ?? TipoVenta.Contado, r.ClienteId, r.Cliente?.ADatos(),
                    [.. (r.Lineas ?? []).Select(l => new LineaVentaCommand(l.ProductoId, l.Cantidad, l.Descuento))],
                    r.DescuentoGeneral,
                    [.. (r.Pagos ?? []).Select(p => new PagoVentaCommand(p.MetodoPago, p.Valor, p.Referencia))],
                    r.Notas, user.TienePermiso(Permisos.VentasDescuentoLibre), VerCostos(user),
                    r.Credito is { } c ? new PlanCreditoCommand(c.NumeroCuotas, c.Frecuencia ?? FrecuenciaCuotas.Mensual, c.FechaPrimerVencimiento) : null,
                    user.TienePermiso(Permisos.CarteraAprobar)), ct);
                if (!result.IsSuccess) return result.Error!.ToProblem();
                return result.Value.Venta is { } venta
                    ? Results.Created($"/api/v1/ventas/{venta.Id}", venta)
                    : Results.Accepted($"/api/v1/solicitudes-credito/{result.Value.Solicitud!.Id}", result.Value.Solicitud);
            })
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Registra una venta de contado o a crédito (RF-VEN-01 a 09). 201 = venta; 202 = solicitud de crédito al Dueño (RF-CAR-15)");

        ventas.MapGet("", async (DateTimeOffset? desde, DateTimeOffset? hasta, Guid? vendedorId, string? tipo, Guid? clienteId,
                string? estado, string? facturacion, bool? requiereFacturaElectronica, string? numero, int? pagina, int? tamano,
                ClaimsPrincipal user, ListarVentasHandler handler, CancellationToken ct) =>
            {
                var filtroTipo = Filtros.Enum<TipoVenta>(tipo, "venta.tipo", out var error);
                if (error is not null) return error;
                var filtroEstado = Filtros.Enum<EstadoVenta>(estado, "venta.estado", out error);
                if (error is not null) return error;
                var filtroFacturacion = Filtros.Enum<EstadoFacturacion>(facturacion, "venta.facturacion", out error);
                if (error is not null) return error;

                return Responder(await handler.HandleAsync(new VentasQuery(
                    desde, hasta, vendedorId, filtroTipo, clienteId, filtroEstado, filtroFacturacion,
                    requiereFacturaElectronica, numero, pagina, tamano, VerTodas(user)), ct));
            })
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Historial de ventas con filtros; facturacion=por_facturar es la bandeja por facturar (RF-VEN-14)");

        ventas.MapPost("/{id:guid}/devoluciones", async (Guid id, DevolucionRequest r, RegistrarDevolucionHandler handler,
                CancellationToken ct) =>
            {
                var metodo = Filtros.Enum<MetodoPago>(r.MetodoReembolso, "devolucion.metodo", out var error);
                if (error is not null) return error;
                var result = await handler.HandleAsync(id, new DevolucionCommand(r.Motivo, r.ReintegraStock ?? true, metodo, r.Lineas), ct);
                return result.IsSuccess ? Results.Created($"/api/v1/ventas/{id}/devoluciones", result.Value) : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.VentasAnular)
            .WithSummary("Devolución parcial o total (líneas y cantidades), con o sin reingreso al stock; reembolsa por la caja o baja el crédito (RF-VEN-13)");

        ventas.MapGet("/{id:guid}/devoluciones", async (Guid id, ClaimsPrincipal user, ListarDevolucionesHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, VerTodas(user), ct)))
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Devoluciones de la venta (el vendedor, solo de las suyas)");

        ventas.MapGet("/excel", async (DateTimeOffset? desde, DateTimeOffset? hasta, Guid? vendedorId, string? tipo, Guid? clienteId,
                string? estado, string? facturacion, bool? requiereFacturaElectronica, string? numero,
                ClaimsPrincipal user, ExportarVentasHandler handler, TimeProvider clock, CancellationToken ct) =>
            {
                var filtroTipo = Filtros.Enum<TipoVenta>(tipo, "venta.tipo", out var error);
                if (error is not null) return error;
                var filtroEstado = Filtros.Enum<EstadoVenta>(estado, "venta.estado", out error);
                if (error is not null) return error;
                var filtroFacturacion = Filtros.Enum<EstadoFacturacion>(facturacion, "venta.facturacion", out error);
                if (error is not null) return error;
                var result = await handler.HandleAsync(new VentasQuery(desde, hasta, vendedorId, filtroTipo, clienteId, filtroEstado,
                    filtroFacturacion, requiereFacturaElectronica, numero, null, null, VerTodas(user)), ct);
                return result.IsSuccess ? Results.File(result.Value, Exportacion.TipoExcel, Exportacion.NombreArchivo("ventas", clock.GetUtcNow())) : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Ventas en Excel con los mismos filtros del historial; el vendedor, solo las suyas (RF-REP-01)")
            .RequireRateLimiting(Limites.Archivos);

        ventas.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ObtenerVentaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, VerTodas(user), VerCostos(user), ct)))
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Detalle de la venta para facturar a mano (RF-VEN-10)");

        ventas.MapPost("/{id:guid}/anular", async (Guid id, AnularRequest r, ClaimsPrincipal user,
                AnularVentaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.Motivo, VerCostos(user), ct)))
            .RequirePermiso(Permisos.VentasAnular)
            .WithSummary("Anula la venta con motivo: devuelve el stock y el dinero sale de la caja (RF-VEN-12)");

        ventas.MapPut("/{id:guid}/facturacion", async (Guid id, FacturacionRequest r, ClaimsPrincipal user,
                FacturarVentaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.NumeroFactura, VerCostos(user), ct)))
            .RequirePermiso(Permisos.VentasFacturacion)
            .WithSummary("Registra el n.º de la factura emitida a mano y marca la venta como facturada (RF-VEN-11)");

        var clientes = app.MapGroup("/api/v1/clientes").WithTags("Clientes").RequirePermiso(Permisos.VentasRegistrar);

        clientes.MapGet("", async (string? q, int? pagina, int? tamano, BuscarClientesHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(q, pagina, tamano, ct)))
            .WithSummary("Busca clientes por documento o nombre");

        clientes.MapGet("/{id:guid}", async (Guid id, ObtenerClienteHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Datos de un cliente");

        clientes.MapPost("", async (ClienteRequest r, CrearClienteHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(r.ADatos(), ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/clientes/{result.Value.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .WithSummary("Crea un cliente (documento único en la empresa)");

        clientes.MapPut("/{id:guid}", async (Guid id, ClienteRequest r, ActualizarClienteHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.ADatos(), ct)))
            .WithSummary("Actualiza los datos y autorizaciones de un cliente");

        clientes.MapPut("/{id:guid}/credito", async (Guid id, CreditoClienteRequest r, ClaimsPrincipal user,
                ConfigurarCreditoClienteHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.CreditoHabilitado, r.CupoCredito, user.TienePermiso(Permisos.CarteraAprobar), ct)))
            .RequirePermiso(Permisos.CarteraGestionar)
            .WithSummary("Habilita o deshabilita el crédito del cliente y fija su cupo; 0 = sin tope (RF-CAR-19)");

        var solicitudes = app.MapGroup("/api/v1/solicitudes-credito").WithTags("Solicitudes de crédito");

        solicitudes.MapGet("", async (string? estado, Guid? clienteId, int? pagina, int? tamano, ClaimsPrincipal user,
                ListarSolicitudesCreditoHandler handler, CancellationToken ct) =>
            {
                var filtroEstado = Filtros.Enum<EstadoSolicitudCredito>(estado, "solicitud.estado", out var error);
                if (error is not null) return error;
                return Responder(await handler.HandleAsync(
                    new SolicitudesQuery(filtroEstado, clienteId, pagina, tamano, user.TienePermiso(Permisos.CarteraAprobar)), ct));
            })
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Solicitudes de crédito: el Dueño ve todas; el vendedor, las suyas (RF-CAR-16)");

        solicitudes.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ObtenerSolicitudCreditoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, user.TienePermiso(Permisos.CarteraAprobar), ct)))
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Detalle de la solicitud: cliente, carrito y plan");

        solicitudes.MapPost("/{id:guid}/aprobar", async (Guid id, ClaimsPrincipal user, AprobarSolicitudCreditoHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, VerCostos(user), ct);
                return result.IsSuccess ? Results.Created($"/api/v1/ventas/{result.Value.Id}", result.Value) : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.CarteraAprobar)
            .WithSummary("Aprueba: registra la venta a crédito y habilita al cliente (RF-CAR-16)");

        solicitudes.MapPost("/{id:guid}/rechazar", async (Guid id, RechazoRequest r, RechazarSolicitudCreditoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.Motivo, ct)))
            .RequirePermiso(Permisos.CarteraAprobar)
            .WithSummary("Rechaza la solicitud con motivo; no queda venta (RF-CAR-16)");

        solicitudes.MapPost("/{id:guid}/cancelar", async (Guid id, ClaimsPrincipal user, CancelarSolicitudCreditoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, user.TienePermiso(Permisos.CarteraAprobar), ct)))
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("El vendedor retira su solicitud pendiente");

        return app;
    }

    /// <summary>El vendedor ve sus ventas; quien supervisa cajas (Dueño) ve las de todos.</summary>
    private static bool VerTodas(ClaimsPrincipal user) => user.TienePermiso(Permisos.CajaSupervisar);

    private static bool VerCostos(ClaimsPrincipal user) => user.TienePermiso(Permisos.ProductosVerCostos);

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
