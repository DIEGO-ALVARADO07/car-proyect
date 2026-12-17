using Inventario.Api.Seguridad;
using Inventario.Plataforma.Application.Auditoria;
using Inventario.Plataforma.Application.Parametros;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;

namespace Inventario.Api.Endpoints;

internal static class EmpresaEndpoints
{
    public sealed record ConfiguracionRequest(bool PermitirStockNegativo);

    public sealed record UvtRequest(decimal Valor);

    public sealed record FestivosRequest(List<FestivoDto>? Festivos);

    public sealed record DescuentoMaximoRequest(decimal Porcentaje);

    public sealed record TasaUsuraRequest(DateOnly VigenciaHasta, decimal TasaEfectivaAnualPct, string? Fuente);

    public static IEndpointRouteBuilder MapEmpresaEndpoints(this IEndpointRouteBuilder app)
    {
        var empresa = app.MapGroup("/api/v1/empresa").WithTags("Empresa");

        empresa.MapGet("/configuracion", async (ObtenerConfiguracionEmpresaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(ct)))
            .RequireAuthorization()
            .WithSummary("Reglas del negocio (permitir vender sin stock...)");

        empresa.MapPut("/configuracion", async (ConfiguracionRequest r, CambiarConfiguracionEmpresaHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(new ConfiguracionEmpresaCommand(r.PermitirStockNegativo), ct)))
            .RequirePermiso(Permisos.EmpresaConfigurar)
            .WithSummary("El Dueño cambia las reglas del negocio (RF-INV-09: stock negativo)");

        app.MapPut("/api/v1/usuarios/{id:guid}/descuento-maximo", async (Guid id, DescuentoMaximoRequest r,
                DefinirDescuentoMaximoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, r.Porcentaje, ct)))
            .WithTags("Empresa")
            .RequirePermiso(Permisos.UsuariosGestionar)
            .WithSummary("Porcentaje máximo de descuento que puede dar un vendedor (RF-VEN-03)");

        var admin = app.MapGroup("/api/v1/admin/uvt").WithTags("Super Admin").RequireSuperAdmin();

        admin.MapGet("", async (ListarValoresUvtHandler handler, CancellationToken ct) => Results.Ok(await handler.HandleAsync(ct)))
            .WithSummary("Valor de la UVT por año y el tope de factura electrónica (5 UVT)");

        admin.MapPut("/{anio:int}", async (int anio, UvtRequest r, GuardarValorUvtHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(anio, r.Valor, ct)))
            .WithSummary("Registra o corrige la UVT de un año");

        var festivos = app.MapGroup("/api/v1/admin/festivos").WithTags("Super Admin").RequireSuperAdmin();

        festivos.MapGet("/{anio:int}", async (int anio, ListarFestivosHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(anio, ct)))
            .WithSummary("Festivos de Colombia de un año: los cargados o, si no hay, los calculados por la Ley Emiliani (RF-PLT-16)");

        festivos.MapPut("/{anio:int}", async (int anio, FestivosRequest? r, GuardarFestivosHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(anio, r?.Festivos, ct)))
            .WithSummary("Carga o corrige los festivos de un año (reemplaza los que había); sin lista guarda los calculados");

        app.MapGet("/api/v1/auditoria", async (DateTimeOffset? desde, DateTimeOffset? hasta, Guid? usuarioId, string? entidad,
                Guid? entidadId, string? accion, int? pagina, int? tamano, ConsultarAuditoriaHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(
                    new AuditoriaQuery(desde, hasta, usuarioId, entidad, entidadId, accion, null, pagina, tamano), ct)))
            .WithTags("Auditoría")
            .RequirePermiso(Permisos.AuditoriaVer)
            .WithSummary("Bitácora de la empresa: quién hizo qué, cuándo, desde qué IP y con qué valores (RF-AUD-02)");

        app.MapGet("/api/v1/admin/auditoria", async (Guid? tenantId, DateTimeOffset? desde, DateTimeOffset? hasta, Guid? usuarioId,
                string? entidad, Guid? entidadId, string? accion, int? pagina, int? tamano, ConsultarAuditoriaHandler handler,
                CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(
                    new AuditoriaQuery(desde, hasta, usuarioId, entidad, entidadId, accion, tenantId, pagina, tamano), ct)))
            .WithTags("Super Admin")
            .RequireSuperAdmin()
            .WithSummary("Bitácora de todas las empresas (o de una) para soporte");

        var usura = app.MapGroup("/api/v1/admin/tasas-usura").WithTags("Super Admin").RequireSuperAdmin();

        usura.MapGet("", async (ListarTasasUsuraHandler handler, CancellationToken ct) => Results.Ok(await handler.HandleAsync(ct)))
            .WithSummary("Tasas de usura cargadas (efectivo anual), la más reciente primero (RF-CAR-22)");

        usura.MapPut("/{desde}", async (DateOnly desde, TasaUsuraRequest r, GuardarTasaUsuraHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(desde, new TasaUsuraCommand(r.VigenciaHasta, r.TasaEfectivaAnualPct, r.Fuente), ct)))
            .WithSummary("Registra o corrige la tasa de usura del periodo que empieza en {desde} (aaaa-mm-dd)");

        return app;
    }

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
