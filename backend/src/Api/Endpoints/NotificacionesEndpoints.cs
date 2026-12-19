using Inventario.Api.Seguridad;
using Inventario.Notificaciones.Application;
using Inventario.Notificaciones.Domain;
using Inventario.Notificaciones.Infrastructure.Envios;
using Microsoft.Extensions.Options;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Endpoints;

internal static class NotificacionesEndpoints
{
    public sealed record DispositivoRequest(string Token, string? Plataforma, string? Descripcion);

    public sealed record BajaDispositivoRequest(string Token);

    public static IEndpointRouteBuilder MapNotificacionesEndpoints(this IEndpointRouteBuilder app)
    {
        // Cada usuario autenticado ve y configura solo lo suyo.
        var propias = app.MapGroup("/api/v1/notificaciones").WithTags("Notificaciones").RequireAuthorization();

        propias.MapGet("/", async (bool? soloNoLeidas, int? pagina, int? tamano, ListarNotificacionesHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(soloNoLeidas == true, pagina, tamano, ct)))
            .WithSummary("Campanita: mis notificaciones, la más reciente primero (RF-NOT-01)");

        propias.MapGet("/no-leidas", async (ContarNoLeidasHandler handler, CancellationToken ct) => Responder(await handler.HandleAsync(ct)))
            .WithSummary("Cuántas notificaciones sin leer tengo (número de la campanita)");

        propias.MapPost("/{id:guid}/leida", async (Guid id, MarcarLeidaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .WithSummary("Marca una notificación como leída");

        propias.MapPost("/leidas", async (MarcarLeidaHandler handler, CancellationToken ct) => Responder(await handler.HandleAsync(null, ct)))
            .WithSummary("Marca todas mis notificaciones como leídas");

        propias.MapPost("/dispositivos", async (DispositivoRequest r, RegistrarDispositivoHandler handler, CancellationToken ct) =>
            {
                var plataforma = Filtros.Enum<PlataformaDispositivo>(r.Plataforma, "dispositivo.plataforma", out var error);
                if (error is not null) return error;
                var result = await handler.HandleAsync(
                    new RegistrarDispositivoCommand(r.Token, plataforma ?? PlataformaDispositivo.Android, r.Descripcion), ct);
                return result.IsSuccess ? Results.NoContent() : result.Error!.ToProblem();
            })
            .WithSummary("Registra este dispositivo para recibir push (token de Firebase; plataforma android, web o ios) al iniciar sesión (RF-NOT-02)");

        propias.MapGet("/push/configuracion", (IOptions<OpcionesFirebase> opciones, IEnviadorPush push) =>
                Results.Ok(ConfiguracionPushWeb.Desde(opciones.Value.Web, push.Configurado)))
            .WithSummary("Configuración web de Firebase para el push en el navegador; activo = false si el servidor no la tiene (RF-NOT-02)");

        propias.MapPost("/dispositivos/baja", async (BajaDispositivoRequest r, QuitarDispositivoHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(r.Token, ct);
                return result.IsSuccess ? Results.NoContent() : result.Error!.ToProblem();
            })
            .WithSummary("Este dispositivo deja de recibir push (al cerrar sesión)");

        propias.MapGet("/preferencias", async (ObtenerPreferenciasHandler handler, CancellationToken ct) => Responder(await handler.HandleAsync(ct)))
            .WithSummary("Mis preferencias: push y WhatsApp por evento y horario de silencio (RF-NOT-05)");

        propias.MapPut("/preferencias", async (GuardarPreferenciasCommand r, GuardarPreferenciasHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(r, ct)))
            .WithSummary("Cambia mis preferencias; silencio null = sin horario de silencio");

        // La matriz de la empresa y el registro de envíos: quien configura las notificaciones.
        var empresa = app.MapGroup("/api/v1/notificaciones").WithTags("Notificaciones").RequirePermiso(Permisos.NotificacionesConfigurar);

        empresa.MapGet("/reglas", async (ListarReglasHandler handler, CancellationToken ct) => Results.Ok(await handler.HandleAsync(ct)))
            .WithSummary("Matriz evento → canales de la empresa, con sus parámetros (RF-NOT-04)");

        empresa.MapPut("/reglas", async (List<GuardarReglaCommand> r, GuardarReglasHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(r, ct)))
            .WithSummary("Cambia canales y parámetros de uno o varios eventos (WhatsApp solo en pagos, día sin ganancia y resumen)");

        empresa.MapGet("/envios", async (string? estado, string? canal, int? pagina, int? tamano, ListarEnviosHandler handler, CancellationToken ct) =>
            {
                var filtroEstado = Filtros.Enum<EstadoEnvio>(estado, "envio.estado", out var error);
                var filtroCanal = Filtros.Enum<CanalEnvio>(canal, "envio.canal", out var errorCanal);
                return error ?? errorCanal ?? Results.Ok(await handler.HandleAsync(filtroEstado, filtroCanal, pagina, tamano, ct));
            })
            .WithSummary("Registro de envíos por push y WhatsApp: estado, intentos, error y costo (RF-NOT-07)");

        empresa.MapGet("/whatsapp/uso", async (UsoWhatsappHandler handler, CancellationToken ct) => Responder(await handler.HandleAsync(ct)))
            .WithSummary("Mensajes de WhatsApp del mes contra el tope del plan (RF-NOT-06)");

        return app;
    }

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
