using System.Security.Claims;
using Inventario.Api.Seguridad;
using Inventario.Caja.Application;
using Inventario.Caja.Domain;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;

namespace Inventario.Api.Endpoints;

internal static class CajaEndpoints
{
    /// <param name="SucursalId">Null = sucursal principal.</param>
    public sealed record AbrirRequest(Guid? SucursalId, decimal MontoApertura);

    /// <param name="Tipo">retiro o ingreso_otro.</param>
    /// <param name="Valor">Siempre positivo.</param>
    public sealed record MovimientoRequest(TipoMovimientoCaja Tipo, MetodoPago? MetodoPago, decimal Valor, string? Descripcion);

    public sealed record CerrarRequest(decimal EfectivoContado, string? Justificacion);

    public static IEndpointRouteBuilder MapCajaEndpoints(this IEndpointRouteBuilder app)
    {
        var sesiones = app.MapGroup("/api/v1/caja/sesiones").WithTags("Caja").RequirePermiso(Permisos.CajaOperar);

        sesiones.MapPost("", async (AbrirRequest r, AbrirCajaHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new AbrirCajaCommand(r.SucursalId, r.MontoApertura), ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/caja/sesiones/{result.Value.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .WithSummary("Abre la caja del vendedor con el monto inicial (RF-CAJ-01)");

        sesiones.MapGet("/actual", async (ClaimsPrincipal user, ObtenerSesionCajaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(null, VerTodas(user), ct)))
            .WithSummary("La caja abierta del usuario, con su libro y totales");

        sesiones.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ObtenerSesionCajaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, VerTodas(user), ct)))
            .WithSummary("Una sesión de caja con su libro y totales (el vendedor solo ve las suyas)");

        sesiones.MapGet("", async (Guid? usuarioId, Guid? sucursalId, string? estado, DateTimeOffset? desde, DateTimeOffset? hasta,
                int? pagina, int? tamano, ClaimsPrincipal user, ListarSesionesCajaHandler handler, CancellationToken ct) =>
            {
                var filtroEstado = Filtros.Enum<EstadoSesionCaja>(estado, "caja.estado", out var error);
                if (error is not null) return error;
                return Responder(await handler.HandleAsync(new SesionesQuery(
                    usuarioId, sucursalId, filtroEstado, desde, hasta, pagina, tamano, VerTodas(user)), ct));
            })
            .WithSummary("Historial de sesiones de caja (el Dueño ve todas)");

        sesiones.MapPost("/{id:guid}/movimientos", async (Guid id, MovimientoRequest r, ClaimsPrincipal user,
                RegistrarMovimientoCajaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(new MovimientoManualCommand(
                    id, r.Tipo, r.MetodoPago, r.Valor, r.Descripcion, VerTodas(user)), ct)))
            .WithSummary("Retiro de efectivo u otro ingreso, con motivo (RF-CAJ-02)");

        sesiones.MapPost("/{id:guid}/cerrar", async (Guid id, CerrarRequest r, ClaimsPrincipal user,
                CerrarCajaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(new CerrarCajaCommand(
                    id, r.EfectivoContado, r.Justificacion, VerTodas(user)), ct)))
            .WithSummary("Cierre con arqueo: efectivo esperado contra contado (RF-CAJ-03)");

        return app;
    }

    /// <summary>RN-12: el vendedor solo ve y opera su caja; el Dueño (caja.supervisar) ve todas.</summary>
    private static bool VerTodas(ClaimsPrincipal user) => user.TienePermiso(Permisos.CajaSupervisar);

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
