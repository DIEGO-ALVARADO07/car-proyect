using Inventario.Cartera.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Cartera.Application;

public sealed record CargoDto(
    Guid Id, int? CuotaNumero, TipoCargo Tipo, decimal Valor, DateOnly Fecha, bool Automatico, EstadoCargo Estado, string? Motivo,
    string? CondonadoPorNombre, DateTimeOffset? CondonadoEn);

public enum MotivoAgenda
{
    PromesaHoy,
    CuotaVencida,
}

/// <param name="ValorVencido">Lo pendiente de las cuotas ya vencidas (con recargos).</param>
public sealed record AgendaCobroDto(
    Guid CreditoId, string VentaNumero, Guid ClienteId, string ClienteNombre, string? Telefono, string? Whatsapp, bool AutorizaWhatsapp,
    bool AutorizaLlamada, Guid ResponsableId, string ResponsableNombre, MotivoAgenda Motivo, int DiasMora, decimal ValorVencido, decimal? ValorPromesa,
    decimal Saldo, DateTimeOffset? UltimaGestionFecha, CanalGestion? UltimaGestionCanal, ResultadoGestion? UltimaGestionResultado);

/// <param name="Texto">Para copiar o imprimir.</param>
/// <param name="EnlaceWhatsapp">wa.me con el texto, para enviarlo desde el celular del vendedor (null sin celular del cliente).</param>
public sealed record ComprobanteAbonoDto(
    Guid AbonoId, string Numero, DateTimeOffset Fecha, EstadoAbono Estado, string Negocio, string? Nit, string ClienteNombre,
    string ClienteDocumento, string VentaNumero, decimal Valor, MetodoPago MetodoPago, string? Referencia, decimal? SaldoDespues,
    string Texto, string? EnlaceWhatsapp);

/// <summary>
/// RF-CAR-25: aplica los recargos por mora que correspondan a hoy (tarea programada, idempotente: un
/// recargo por cuota y fecha). Cada crédito en su propia transacción y bloqueado, como los abonos.
/// </summary>
public sealed class RecargosPorMora(ICarteraDbContext db, IUnidadDeTrabajo unidad, ContextoTrabajo trabajo, TimeProvider clock) : ITareaProgramada
{
    public string Nombre => "cartera.recargos_mora";

    public async Task EjecutarAsync(DateOnly hoy, CancellationToken ct)
    {
        var ahora = (trabajo.Ahora ?? clock.GetUtcNow()).ToUniversalTime();
        var creditos = await db.Creditos.AsNoTracking()
            .Where(c => c.Estado == EstadoCredito.AlDia && c.RecargoMoraTipo != TipoRecargoMora.Ninguno
                && c.Cuotas.Any(q => q.Estado != EstadoCuota.Pagada && q.FechaVencimiento < hoy))
            .Select(c => c.Id).ToListAsync(ct);

        foreach (var creditoId in creditos)
        {
            await unidad.EjecutarAsync(async t =>
            {
                await db.BloquearCreditoAsync(creditoId, t);
                var credito = await db.Creditos.Include(c => c.Cuotas).FirstAsync(c => c.Id == creditoId, t);
                var aplicados = await db.Cargos
                    .Where(k => k.CreditoId == creditoId && k.Tipo == TipoCargo.RecargoMora && k.CuotaId != null)
                    .Select(k => new { CuotaId = k.CuotaId!.Value, k.Fecha }).ToListAsync(t);
                var nuevos = credito.AplicarRecargosMora(hoy, [.. aplicados.Select(a => (a.CuotaId, a.Fecha))], ahora);
                if (nuevos.Count == 0) return Result.Success(0);
                db.Cargos.AddRange(nuevos);
                await db.SaveChangesAsync(t);
                return Result.Success(nuevos.Count);
            }, ct);
            unidad.LimpiarSeguimiento();
        }
    }
}

