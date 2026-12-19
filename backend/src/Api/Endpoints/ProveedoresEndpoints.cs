using Inventario.Api.Seguridad;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Proveedores.Application;
using Inventario.Proveedores.Domain;

namespace Inventario.Api.Endpoints;

internal static class ProveedoresEndpoints
{
    public sealed record ProveedorRequest(
        string Nombre,
        string? Codigo,
        string? Nit,
        string? ContactoNombre,
        string? Telefono,
        string? Whatsapp,
        string? Email,
        string? Direccion,
        string? Ciudad,
        int? DiasCredito,
        string? Notas)
    {
        public DatosProveedor ADatos() => new(
            Nombre, Codigo, Nit, ContactoNombre, Telefono, Whatsapp, Email, Direccion, Ciudad, DiasCredito ?? Proveedor.DiasCreditoPorDefecto, Notas);
    }

    public static IEndpointRouteBuilder MapProveedoresEndpoints(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/api/v1/proveedores")
            .WithTags("Proveedores")
            .RequirePermiso(Permisos.ProveedoresGestionar);

        grupo.MapGet("/", async (string? buscar, bool? activo, int? pagina, int? tamano,
                ListarProveedoresHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(new ListarProveedoresQuery(buscar, activo, pagina, tamano), ct)))
            .WithSummary("Listar y buscar proveedores por nombre o código/alias");

        grupo.MapGet("/{id:guid}", async (Guid id, ObtenerProveedorHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .WithSummary("Detalle de un proveedor");

        grupo.MapPost("/", async (ProveedorRequest r, CrearProveedorHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(r.ADatos(), ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/proveedores/{result.Value.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .WithSummary("Crear proveedor");

        grupo.MapPut("/{id:guid}", async (Guid id, ProveedorRequest r, ActualizarProveedorHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, r.ADatos(), ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .WithSummary("Editar proveedor");

        grupo.MapPost("/{id:guid}/inactivar", (Guid id, CambiarEstadoProveedorHandler handler, CancellationToken ct) =>
                CambiarEstadoAsync(handler, id, activo: false, ct))
            .WithSummary("Inactivar proveedor (no se borra: conserva su historia)");

        grupo.MapPost("/{id:guid}/activar", (Guid id, CambiarEstadoProveedorHandler handler, CancellationToken ct) =>
                CambiarEstadoAsync(handler, id, activo: true, ct))
            .WithSummary("Reactivar proveedor");

        return app;
    }

    private static async Task<IResult> CambiarEstadoAsync(
        CambiarEstadoProveedorHandler handler, Guid id, bool activo, CancellationToken ct)
    {
        var result = await handler.HandleAsync(id, activo, ct);
        return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
    }
}
