using Inventario.Api.Seguridad;
using Inventario.Cartera.Application;
using Inventario.Cartera.Domain;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;

namespace Inventario.Api.Endpoints;

internal static class CarteraEndpoints
{
    public sealed record PoliticaRequest(
        bool RequiereAprobacionPrimerCredito,
        bool BloquearSiMora,
        int HorasValidezSolicitud,
        TipoInteres TipoInteres,
        decimal TasaInteresMensualPct,
        TipoRecargoMora RecargoMoraTipo,
        decimal RecargoMoraValor,
        PeriodicidadRecargo RecargoMoraPeriodicidad,
        int DiasGracia,
        bool RecordatorioWhatsappActivo,
        int DiasRecordatorioPrevio,
        bool RecordarDiaVencimiento,
        int RecordarMoraCadaDias);

    public sealed record SimulacionRequest(decimal Capital, int NumeroCuotas, FrecuenciaCuotas? Frecuencia, DateOnly FechaPrimerVencimiento);

    public sealed record AbonoRequest(decimal Valor, MetodoPago? MetodoPago, string? Referencia, string? Notas);

    public sealed record CondonarRequest(string? Motivo);

    public sealed record GestionRequest(
        CanalGestion Canal, ResultadoGestion Resultado, DateOnly? FechaPromesaPago, decimal? ValorPromesa, string? Nota);

    public static IEndpointRouteBuilder MapCarteraEndpoints(this IEndpointRouteBuilder app)
    {
        var cartera = app.MapGroup("/api/v1/cartera").WithTags("Cartera");

        cartera.MapGet("/politica", async (ObtenerPoliticaCreditoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(ct)))
            .RequirePermiso(Permisos.CarteraVer)
            .WithSummary("Política de crédito: aprobación, intereses, recargos y recordatorios (RF-CAR-21)");

        cartera.MapPut("/politica", async (PoliticaRequest r, CambiarPoliticaCreditoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(new DatosPolitica(
                    r.RequiereAprobacionPrimerCredito, r.BloquearSiMora, r.HorasValidezSolicitud, r.TipoInteres,
                    r.TasaInteresMensualPct, r.RecargoMoraTipo, r.RecargoMoraValor, r.RecargoMoraPeriodicidad, r.DiasGracia,
                    r.RecordatorioWhatsappActivo, r.DiasRecordatorioPrevio, r.RecordarDiaVencimiento, r.RecordarMoraCadaDias), ct)))
            .RequirePermiso(Permisos.CarteraPoliticas)
            .WithSummary("El Dueño cambia la política; la tasa no puede superar la usura vigente (RF-CAR-21, 22)");

        cartera.MapPost("/simulacion", async (SimulacionRequest r, SimularPlanHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(
                    new PlanCreditoSolicitud(r.Capital, r.NumeroCuotas, r.Frecuencia ?? FrecuenciaCuotas.Mensual, r.FechaPrimerVencimiento), ct)))
            .RequirePermiso(Permisos.VentasRegistrar)
            .WithSummary("Plan de cuotas con capital e interés antes de confirmar la venta (RF-CAR-03, 24)");

        cartera.MapGet("/creditos", async (Guid? clienteId, string? estado, Guid? responsableId, int? moraMinima, int? moraMaxima,
                int? pagina, int? tamano, ListarCreditosHandler handler, CancellationToken ct) =>
            {
                var filtroEstado = Filtros.Enum<EstadoCredito>(estado, "credito.estado", out var error);
                if (error is not null) return error;
                return Responder(await handler.HandleAsync(
                    new CreditosQuery(clienteId, filtroEstado, responsableId, moraMinima, moraMaxima, pagina, tamano), ct));
            })
            .RequirePermiso(Permisos.CarteraVer)
            .WithSummary("Cartera: saldo, próxima cuota, días de mora y estado; filtros por cliente, estado, responsable y mora (RF-CAR-05)");

        cartera.MapGet("/creditos/excel", async (Guid? clienteId, string? estado, Guid? responsableId, int? moraMinima, int? moraMaxima,
                ExportarCarteraHandler handler, TimeProvider clock, CancellationToken ct) =>
            {
                var filtroEstado = Filtros.Enum<EstadoCredito>(estado, "credito.estado", out var error);
                if (error is not null) return error;
                var result = await handler.HandleAsync(
                    new CreditosQuery(clienteId, filtroEstado, responsableId, moraMinima, moraMaxima, null, null), ct);
                return result.IsSuccess ? Results.File(result.Value, Exportacion.TipoExcel, Exportacion.NombreArchivo("cartera", clock.GetUtcNow())) : result.Error!.ToProblem();
            })
            .RequirePermiso(Permisos.CarteraVer)
            .WithSummary("Cartera en Excel con los mismos filtros, y una hoja con el saldo por edades de mora (RF-REP-01, RF-CAR-14)")
            .RequireRateLimiting(Limites.Archivos);

        cartera.MapGet("/creditos/{id:guid}", async (Guid id, ObtenerCreditoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.CarteraVer)
            .WithSummary("Crédito con su plan de cuotas, abonos y gestiones");

        cartera.MapPost("/creditos/{id:guid}/abonos", async (Guid id, AbonoRequest r, RegistrarAbonoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id,
                    new AbonoCommand(r.Valor, r.MetodoPago ?? MetodoPago.Efectivo, r.Referencia, r.Notas), ct)))
            .RequirePermiso(Permisos.CarteraAbonar)
            .WithSummary("Registra un abono: se aplica a la cuota más antigua y entra a la caja abierta (RF-CAR-07)");

        cartera.MapPost("/creditos/{id:guid}/gestiones", async (Guid id, GestionRequest r, RegistrarGestionHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id,
                    new GestionCommand(r.Canal, r.Resultado, r.FechaPromesaPago, r.ValorPromesa, r.Nota), ct)))
            .RequirePermiso(Permisos.CarteraAbonar)
            .WithSummary("Registra una gestión de cobro: canal, resultado y promesa de pago (RF-CAR-09)");