/// <summary>RF-CAR-26: el Dueño condona un recargo no pagado, con motivo (queda en la auditoría).</summary>
public sealed class CondonarCargoHandler(
    ICarteraDbContext db, IUnidadDeTrabajo unidad, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<CreditoDto>> HandleAsync(Guid creditoId, Guid cargoId, string? motivo, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<CreditoDto>(CarteraErrores.SinUsuario);
        var hoy = await ContextoCartera.HoyAsync(db, tenant, clock, ct);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearCreditoAsync(creditoId, t);
            var credito = await db.Creditos.Include(c => c.Cuotas).FirstOrDefaultAsync(c => c.Id == creditoId, t);
            var cargo = await db.Cargos.FirstOrDefaultAsync(k => k.Id == cargoId && k.CreditoId == creditoId, t);
            if (credito is null || cargo is null)
                return Result.Failure<CreditoDto>(AppError.NotFound("cargo.no_encontrado", "El cargo no existe en este crédito."));

            try { credito.CondonarCargo(cargo, usuarioId, motivo, clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<CreditoDto>(AppError.Conflict("cargo.estado", ex.Message)); }

            await db.SaveChangesAsync(t);
            return Result.Success((await LecturaCartera.DetalleAsync(db, creditoId, hoy, t))!);
        }, ct);
    }
}

