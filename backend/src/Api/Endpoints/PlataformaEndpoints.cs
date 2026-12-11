using Inventario.Api.Seguridad;
using Inventario.Plataforma.Application.Sucursales;
using Inventario.Plataforma.Application.Tenants;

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

        return app;
    }
}
