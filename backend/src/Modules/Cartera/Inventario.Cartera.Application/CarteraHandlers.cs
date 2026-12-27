using Inventario.Caja.Application;
using Inventario.Caja.Domain;
using Inventario.Cartera.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Cartera.Application;

public sealed record CreditosQuery(
    Guid? ClienteId,
    EstadoCredito? Estado,
    Guid? ResponsableId,
    int? MoraMinima,
    int? MoraMaxima,
    int? Pagina,
    int? Tamano,
    bool Exportar = false);

public sealed record AbonoCommand(decimal Valor, MetodoPago MetodoPago, string? Referencia, string? Notas);

public sealed record GestionCommand(
    CanalGestion Canal, ResultadoGestion Resultado, DateOnly? FechaPromesaPago, decimal? ValorPromesa, string? Nota);

/// <summary>RF-CAR-21: la política de crédito de la empresa (por defecto si nunca se configuró).</summary>
public sealed class ObtenerPoliticaCreditoHandler(ICarteraDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<PoliticaCreditoDto>> HandleAsync(CancellationToken ct)
    {
        if (tenant.TenantId is null) return Result.Failure<PoliticaCreditoDto>(CarteraErrores.SinEmpresa);
        var politica = await ContextoCartera.PoliticaAsync(db, tenant, ct);
        var usura = await ContextoCartera.UsuraVigenteAsync(db, await ContextoCartera.HoyAsync(db, tenant, clock, ct), ct);
        return Result.Success(LecturaCartera.Politica(politica, usura));
    }
}

