using Inventario.Api.Seguridad;
using Inventario.Plataforma.Application.Usuarios;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Endpoints;

/// <summary>RF-PLT-05 y 17: el Dueño administra los usuarios de su empresa.</summary>
internal static class UsuariosEndpoints
{
    public sealed record UsuarioRequest(
        string Nombre, string Email, string? Telefono, string Rol, List<Guid>? Sucursales, decimal? DescuentoMaximoPct);

    public sealed record ActualizarUsuarioRequest(string Nombre, string? Telefono, string Rol, List<Guid>? Sucursales, decimal? DescuentoMaximoPct);

    public static IEndpointRouteBuilder MapUsuariosEndpoints(this IEndpointRouteBuilder app)
    {
        var usuarios = app.MapGroup("/api/v1/usuarios").WithTags("Usuarios").RequirePermiso(Permisos.UsuariosGestionar);

        usuarios.MapGet("", async (ListarUsuariosHandler handler, CancellationToken ct) => Results.Ok(await handler.HandleAsync(ct)))
            .WithSummary("Usuarios de la empresa con su estado, rol y sucursales");

        usuarios.MapGet("/{id:guid}", async (Guid id, ObtenerUsuarioHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Un usuario de la empresa");

        usuarios.MapPost("", async (UsuarioRequest r, CrearUsuarioHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(
                    new CrearUsuarioCommand(r.Nombre, r.Email, r.Telefono, r.Rol, r.Sucursales, r.DescuentoMaximoPct), ct);
                return Responder(result, v => $"/api/v1/usuarios/{v.Usuario.Id}");
            })
            .WithSummary("Crea un usuario invitado (rol DUENO o VENDEDOR, sucursales; vacío = todas) y le envía el enlace para crear su contraseña; respeta el tope del plan");

        usuarios.MapPut("/{id:guid}", async (Guid id, ActualizarUsuarioRequest r, ActualizarUsuarioHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, new ActualizarUsuarioCommand(
                    r.Nombre, r.Telefono, r.Rol, r.Sucursales, r.DescuentoMaximoPct), ct)))
            .WithSummary("Cambia nombre, teléfono, rol, sucursales y % máximo de descuento (RF-VEN-03); siempre queda un Dueño activo");

        usuarios.MapPost("/{id:guid}/bloquear", async (Guid id, BloquearUsuarioHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, true, ct)))
            .WithSummary("Quita el acceso y cierra sus sesiones");

        usuarios.MapPost("/{id:guid}/desbloquear", async (Guid id, BloquearUsuarioHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, false, ct)))
            .WithSummary("Devuelve el acceso");

        usuarios.MapPost("/{id:guid}/invitacion", async (Guid id, ReenviarInvitacionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Reenvía la invitación (enlace nuevo; el anterior deja de servir) a quien no ha activado su cuenta");

        return app;
    }
}