/// <summary>
/// RF-CAR-10: agenda de cobro del día: créditos con promesa de pago para hoy y créditos con cuotas
/// vencidas, con el contacto del cliente y la última gestión. Primero las promesas; luego, más mora primero.
/// La base filtra y ordena; los datos de cada crédito solo se traen para los de la página.
/// </summary>
public sealed class AgendaCobroHandler(ICarteraDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<Pagina<AgendaCobroDto>>> HandleAsync(Guid? responsableId, int? pagina, int? tamano, CancellationToken ct)
    {
        if (tenant.TenantId is null) return Result.Failure<Pagina<AgendaCobroDto>>(CarteraErrores.SinEmpresa);
        var (numero, porPagina) = Paginacion.Normalizar(pagina, tamano);
        var hoy = await ContextoCartera.HoyAsync(db, tenant, clock, ct);

        var promesasDeHoy = db.Gestiones.AsNoTracking()
            .Where(g => g.Resultado == ResultadoGestion.PromesaPago && g.FechaPromesaPago == hoy);
        var porCobrar = db.Creditos.AsNoTracking()
            .Where(c => c.Estado == EstadoCredito.AlDia && (responsableId == null || c.ResponsableId == responsableId))
            .Select(c => new
            {
                c.Id,
                Promesa = promesasDeHoy.Any(g => g.CreditoId == c.Id),
                VencidaDesde = c.Cuotas.Where(q => q.Estado != EstadoCuota.Pagada && q.FechaVencimiento < hoy).Min(q => (DateOnly?)q.FechaVencimiento),
                Cliente = db.Clientes.Where(k => k.Id == c.ClienteId).Select(k => k.Nombre).FirstOrDefault(),
            })
            .Where(c => c.Promesa || c.VencidaDesde != null);

        var total = await porCobrar.CountAsync(ct);
        var creditoIds = await porCobrar
            .OrderByDescending(c => c.Promesa).ThenBy(c => c.VencidaDesde == null).ThenBy(c => c.VencidaDesde).ThenBy(c => c.Cliente).ThenBy(c => c.Id)
            .Skip((numero - 1) * porPagina).Take(porPagina)
            .Select(c => c.Id).ToListAsync(ct);
        if (creditoIds.Count == 0) return Result.Success(new Pagina<AgendaCobroDto>([], numero, porPagina, total));

        var creditos = await db.Creditos.AsNoTracking().Include(c => c.Cuotas).Where(c => creditoIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var promesas = await promesasDeHoy.Where(g => creditoIds.Contains(g.CreditoId))
            .GroupBy(g => g.CreditoId).Select(g => new { CreditoId = g.Key, Valor = g.Sum(x => x.ValorPromesa ?? 0) })
            .ToDictionaryAsync(g => g.CreditoId, g => g.Valor, ct);
        var clienteIds = creditos.Values.Select(c => c.ClienteId).Distinct().ToList();
        var responsables = creditos.Values.Select(c => c.ResponsableId).Distinct().ToList();
        var ventaIds = creditos.Values.Select(c => c.VentaId).ToList();
        var clientes = await db.Clientes.Where(c => clienteIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var usuarios = await db.Usuarios.Where(u => responsables.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nombre, ct);
        var ventas = await db.Ventas.Where(v => ventaIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Numero, ct);
        var ultimas = await db.Gestiones.AsNoTracking().Where(g => creditoIds.Contains(g.CreditoId))
            .GroupBy(g => g.CreditoId).Select(g => g.OrderByDescending(x => x.Fecha).First())
            .ToDictionaryAsync(g => g.CreditoId, ct);

        var agenda = creditoIds.Where(creditos.ContainsKey).Select(id =>
        {
            var c = creditos[id];
            var vencidas = c.Cuotas.Where(q => q.EstaVencidaEn(hoy)).ToList();
            var cliente = clientes.GetValueOrDefault(c.ClienteId);
            var ultima = ultimas.GetValueOrDefault(c.Id);
            var promesa = promesas.TryGetValue(c.Id, out var valor) ? valor : (decimal?)null;
            return new AgendaCobroDto(
                c.Id, ventas.GetValueOrDefault(c.VentaId) ?? "", c.ClienteId, cliente?.Nombre ?? "", cliente?.Telefono, cliente?.Whatsapp,
                cliente?.AutorizaWhatsapp ?? false, cliente?.AutorizaLlamada ?? false, c.ResponsableId, usuarios.GetValueOrDefault(c.ResponsableId) ?? "",
                promesa is not null ? MotivoAgenda.PromesaHoy : MotivoAgenda.CuotaVencida,
                vencidas.Count == 0 ? 0 : hoy.DayNumber - vencidas.Min(q => q.FechaVencimiento).DayNumber,
                vencidas.Sum(q => q.Pendiente), promesa, c.Saldo, ultima?.Fecha, ultima?.Canal, ultima?.Resultado);
        });
        return Result.Success(new Pagina<AgendaCobroDto>(agenda.ToList(), numero, porPagina, total));
    }
}

/// <summary>
/// RF-CAR-08: comprobante del abono para copiar, imprimir o enviar por WhatsApp desde el celular del
/// vendedor (enlace wa.me; no pasa por la cuenta de WhatsApp del negocio).
/// </summary>
public sealed class ComprobanteAbonoHandler(ICarteraDbContext db, ITenantContext tenant)
{
    public async Task<Result<ComprobanteAbonoDto>> HandleAsync(Guid abonoId, CancellationToken ct)
    {
        var abono = await db.Abonos.AsNoTracking().FirstOrDefaultAsync(a => a.Id == abonoId, ct);
        if (abono is null) return Result.Failure<ComprobanteAbonoDto>(AppError.NotFound("abono.no_encontrado", "El abono no existe."));

        var credito = await db.Creditos.AsNoTracking().FirstAsync(c => c.Id == abono.CreditoId, ct);
        var cliente = await db.Clientes.FirstAsync(c => c.Id == credito.ClienteId, ct);
        var venta = await db.Ventas.Where(v => v.Id == credito.VentaId).Select(v => v.Numero).FirstOrDefaultAsync(ct) ?? "";
        var empresa = await db.Empresas.Where(e => e.Id == tenant.TenantId)
            .Select(e => new { e.NombreComercial, e.Nit, e.ZonaHoraria }).FirstAsync(ct);

        var fecha = FechaEmpresa.Local(abono.Fecha, empresa.ZonaHoraria);
        var lineas = new List<string> { empresa.NombreComercial };
        if (!string.IsNullOrWhiteSpace(empresa.Nit)) lineas.Add($"NIT {empresa.Nit}");
        lineas.Add($"Comprobante de abono {abono.Numero}{(abono.Estado == EstadoAbono.Anulado ? " (ANULADO)" : "")}");
        lineas.Add($"Fecha: {Formato.Fecha(DateOnly.FromDateTime(fecha.DateTime))} {fecha:HH:mm}");
        lineas.Add($"Cliente: {cliente.Nombre} ({cliente.TipoDocumento.ToUpperInvariant()} {cliente.NumeroDocumento})");
        lineas.Add($"Crédito de la venta {venta}");
        lineas.Add($"Valor abonado: {Formato.Pesos(abono.Valor)} ({Exportacion.Texto(abono.MetodoPago)})");
        if (abono.SaldoDespues is { } saldo) lineas.Add($"Saldo pendiente: {Formato.Pesos(saldo)}");
        lineas.Add("Gracias por su pago.");
        var texto = string.Join('\n', lineas);

        var numero = Telefonos.E164(cliente.Whatsapp ?? cliente.Telefono);
        var enlace = numero is null ? null : $"https://wa.me/{numero.TrimStart('+')}?text={Uri.EscapeDataString(texto)}";
        return Result.Success(new ComprobanteAbonoDto(abono.Id, abono.Numero, abono.Fecha, abono.Estado, empresa.NombreComercial, empresa.Nit,
            cliente.Nombre, cliente.NumeroDocumento, venta, abono.Valor, abono.MetodoPago, abono.Referencia, abono.SaldoDespues, texto, enlace));
    }
}
