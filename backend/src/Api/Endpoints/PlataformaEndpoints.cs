using Inventario.Api.Seguridad;
using Inventario.Plataforma.Application.Sucursales;
using Inventario.Plataforma.Application.Tenants;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Endpoints;

internal static class PlataformaEndpoints
{
    public sealed record CrearEmpresaRequest(
        string NombreComercial,
        string? Nit,
        string? RazonSocial,
        string? EmailContacto,
        string? TelefonoContacto,
        string? PlanCodigo,
        string? PlantillaCodigo,
        string? NombreSucursal,
        string DuenoNombre,
        string DuenoEmail,
        string DuenoPassword);

    public static IEndpointRouteBuilder MapPlataformaEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin").WithTags("Super Admin").RequireSuperAdmin();

        admin.MapPost("/empresas", async (CrearEmpresaRequest r, CrearEmpresaHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new CrearEmpresaCommand(
                    r.NombreComercial, r.Nit, r.RazonSocial, r.EmailContacto, r.TelefonoContacto,
                    r.PlanCodigo, r.PlantillaCodigo, r.NombreSucursal, r.DuenoNombre, r.DuenoEmail, r.DuenoPassword), ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/admin/empresas/{result.Value.TenantId}", result.Value)
                    : result.Error!.ToProblem();
            })
            .WithSummary("Crear empresa con su sucursal principal y su usuario Dueño");

        app.MapGet("/api/v1/sucursales", async (ListarSucursalesHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(ct)))
            .WithTags("Sucursales")
            .RequireAuthorization()
            .WithSummary("Sucursales de la empresa del usuario");

        var sucursales = app.MapGroup("/api/v1/sucursales").WithTags("Sucursales").RequirePermiso(Permisos.SucursalesGestionar);

        sucursales.MapPost("", async (SucursalRequest r, CrearSucursalHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new SucursalCommand(r.Nombre, r.Direccion, r.Ciudad, r.Telefono), ct);
                return result.IsSuccess ? Results.Created($"/api/v1/sucursales/{result.Value.Id}", result.Value) : result.Error!.ToProblem();
            })
            .WithSummary("Crea una sucursal (RF-PLT-06; tope de sucursales activas según el plan)");

        sucursales.MapPut("/{id:guid}", async (Guid id, SucursalRequest r, ActualizarSucursalHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, new SucursalCommand(r.Nombre, r.Direccion, r.Ciudad, r.Telefono), ct)))
            .WithSummary("Cambia nombre, dirección, ciudad y teléfono");

        sucursales.MapPost("/{id:guid}/inactivar", async (Guid id, CambiarEstadoSucursalHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, false, ct)))
            .WithSummary("Retira la sucursal sin borrar su historia (la principal no se inactiva)");

        sucursales.MapPost("/{id:guid}/activar", async (Guid id, CambiarEstadoSucursalHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, true, ct)))
            .WithSummary("Reactiva la sucursal (cuenta para el tope del plan)");

        admin.MapGet("/empresas", async (string? buscar, string? estado, ListarEmpresasHandler handler, CancellationToken ct) =>
            {
                var filtro = Filtros.Enum<EstadoTenant>(estado, "empresa.estado", out var error);
                return error ?? Results.Ok(await handler.HandleAsync(buscar, filtro, ct));
            })
            .WithSummary("Empresas con plan, estado, usuarios y sucursales frente al tope del plan (filtros: buscar por nombre o NIT, estado)");

        admin.MapPost("/empresas/{id:guid}/suspender", async (Guid id, CambiarEstadoEmpresaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, true, ct)))
            .WithSummary("Suspende la empresa: nadie de ella entra y se cierran sus sesiones; los datos se conservan (RF-PLT-03)");

        admin.MapPost("/empresas/{id:guid}/reactivar", async (Guid id, CambiarEstadoEmpresaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, false, ct)))
            .WithSummary("Reactiva una empresa suspendida (RF-PLT-03)");

        return app;
    }

    public sealed record SucursalRequest(string Nombre, string? Direccion, string? Ciudad, string? Telefono);

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
