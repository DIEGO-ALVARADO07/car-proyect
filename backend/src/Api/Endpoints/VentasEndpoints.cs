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

    /// <param name="Tipo">contado (crédito llega con la Cartera). Por defecto contado.</param>
    public sealed record VentaRequest(
        TipoVenta? Tipo,
        Guid? ClienteId,
        ClienteRequest? Cliente,
        List<LineaRequest>? Lineas,
        decimal? DescuentoGeneral,
        List<PagoRequest>? Pagos,
        string? Notas);

    public sealed record AnularRequest(string? Motivo);

    public sealed record FacturacionRequest(string? NumeroFactura);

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
                    r.Notas, user.TienePermiso(Permisos.VentasDescuentoLibre), VerCostos(user)), ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/ventas/{result.Value.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Registra una venta de contado: descuenta stock y entra a la caja (RF-VEN-01 a 09)");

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

        return app;
    }

    /// <summary>El vendedor ve sus ventas; quien supervisa cajas (Dueño) ve las de todos.</summary>
    private static bool VerTodas(ClaimsPrincipal user) => user.TienePermiso(Permisos.CajaSupervisar);

    private static bool VerCostos(ClaimsPrincipal user) => user.TienePermiso(Permisos.ProductosVerCostos);

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