        cartera.MapGet("/creditos/{id:guid}/cargos", async (Guid id, ListarCargosHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.CarteraVer)
            .WithSummary("Recargos por mora del crédito, aplicados y condonados (RF-CAR-25)");

        cartera.MapPost("/creditos/{id:guid}/cargos/{cargoId:guid}/condonar", async (Guid id, Guid cargoId, CondonarRequest r,
                CondonarCargoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, cargoId, r.Motivo, ct)))
            .RequirePermiso(Permisos.CarteraCondonar)
            .WithSummary("Condona un recargo no pagado, con motivo; baja de la cuota y del saldo (RF-CAR-26)");

        cartera.MapGet("/agenda", async (Guid? responsableId, AgendaCobroHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(responsableId, ct)))
            .RequirePermiso(Permisos.CarteraVer)
            .WithSummary("Agenda de cobro de hoy: promesas de pago para hoy y créditos con cuotas vencidas, con contacto y última gestión (RF-CAR-10)");

        cartera.MapGet("/abonos/{id:guid}/comprobante", async (Guid id, ComprobanteAbonoHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.CarteraVer)
            .WithSummary("Comprobante del abono: texto para copiar o imprimir y enlace para enviarlo por WhatsApp desde el celular (RF-CAR-08)");

        cartera.MapGet("/creditos/{id:guid}/recordatorios", async (Guid id, ListarRecordatoriosHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.CarteraVer)
            .WithSummary("Recordatorios por WhatsApp del crédito: enviados, entregados u omitidos con su motivo (RF-CAR-29)");

        cartera.MapGet("/clientes/{id:guid}", async (Guid id, FichaClienteHandler handler, CancellationToken ct) =>
                Responder(await handler.HandleAsync(id, ct)))
            .RequirePermiso(Permisos.CarteraVer)
            .WithSummary("Ficha del cliente: créditos, cuotas, abonos, gestiones y saldo total (RF-CAR-06)");

        return app;
    }

    private static IResult Responder<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}