/// <summary>
/// RF-CAR-21 / 22: el Dueño cambia la política. Con interés, la tasa efectiva anual equivalente no
/// puede superar la tasa de usura vigente (y debe haber una cargada).
/// </summary>
public sealed class CambiarPoliticaCreditoHandler(
    ICarteraDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<PoliticaCreditoDto>> HandleAsync(DatosPolitica datos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<PoliticaCreditoDto>(CarteraErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<PoliticaCreditoDto>(CarteraErrores.SinUsuario);

        var politica = await db.Politicas.FirstOrDefaultAsync(p => p.TenantId == tenantId, ct);
        if (politica is null) db.Politicas.Add(politica = PoliticaCredito.PorDefecto(tenantId));

        try { politica.Cambiar(datos, usuarioId, clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure<PoliticaCreditoDto>(CarteraErrores.DatosPolitica(ex)); }

        var usura = await ContextoCartera.UsuraVigenteAsync(db, await ContextoCartera.HoyAsync(db, tenant, clock, ct), ct);
        if (politica.TipoInteres != TipoInteres.Ninguno)
        {
            if (usura is not { } tope) return Result.Failure<PoliticaCreditoDto>(CarteraErrores.SinUsura);
            if (politica.TasaEfectivaAnualPct > tope)
                return Result.Failure<PoliticaCreditoDto>(CarteraErrores.UsuraExcedida(politica.TasaEfectivaAnualPct, tope));
        }

        await db.SaveChangesAsync(ct);
        return Result.Success(LecturaCartera.Politica(politica, usura));
    }
}

/// <summary>RF-CAR-03 / 24: muestra el plan de cuotas con la política vigente, sin guardar nada.</summary>
public sealed class SimularPlanHandler(IRegistroCreditos registro, ITenantContext tenant)
{
    public async Task<Result<PlanCreditoDto>> HandleAsync(PlanCreditoSolicitud solicitud, CancellationToken ct) =>
        tenant.TenantId is null
            ? Result.Failure<PlanCreditoDto>(CarteraErrores.SinEmpresa)
            : await registro.SimularAsync(solicitud, ct);
}

/// <summary>
/// RF-CAR-05: lista de créditos con saldo, próxima cuota, días de mora y estado. Los que tienen
/// más mora van primero.
/// </summary>
public sealed class ListarCreditosHandler(ICarteraDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<Pagina<CreditoResumenDto>>> HandleAsync(CreditosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (tenant.TenantId is null) return Result.Failure<Pagina<CreditoResumenDto>>(CarteraErrores.SinEmpresa);

        var hoy = await ContextoCartera.HoyAsync(db, tenant, clock, ct);
        var (numero, tamano) = Exportacion.Pagina(query.Pagina, query.Tamano, query.Exportar);
        var creditos = db.Creditos.AsNoTracking();

        if (query.ClienteId is { } clienteId) creditos = creditos.Where(c => c.ClienteId == clienteId);
        if (query.ResponsableId is { } responsableId) creditos = creditos.Where(c => c.ResponsableId == responsableId);
        creditos = query.Estado switch
        {
            EstadoCredito.AlDia => creditos.Where(c => c.Estado == EstadoCredito.AlDia
                && !c.Cuotas.Any(k => k.Estado != EstadoCuota.Pagada && k.FechaVencimiento < hoy)),
            EstadoCredito.Vencido => creditos.Where(c => c.Estado == EstadoCredito.AlDia
                && c.Cuotas.Any(k => k.Estado != EstadoCuota.Pagada && k.FechaVencimiento < hoy)),
            { } estado => creditos.Where(c => c.Estado == estado),
            null => creditos,
        };

        // Días de mora = hoy − la cuota sin pagar más antigua. "Al menos N días" = esa cuota venció hasta hoy − N.
        if (query.MoraMinima is { } minima and > 0)
        {
            var limite = hoy.AddDays(-minima);
            creditos = creditos.Where(c => c.Estado == EstadoCredito.AlDia
                && c.Cuotas.Any(k => k.Estado != EstadoCuota.Pagada && k.FechaVencimiento <= limite));
        }
        if (query.MoraMaxima is { } maxima and >= 0)
        {
            var limite = hoy.AddDays(-maxima);
            creditos = creditos.Where(c => !c.Cuotas.Any(k => k.Estado != EstadoCuota.Pagada && k.FechaVencimiento < limite));
        }

        var total = await creditos.CountAsync(ct);
        var filas = await creditos
            .OrderBy(c => c.Cuotas.Where(k => k.Estado != EstadoCuota.Pagada).Min(k => (DateOnly?)k.FechaVencimiento))
            .ThenByDescending(c => c.CreadoEn)
            .Skip((numero - 1) * tamano).Take(tamano)
            .Select(c => new
            {
                c.Id, c.VentaId, c.ClienteId, c.ResponsableId, c.ValorTotal, c.Saldo, c.Estado, c.CreadoEn,
                VentaNumero = db.Ventas.Where(v => v.Id == c.VentaId).Select(v => v.Numero).FirstOrDefault(),
                Cliente = db.Clientes.Where(k => k.Id == c.ClienteId).Select(k => new { k.Nombre, k.NumeroDocumento }).FirstOrDefault(),
                Responsable = db.Usuarios.Where(u => u.Id == c.ResponsableId).Select(u => u.Nombre).FirstOrDefault(),
                Proxima = c.Cuotas.Where(k => k.Estado != EstadoCuota.Pagada).OrderBy(k => k.Numero)
                    .Select(k => new { k.FechaVencimiento, Pendiente = k.ValorCapital + k.ValorInteres + k.ValorRecargos - k.ValorPagado })
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        var items = filas.Select(f =>
        {
            var mora = f.Estado == EstadoCredito.AlDia && f.Proxima is { } p && p.FechaVencimiento < hoy
                ? hoy.DayNumber - p.FechaVencimiento.DayNumber
                : 0;
            return new CreditoResumenDto(
                f.Id, f.VentaId, f.VentaNumero ?? "", f.ClienteId, f.Cliente?.Nombre ?? "", f.Cliente?.NumeroDocumento ?? "",
                f.ResponsableId, f.Responsable ?? "", f.ValorTotal, f.Saldo,
                f.Estado == EstadoCredito.AlDia ? f.Proxima?.FechaVencimiento : null,
                f.Estado == EstadoCredito.AlDia ? f.Proxima?.Pendiente : null,
                mora, mora > 0 ? EstadoCredito.Vencido : f.Estado, f.CreadoEn);
        }).ToList();

        return Result.Success(new Pagina<CreditoResumenDto>(items, numero, tamano, total));
    }
}

/// <summary>RF-CAR-06: el crédito con su plan de cuotas, abonos y gestiones.</summary>
public sealed class ObtenerCreditoHandler(ICarteraDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<CreditoDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        var hoy = await ContextoCartera.HoyAsync(db, tenant, clock, ct);
        var credito = await LecturaCartera.DetalleAsync(db, id, hoy, ct);
        return credito is null ? Result.Failure<CreditoDto>(CarteraErrores.CreditoNoEncontrado) : Result.Success(credito);
    }
}

/// <summary>RF-CAR-06: ficha del cliente: sus créditos, cuotas, abonos, gestiones y saldo total.</summary>
public sealed class FichaClienteHandler(ICarteraDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<FichaClienteDto>> HandleAsync(Guid clienteId, CancellationToken ct)
    {
        var cliente = await db.Clientes.Where(c => c.Id == clienteId).Select(LecturaCartera.Cliente).FirstOrDefaultAsync(ct);
        if (cliente is null) return Result.Failure<FichaClienteDto>(CarteraErrores.ClienteNoEncontrado);

        var hoy = await ContextoCartera.HoyAsync(db, tenant, clock, ct);
        var creditos = await LecturaCartera.CreditosAsync(db, c => c.ClienteId == clienteId, hoy, ct);
        var activos = creditos.Where(c => c.Estado is EstadoCredito.AlDia or EstadoCredito.Vencido).ToList();
        var saldo = activos.Sum(c => c.Saldo);

        return Result.Success(new FichaClienteDto(
            cliente, saldo, activos.Count,
            cliente.CupoCredito > 0 ? Math.Max(0, cliente.CupoCredito - saldo) : null,
            [.. creditos.OrderByDescending(c => c.CreadoEn)]));
    }
}

/// <summary>
/// RF-CAR-07: registra un abono con número consecutivo (A-000001). En UNA transacción: se aplica a
/// las cuotas más antiguas (RN-21), baja el saldo y el dinero entra a la caja abierta de quien lo
/// recibe (RN-08). Un abono no supera el saldo (RN-09).
/// </summary>
public sealed class RegistrarAbonoHandler(
    ICarteraDbContext db,
    IRegistroCaja caja,
    IConsecutivos consecutivos,
    IUnidadDeTrabajo unidad,
    ITenantContext tenant,
    IUsuarioActual usuario,
    TimeProvider clock)
{
    public const string PrefijoAbono = "A-";

    public async Task<Result<CreditoDto>> HandleAsync(Guid creditoId, AbonoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<CreditoDto>(CarteraErrores.SinUsuario);

        var sesion = await caja.SesionAbiertaDelUsuarioAsync(ct);
        if (sesion is null) return Result.Failure<CreditoDto>(CajaErrores.SinSesion);
        var hoy = await ContextoCartera.HoyAsync(db, tenant, clock, ct);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            // Con el crédito bloqueado, dos abonos simultáneos no superan el saldo.
            await db.BloquearCreditoAsync(creditoId, ct2);
            var credito = await db.Creditos.Include(c => c.Cuotas).FirstOrDefaultAsync(c => c.Id == creditoId, ct2);
            if (credito is null) return Result.Failure<CreditoDto>(CarteraErrores.CreditoNoEncontrado);
            if (!credito.EstaActivo) return Result.Failure<CreditoDto>(CarteraErrores.NoActivo);
            if (command.Valor > credito.Saldo) return Result.Failure<CreditoDto>(CarteraErrores.AbonoExcedeSaldo(credito.Saldo));

            var numero = await consecutivos.SiguienteAsync(TiposConsecutivo.Abono, sesion.SucursalId, PrefijoAbono, ct2);
            Abono abono;
            try
            {
                abono = Abono.Registrar(credito, numero, command.Valor, command.MetodoPago, command.Referencia, sesion.Id,
                    sesion.SucursalId, usuarioId, command.Notas, clock.GetUtcNow());
            }
            catch (DomainException ex)
            {
                return Result.Failure<CreditoDto>(CarteraErrores.Datos(ex));
            }

            db.Abonos.Add(abono);
            await db.SaveChangesAsync(ct2);

            var venta = await db.Ventas.Where(v => v.Id == credito.VentaId).Select(v => v.Numero).FirstOrDefaultAsync(ct2);
            var registro = await caja.RegistrarAsync(sesion.Id,
                [new SolicitudMovimientoCaja(TipoMovimientoCaja.Abono, abono.MetodoPago, abono.Valor, DocumentosCartera.Abono,
                    abono.Id, $"Abono {abono.Numero} al crédito de la venta {venta}")], ct2);
            if (!registro.IsSuccess) return Result.Failure<CreditoDto>(registro.Error!);

            return Result.Success((await LecturaCartera.DetalleAsync(db, creditoId, hoy, ct2))!);
        }, ct);
    }
}

/// <summary>RF-CAR-09: registra un contacto de cobro (canal, resultado, promesa de pago).</summary>
public sealed class RegistrarGestionHandler(
    ICarteraDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<GestionDto>> HandleAsync(Guid creditoId, GestionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<GestionDto>(CarteraErrores.SinUsuario);

        var credito = await db.Creditos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == creditoId, ct);
        if (credito is null) return Result.Failure<GestionDto>(CarteraErrores.CreditoNoEncontrado);

        var hoy = await ContextoCartera.HoyAsync(db, tenant, clock, ct);
        GestionCobro gestion;
        try
        {
            gestion = GestionCobro.Registrar(credito, command.Canal, command.Resultado, command.FechaPromesaPago,
                command.ValorPromesa, command.Nota, usuarioId, hoy, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Result.Failure<GestionDto>(CarteraErrores.Datos(ex));
        }

        // RF-CAR-11: se advierte antes de guardar lo que ya hay (no se bloquea: el usuario decide).
        var advertencias = await AdvertenciasLey2300Async(credito, command.Canal, ct);
        db.Gestiones.Add(gestion);
        await db.SaveChangesAsync(ct);
        var nombre = await db.Usuarios.Where(u => u.Id == usuarioId).Select(u => u.Nombre).FirstOrDefaultAsync(ct);
        return Result.Success(LecturaCartera.Gestion(gestion, nombre) with { Advertencias = advertencias });
    }

    /// <summary>
    /// RN-11 (Ley 2300 de 2023): fuera del horario permitido, más de un contacto en el día o en la semana
    /// (por cualquier canal y cualquiera de sus créditos) o un canal que el cliente no autorizó. Atender al
    /// cliente en la tienda no cuenta.
    /// </summary>
    private async Task<List<string>> AdvertenciasLey2300Async(Credito credito, CanalGestion canal, CancellationToken ct)
    {
        var advertencias = new List<string>();
        if (canal == CanalGestion.PresencialTienda) return advertencias;

        var ahora = clock.GetUtcNow();
        var zona = await db.Empresas.Where(e => e.Id == credito.TenantId).Select(e => e.ZonaHoraria).FirstOrDefaultAsync(ct);
        var local = FechaEmpresa.Local(ahora, zona).DateTime;
        if (!HorarioCobro.Permitido(local, await ContextoCartera.EsFestivoAsync(db, DateOnly.FromDateTime(local), ct)))
        {
            advertencias.Add("Fuera del horario permitido por la Ley 2300: lunes a viernes de 7:00 a. m. a 7:00 p. m. y sábados de "
                + "8:00 a. m. a 3:00 p. m.; nunca domingos ni festivos.");
        }

        var hoy = DateOnly.FromDateTime(local);
        var previos = (await ContactosRecientes.DeClientesAsync(db, [credito.ClienteId], ahora, zona, ct))[credito.ClienteId].ToList();
        var limite = LimiteContactos.Evaluar(previos, canal, hoy);
        if (limite != LimiteContacto.Ninguno) advertencias.Add(ContactosRecientes.Texto(limite, previos, canal, hoy));

        var cliente = await db.Clientes.FirstAsync(c => c.Id == credito.ClienteId, ct);
        if (canal == CanalGestion.Whatsapp && !cliente.AutorizaWhatsapp)
            advertencias.Add("El cliente no autorizó WhatsApp como canal de cobro.");
        else if (canal == CanalGestion.Llamada && !cliente.AutorizaLlamada)
            advertencias.Add("El cliente no autorizó las llamadas como canal de cobro.");
        else if (canal == CanalGestion.Email && !cliente.AutorizaEmail)
            advertencias.Add("El cliente no autorizó el correo como canal de cobro.");
        return advertencias;
    }
}

/// <summary>RN-11: los contactos directos de los últimos días con cada cliente, por todos sus créditos.</summary>
internal static class ContactosRecientes
{
    public static async Task<ILookup<Guid, ContactoPrevio>> DeClientesAsync(
        ICarteraDbContext db, IReadOnlyCollection<Guid> clienteIds, DateTimeOffset ahora, string? zona, CancellationToken ct)
    {
        // Un día de más: el corte exacto se hace con el día de la empresa.
        var desde = ahora.AddDays(-LimiteContactos.DiasSemana - 1);
        var sinContacto = LimiteContactos.SinContacto;
        var gestiones = await (
            from g in db.Gestiones.AsNoTracking()
            join c in db.Creditos.AsNoTracking() on g.CreditoId equals c.Id
            where clienteIds.Contains(c.ClienteId) && g.Fecha > desde
                && g.Canal != CanalGestion.PresencialTienda && !sinContacto.Contains(g.Resultado)
            select new { c.ClienteId, g.Canal, g.Fecha }).ToListAsync(ct);
        return gestiones.ToLookup(g => g.ClienteId, g => new ContactoPrevio(g.Canal, FechaEmpresa.Hoy(g.Fecha, zona)));
    }

    public static string Texto(LimiteContacto limite, IEnumerable<ContactoPrevio> previos, CanalGestion canal, DateOnly hoy) => limite switch
    {
        LimiteContacto.YaHoy =>
            $"Ya hubo un contacto con el cliente hoy, por {Nombre(previos.First(p => p.Dia == hoy).Canal)} (Ley 2300: máximo uno al día).",
        LimiteContacto.OtroCanalEstaSemana =>
            $"En los últimos 7 días ya se contactó al cliente por {Nombre(previos.Where(p => p.Canal != canal).MaxBy(p => p.Dia)!.Canal)} "
            + "(Ley 2300: no se usan varios canales en la misma semana).",
        _ => "Ya hubo un contacto por este canal con el cliente en los últimos 7 días (se recomienda máximo uno por semana).",
    };

    private static string Nombre(CanalGestion canal) => canal switch
    {
        CanalGestion.Llamada => "llamada",
        CanalGestion.Whatsapp => "WhatsApp",
        CanalGestion.Email => "correo",
        _ => "otro medio",
    };
}

/// <summary>Textos que la cartera deja en la caja para enlazar el documento.</summary>
public static class DocumentosCartera
{
    public const string Abono = "abono";
}

internal static class LecturaCartera
{
    public static readonly System.Linq.Expressions.Expression<Func<ClienteRef, ClienteCarteraDto>> Cliente = c =>
        new ClienteCarteraDto(c.Id, c.TipoDocumento, c.NumeroDocumento, c.Nombre, c.Telefono, c.Whatsapp,
            c.AutorizaWhatsapp, c.AutorizaLlamada, c.AutorizaEmail, c.CreditoHabilitado, c.CupoCredito);

    public static PoliticaCreditoDto Politica(PoliticaCredito p, decimal? usura) => new(
        p.RequiereAprobacionPrimerCredito, p.BloquearSiMora, p.HorasValidezSolicitud, p.TipoInteres, p.TasaInteresMensualPct,
        p.TasaEfectivaAnualPct, usura, p.RecargoMoraTipo, p.RecargoMoraValor, p.RecargoMoraPeriodicidad, p.DiasGracia,
        p.RecordatorioWhatsappActivo, p.DiasRecordatorioPrevio, p.RecordarDiaVencimiento, p.RecordarMoraCadaDias,
        p.RecargoMoraTipo == TipoRecargoMora.Ninguno
            ? null
            : "Los recargos por mora también pueden contar como interés para el límite de usura. Valide las condiciones con un contador o abogado.",
        p.ActualizadoEn);

    public static GestionDto Gestion(GestionCobro g, string? usuario) => new(
        g.Id, g.Fecha, g.Canal, g.Resultado, g.FechaPromesaPago, g.ValorPromesa, g.Nota, g.Automatica, g.UsuarioId, usuario);

    /// <summary>Un crédito con todo lo que muestra su pantalla: además, los recargos y los recordatorios.</summary>
    public static async Task<CreditoDto?> DetalleAsync(ICarteraDbContext db, Guid id, DateOnly hoy, CancellationToken ct)
    {
        if ((await CreditosAsync(db, c => c.Id == id, hoy, ct)).FirstOrDefault() is not { } credito) return null;
        return credito with
        {
            Cargos = await db.Cargos.AsNoTracking().Where(k => k.CreditoId == id)
                .OrderByDescending(k => k.Fecha).ThenByDescending(k => k.CreadoEn)
                .Select(k => new CargoDto(k.Id,
                    db.Creditos.Where(c => c.Id == id).SelectMany(c => c.Cuotas).Where(q => q.Id == k.CuotaId).Select(q => (int?)q.Numero).FirstOrDefault(),
                    k.Tipo, k.Valor, k.Fecha, k.Automatico, k.Estado, k.Motivo,
                    db.Usuarios.Where(u => u.Id == k.CondonadoPor).Select(u => u.Nombre).FirstOrDefault(), k.CondonadoEn))
                .ToListAsync(ct),
            Recordatorios = await db.Recordatorios.AsNoTracking().Where(r => r.CreditoId == id)
                .OrderByDescending(r => r.Fecha).ThenByDescending(r => r.CreadoEn)
                .Select(r => new RecordatorioDto(r.Id, r.Tipo, r.Fecha, r.Destino, r.Mensaje, r.Estado, r.MotivoOmision, r.Intentos, r.Error,
                    r.ProveedorMensajeId, r.CostoUsd, r.EnviadoEn, r.GestionCobroId))
                .ToListAsync(ct),
        };
    }

    /// <summary>Créditos completos (con cuotas, abonos y gestiones) que cumplen el filtro.</summary>
    public static async Task<List<CreditoDto>> CreditosAsync(
        ICarteraDbContext db, System.Linq.Expressions.Expression<Func<Credito, bool>> filtro, DateOnly hoy, CancellationToken ct)
    {
        var creditos = await db.Creditos.AsNoTracking().Include(c => c.Cuotas).Where(filtro).ToListAsync(ct);
        if (creditos.Count == 0) return [];

        var ids = creditos.Select(c => c.Id).ToList();
        var ventaIds = creditos.Select(c => c.VentaId).ToList();
        var clienteIds = creditos.Select(c => c.ClienteId).Distinct().ToList();

        var abonos = await db.Abonos.AsNoTracking().Where(a => ids.Contains(a.CreditoId)).OrderBy(a => a.Fecha).ToListAsync(ct);
        var gestiones = await db.Gestiones.AsNoTracking().Where(g => ids.Contains(g.CreditoId)).OrderByDescending(g => g.Fecha).ToListAsync(ct);
        var ventas = await db.Ventas.Where(v => ventaIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Numero, ct);
        var clientes = await db.Clientes.Where(c => clienteIds.Contains(c.Id)).Select(Cliente).ToDictionaryAsync(c => c.Id, ct);
        var usuarioIds = creditos.Select(c => c.ResponsableId)
            .Concat(abonos.Select(a => a.RegistradoPor))
            .Concat(gestiones.Where(g => g.UsuarioId is not null).Select(g => g.UsuarioId!.Value))
            .Distinct().ToList();
        var usuarios = await db.Usuarios.Where(u => usuarioIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nombre, ct);

        return [.. creditos.Select(c =>
        {
            var pendientes = c.Cuotas.Where(k => k.Pendiente > 0).OrderBy(k => k.Numero).ToList();
            var estado = c.EstadoEn(hoy);
            var mora = estado == EstadoCredito.Vencido ? hoy.DayNumber - pendientes[0].FechaVencimiento.DayNumber : 0;
            return new CreditoDto(
                c.Id, c.VentaId, ventas.GetValueOrDefault(c.VentaId, ""), clientes[c.ClienteId], c.SucursalId,
                c.ResponsableId, usuarios.GetValueOrDefault(c.ResponsableId, ""),
                c.ValorTotal, c.CuotaInicial, c.CapitalFinanciado, c.InteresTotal, c.RecargosTotal, c.Saldo,
                c.TipoInteres, c.TasaInteresMensualPct, c.TasaEfectivaAnualPct, c.RecargoMoraTipo, c.RecargoMoraValor,
                c.RecargoMoraPeriodicidad, c.DiasGracia, c.NumeroCuotas, c.Frecuencia, c.FechaInicio, c.FechaVencimientoFinal,
                estado, mora, c.CreadoEn, c.AnuladoEn,
                [.. c.Cuotas.OrderBy(k => k.Numero).Select(k => new CuotaDto(
                    k.Numero, k.FechaVencimiento, k.ValorCapital, k.ValorInteres, k.ValorRecargos, k.Valor, k.ValorPagado,
                    k.Pendiente, k.EstadoEn(hoy)))],
                [.. abonos.Where(a => a.CreditoId == c.Id).Select(a => new AbonoDto(
                    a.Id, a.Numero, a.Fecha, a.Valor, a.MetodoPago, a.Referencia, a.SesionCajaId, a.RegistradoPor,
                    usuarios.GetValueOrDefault(a.RegistradoPor, ""), a.Estado, a.Notas))],
                [.. gestiones.Where(g => g.CreditoId == c.Id).Select(g =>
                    Gestion(g, g.UsuarioId is { } u ? usuarios.GetValueOrDefault(u) : null))]);
        })];
    }
}
