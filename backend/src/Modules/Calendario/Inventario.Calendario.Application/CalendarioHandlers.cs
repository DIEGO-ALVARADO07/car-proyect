using Inventario.Caja.Application;
using Inventario.Caja.Domain;
using Inventario.Calendario.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Calendario.Application;

public sealed record PagoOcurrenciaCommand(decimal? MontoPagado, MetodoPago MetodoPago, bool DesdeCaja, DateOnly? FechaPago);

/// <summary>RF-CAL-01: crea una obligación única o recurrente.</summary>
public sealed class CrearObligacionHandler(
    ICalendarioDbContext db, IRegistroGastos gastos, ITenantContext tenant, IUsuarioActual usuario, IUnidadDeTrabajo unidad,
    INotificador notificador, TimeProvider clock)
{
    public async Task<Result<ObligacionDto>> HandleAsync(DatosObligacion datos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ObligacionDto>(CalendarioErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ObligacionDto>(CalendarioErrores.SinUsuario);
        if (await ValidacionesObligacion.ValidarAsync(db, gastos, datos, ct) is { } error) return Result.Failure<ObligacionDto>(error);

        Obligacion obligacion;
        try { obligacion = Obligacion.Crear(tenantId, datos, null, usuarioId, clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure<ObligacionDto>(CalendarioErrores.Datos(ex)); }

        return await unidad.EjecutarAsync(async t =>
        {
            db.Obligaciones.Add(obligacion);
            await db.SaveChangesAsync(t);
            var dto = (await LecturaCalendario.ObligacionAsync(db, obligacion.Id, tenant, clock, t))!;
            await AvisoCalendario.ObligacionAsync(notificador, dto, "Nueva obligación de pago", t);
            return Result.Success(dto);
        }, ct);
    }
}

/// <summary>Cambia la regla de una obligación; lo ya pagado, ajustado u omitido se conserva.</summary>
public sealed class ActualizarObligacionHandler(
    ICalendarioDbContext db, IRegistroGastos gastos, ITenantContext tenant, IUnidadDeTrabajo unidad, INotificador notificador, TimeProvider clock)
{
    public async Task<Result<ObligacionDto>> HandleAsync(Guid id, DatosObligacion datos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearObligacionAsync(id, t);
            var obligacion = await db.Obligaciones.FirstOrDefaultAsync(o => o.Id == id, t);
            if (obligacion is null) return Result.Failure<ObligacionDto>(CalendarioErrores.ObligacionNoEncontrada);
            if (await ValidacionesObligacion.ValidarAsync(db, gastos, datos, t) is { } error) return Result.Failure<ObligacionDto>(error);

            try { obligacion.Actualizar(datos, clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<ObligacionDto>(CalendarioErrores.Datos(ex)); }

            await db.SaveChangesAsync(t);
            var dto = (await LecturaCalendario.ObligacionAsync(db, id, tenant, clock, t))!;
            await AvisoCalendario.ObligacionAsync(notificador, dto, "Cambió una obligación de pago", t);
            return Result.Success(dto);
        }, ct);
    }
}

/// <summary>Activa o desactiva una obligación (desactivada no genera más vencimientos).</summary>
public sealed class CambiarEstadoObligacionHandler(ICalendarioDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<ObligacionDto>> HandleAsync(Guid id, bool activa, CancellationToken ct)
    {
        var obligacion = await db.Obligaciones.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (obligacion is null) return Result.Failure<ObligacionDto>(CalendarioErrores.ObligacionNoEncontrada);
        obligacion.CambiarEstado(activa, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Result.Success((await LecturaCalendario.ObligacionAsync(db, id, tenant, clock, ct))!);
    }
}

public sealed class ObtenerObligacionHandler(ICalendarioDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<ObligacionDto>> HandleAsync(Guid id, CancellationToken ct) =>
        await LecturaCalendario.ObligacionAsync(db, id, tenant, clock, ct) is { } dto
            ? Result.Success(dto)
            : Result.Failure<ObligacionDto>(CalendarioErrores.ObligacionNoEncontrada);
}

/// <summary>Las obligaciones de la empresa (activas primero, por nombre).</summary>
public sealed class ListarObligacionesHandler(ICalendarioDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<List<ObligacionDto>> HandleAsync(bool? activa, Guid? proveedorId, CancellationToken ct)
    {
        var obligaciones = db.Obligaciones.AsNoTracking();
        if (activa is { } a) obligaciones = obligaciones.Where(o => o.Activa == a);
        if (proveedorId is { } p) obligaciones = obligaciones.Where(o => o.ProveedorId == p);
        var lista = await obligaciones.OrderByDescending(o => o.Activa).ThenBy(o => o.Nombre).ToListAsync(ct);
        return await LecturaCalendario.ObligacionesAsync(db, lista, tenant, clock, ct);
    }
}

/// <summary>RF-CAL-02: vista de calendario (un mes o cualquier rango de hasta 400 días).</summary>
public sealed class CalendarioHandler(ICalendarioDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<CalendarioDto>> HandleAsync(DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        if (hasta < desde || hasta.DayNumber - desde.DayNumber > 400) return Result.Failure<CalendarioDto>(CalendarioErrores.RangoInvalido);
        var hoy = await LecturaCalendario.HoyAsync(db, tenant, clock, ct);
        var ocurrencias = await LecturaCalendario.OcurrenciasAsync(db, desde, hasta, hoy, ct);
        return Result.Success(Resumen(desde, hasta, ocurrencias));
    }

    internal static CalendarioDto Resumen(DateOnly desde, DateOnly hasta, List<OcurrenciaDto> ocurrencias) => new(
        desde, hasta,
        ocurrencias.Where(o => o.Estado == EstadoOcurrencia.Pendiente).Sum(o => o.Monto),
        ocurrencias.Where(o => o.Estado == EstadoOcurrencia.Vencido).Sum(o => o.Monto),
        ocurrencias.Where(o => o.Estado == EstadoOcurrencia.Pagado).Sum(o => o.MontoPagado ?? o.Monto),
        ocurrencias);
}

/// <summary>
/// RF-CAL-02: próximos pagos: lo vencido sin pagar del último año y lo que vence en los próximos
/// N días (30 por defecto), lo más urgente primero.
/// </summary>
public sealed class ProximosPagosHandler(ICalendarioDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<CalendarioDto>> HandleAsync(int? dias, CancellationToken ct)
    {
        var hoy = await LecturaCalendario.HoyAsync(db, tenant, clock, ct);
        var desde = hoy.AddDays(-365);
        var hasta = hoy.AddDays(Math.Clamp(dias ?? 30, 1, 365));
        var ocurrencias = (await LecturaCalendario.OcurrenciasAsync(db, desde, hasta, hoy, ct))
            .Where(o => o.Estado is EstadoOcurrencia.Pendiente or EstadoOcurrencia.Vencido)
            .ToList();
        return Result.Success(CalendarioHandler.Resumen(hoy, hasta, ocurrencias));
    }
}

/// <summary>RF-CAL-03: ajusta el monto o la fecha de UNA ocurrencia sin cambiar las demás.</summary>
public sealed class AjustarOcurrenciaHandler(
    ICalendarioDbContext db, ITenantContext tenant, IUsuarioActual usuario, IUnidadDeTrabajo unidad, INotificador notificador, TimeProvider clock)
{
    public async Task<Result<OcurrenciaDto>> HandleAsync(
        Guid obligacionId, DateOnly fechaOriginal, decimal? monto, DateOnly? fecha, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<OcurrenciaDto>(CalendarioErrores.SinUsuario);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearObligacionAsync(obligacionId, t);
            var ocurrencia = await Ocurrencias.ObtenerOCrearAsync(db, obligacionId, fechaOriginal, t);
            if (!ocurrencia.IsSuccess) return Result.Failure<OcurrenciaDto>(ocurrencia.Error!);

            try { ocurrencia.Value.Ajustar(monto, fecha, usuarioId, clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<OcurrenciaDto>(CalendarioErrores.Estado(ex)); }

            await db.SaveChangesAsync(t);
            var dto = await LecturaCalendario.OcurrenciaAsync(db, obligacionId, fechaOriginal, tenant, clock, t);
            await notificador.NotificarAsync(new Aviso(EventosNotificacion.CalendarioModificado, "Cambió una fecha de pago",
                $"{dto.Nombre}: el pago del {Formato.Fecha(fechaOriginal)} ahora es de {Formato.Pesos(dto.Monto)} y vence el {Formato.Fecha(dto.FechaVencimiento)}.")
            {
                EntidadTipo = "obligacion",
                EntidadId = obligacionId,
            }, t);
            return Result.Success(dto);
        }, ct);
    }
}

/// <summary>Esta vez no se paga: la ocurrencia queda omitida.</summary>
public sealed class OmitirOcurrenciaHandler(
    ICalendarioDbContext db, IUnidadDeTrabajo unidad, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<OcurrenciaDto>> HandleAsync(Guid obligacionId, DateOnly fechaOriginal, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<OcurrenciaDto>(CalendarioErrores.SinUsuario);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearObligacionAsync(obligacionId, t);
            var ocurrencia = await Ocurrencias.ObtenerOCrearAsync(db, obligacionId, fechaOriginal, t);
            if (!ocurrencia.IsSuccess) return Result.Failure<OcurrenciaDto>(ocurrencia.Error!);

            try { ocurrencia.Value.Omitir(usuarioId, clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<OcurrenciaDto>(CalendarioErrores.Estado(ex)); }

            await db.SaveChangesAsync(t);
            return Result.Success(await LecturaCalendario.OcurrenciaAsync(db, obligacionId, fechaOriginal, tenant, clock, t));
        }, ct);
    }
}

/// <summary>
/// RF-CAL-04: marca la ocurrencia como pagada y, en la misma transacción, registra el gasto en el
/// flujo de caja (y en la caja abierta, si se paga desde ella).
/// </summary>
public sealed class PagarOcurrenciaHandler(
    ICalendarioDbContext db, IRegistroGastos gastos, IUnidadDeTrabajo unidad, ITenantContext tenant, IUsuarioActual usuario,
    TimeProvider clock)
{
    public async Task<Result<OcurrenciaDto>> HandleAsync(
        Guid obligacionId, DateOnly fechaOriginal, PagoOcurrenciaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<OcurrenciaDto>(CalendarioErrores.SinUsuario);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            await db.BloquearObligacionAsync(obligacionId, ct2);
            var ocurrencia = await Ocurrencias.ObtenerOCrearAsync(db, obligacionId, fechaOriginal, ct2);
            if (!ocurrencia.IsSuccess) return Result.Failure<OcurrenciaDto>(ocurrencia.Error!);
            var pago = ocurrencia.Value;
            if (pago.Estado != EstadoOcurrencia.Pendiente)
                return Result.Failure<OcurrenciaDto>(CalendarioErrores.Estado(new DomainException("Esa ocurrencia ya está pagada u omitida.")));

            var obligacion = await db.Obligaciones.AsNoTracking().FirstAsync(o => o.Id == obligacionId, ct2);
            var hoy = await LecturaCalendario.HoyAsync(db, tenant, clock, ct2);
            var monto = command.MontoPagado ?? pago.Monto;
            var fechaPago = command.FechaPago ?? hoy;

            var gasto = await gastos.RegistrarAsync(new GastoNuevo(
                obligacion.CategoriaGastoId, $"{obligacion.Nombre} (vence {pago.FechaVencimiento:yyyy-MM-dd})", monto,
                command.MetodoPago, fechaPago, command.DesdeCaja, obligacion.SucursalId), ct2);
            if (!gasto.IsSuccess) return Result.Failure<OcurrenciaDto>(gasto.Error!);

            pago.Pagar(monto, fechaPago, gasto.Value, usuarioId, clock.GetUtcNow());
            await db.SaveChangesAsync(ct2);
            return Result.Success(await LecturaCalendario.OcurrenciaAsync(db, obligacionId, fechaOriginal, tenant, clock, ct2));
        }, ct);
    }
}

/// <summary>Implementación del contrato que usa Compras (RF-COM-07).</summary>
internal sealed class RegistroObligaciones(
    ICalendarioDbContext db, IRegistroGastos gastos, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock) : IRegistroObligaciones
{
    public async Task<Result<Guid>> CrearDeRecepcionAsync(ObligacionDeRecepcion recepcion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recepcion);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<Guid>(CalendarioErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<Guid>(CalendarioErrores.SinUsuario);

        var categoria = await gastos.CategoriaAsync(CategoriaGasto.ComprasProveedores, ct);
        Obligacion obligacion;
        try
        {
            obligacion = Obligacion.Crear(tenantId, new DatosObligacion(
                recepcion.Nombre, null, categoria, recepcion.ProveedorId, recepcion.SucursalId, recepcion.Total,
                TipoObligacion.Unica, null, recepcion.FechaVencimiento, null, DiasAviso: 3, NotificarWhatsapp: true),
                recepcion.RecepcionId, usuarioId, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Result.Failure<Guid>(CalendarioErrores.Datos(ex));
        }

        db.Obligaciones.Add(obligacion);
        await db.SaveChangesAsync(ct);
        return Result.Success(obligacion.Id);
    }
}

internal static class ValidacionesObligacion
{
    public static async Task<AppError?> ValidarAsync(
        ICalendarioDbContext db, IRegistroGastos gastos, DatosObligacion datos, CancellationToken ct)
    {
        if (!await gastos.CategoriaActivaAsync(datos.CategoriaGastoId, ct)) return CalendarioErrores.CategoriaInvalida;
        if (datos.ProveedorId is { } proveedorId && !await db.Proveedores.AnyAsync(p => p.Id == proveedorId, ct))
            return CalendarioErrores.ProveedorNoEncontrado;
        return null;
    }
}

internal static class Ocurrencias
{
    /// <summary>La ocurrencia guardada o, si solo existe en la regla, una nueva lista para guardar.</summary>
    public static async Task<Result<ObligacionPago>> ObtenerOCrearAsync(
        ICalendarioDbContext db, Guid obligacionId, DateOnly fechaOriginal, CancellationToken ct)
    {
        var guardada = await db.Ocurrencias.FirstOrDefaultAsync(o => o.ObligacionId == obligacionId && o.FechaOriginal == fechaOriginal, ct);
        if (guardada is not null) return Result.Success(guardada);

        var obligacion = await db.Obligaciones.AsNoTracking().FirstOrDefaultAsync(o => o.Id == obligacionId, ct);
        if (obligacion is null) return Result.Failure<ObligacionPago>(CalendarioErrores.ObligacionNoEncontrada);
        if (!obligacion.TieneOcurrencia(fechaOriginal)) return Result.Failure<ObligacionPago>(CalendarioErrores.OcurrenciaNoEncontrada);

        var nueva = ObligacionPago.Desde(obligacion, fechaOriginal);
        db.Ocurrencias.Add(nueva);
        return Result.Success(nueva);
    }
}

internal static class LecturaCalendario
{
    public static async Task<DateOnly> HoyAsync(ICalendarioDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct)
    {
        var zona = tenant.TenantId is { } tenantId
            ? await db.Empresas.Where(e => e.Id == tenantId).Select(e => e.ZonaHoraria).FirstOrDefaultAsync(ct)
            : null;
        return FechaEmpresa.Hoy(clock.GetUtcNow(), zona);
    }

    /// <summary>
    /// Une las ocurrencias de la regla con las guardadas (ajustadas, pagadas u omitidas). Una
    /// ocurrencia ajustada aparece por su fecha de vencimiento nueva.
    /// </summary>
    public static async Task<List<OcurrenciaDto>> OcurrenciasAsync(
        ICalendarioDbContext db, DateOnly desde, DateOnly hasta, DateOnly hoy, CancellationToken ct)
    {
        var guardadas = (await db.Ocurrencias.AsNoTracking()
            .Where(p => (p.FechaVencimiento >= desde && p.FechaVencimiento <= hasta) || (p.FechaOriginal >= desde && p.FechaOriginal <= hasta))
            .ToListAsync(ct)).ToLookup(p => p.ObligacionId);
        var conGuardadas = guardadas.Select(g => g.Key).ToList();

        // Las que tienen algo guardado en el rango (una ocurrencia ajustada pudo moverse de fecha) y las que
        // la regla puede poner en él. Una obligación única ya pasada no se lee: cada factura de compra deja
        // una y se acumulan. Los 31 días: el día de vencimiento puede caer antes que la fecha de inicio.
        var ultimoInicio = hasta.AddDays(31);
        var obligaciones = await db.Obligaciones.AsNoTracking()
            .Where(o => conGuardadas.Contains(o.Id)
                || (o.Activa && o.FechaInicio <= ultimoInicio && (o.FechaFin == null || o.FechaFin >= desde)
                    && (o.Tipo != TipoObligacion.Unica || o.FechaInicio >= desde)))
            .ToListAsync(ct);
        var nombres = await NombresAsync(db, obligaciones, ct);

        var resultado = new List<OcurrenciaDto>();
        foreach (var o in obligaciones)
        {
            var propias = guardadas[o.Id].ToDictionary(p => p.FechaOriginal);
            foreach (var fecha in o.FechasEntre(desde, hasta).Where(f => !propias.ContainsKey(f)))
                resultado.Add(Dto(o, nombres, null, fecha, hoy));
            foreach (var p in propias.Values.Where(p => p.FechaVencimiento >= desde && p.FechaVencimiento <= hasta))
                resultado.Add(Dto(o, nombres, p, p.FechaOriginal, hoy));
        }
        return [.. resultado.OrderBy(r => r.FechaVencimiento).ThenBy(r => r.Nombre, StringComparer.CurrentCulture)];
    }

    public static async Task<OcurrenciaDto> OcurrenciaAsync(
        ICalendarioDbContext db, Guid obligacionId, DateOnly fechaOriginal, ITenantContext tenant, TimeProvider clock, CancellationToken ct)
    {
        var obligacion = await db.Obligaciones.AsNoTracking().FirstAsync(o => o.Id == obligacionId, ct);
        var guardada = await db.Ocurrencias.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ObligacionId == obligacionId && p.FechaOriginal == fechaOriginal, ct);
        var nombres = await NombresAsync(db, [obligacion], ct);
        return Dto(obligacion, nombres, guardada, fechaOriginal, await HoyAsync(db, tenant, clock, ct));
    }

    public static async Task<ObligacionDto?> ObligacionAsync(
        ICalendarioDbContext db, Guid id, ITenantContext tenant, TimeProvider clock, CancellationToken ct)
    {
        var o = await db.Obligaciones.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return o is null ? null : (await ObligacionesAsync(db, [o], tenant, clock, ct))[0];
    }

    /// <summary>Las obligaciones con sus nombres y su próximo vencimiento, con las mismas consultas para una que para cien.</summary>
    public static async Task<List<ObligacionDto>> ObligacionesAsync(
        ICalendarioDbContext db, IReadOnlyList<Obligacion> obligaciones, ITenantContext tenant, TimeProvider clock, CancellationToken ct)
    {
        if (obligaciones.Count == 0) return [];
        var nombres = await NombresAsync(db, obligaciones, ct);
        var hoy = await HoyAsync(db, tenant, clock, ct);
        var desde = hoy.AddDays(-365);
        var ids = obligaciones.Select(o => o.Id).ToList();
        var cerradas = (await db.Ocurrencias.AsNoTracking()
            .Where(p => ids.Contains(p.ObligacionId) && p.Estado != EstadoOcurrencia.Pendiente && p.FechaOriginal >= desde)
            .Select(p => new { p.ObligacionId, p.FechaOriginal }).ToListAsync(ct))
            .ToLookup(p => p.ObligacionId, p => p.FechaOriginal);

        return [.. obligaciones.Select(o =>
        {
            // El próximo vencimiento sin pagar: el más antiguo pendiente desde un año atrás.
            var proximo = o.FechasEntre(desde, hoy.AddDays(800)).Except(cerradas[o.Id]).Cast<DateOnly?>().FirstOrDefault();
            return new ObligacionDto(
                o.Id, o.Nombre, o.Descripcion, o.CategoriaGastoId, nombres.Categorias.GetValueOrDefault(o.CategoriaGastoId, ""),
                o.ProveedorId, o.ProveedorId is { } p ? nombres.Proveedores.GetValueOrDefault(p) : null, o.SucursalId, o.RecepcionId,
                o.MontoEstimado, o.Tipo, o.Frecuencia, o.DiaVencimiento, o.FechaInicio, o.FechaFin, o.DiasAviso, o.NotificarWhatsapp,
                o.Activa, proximo, o.CreadoEn);
        })];
    }

    private sealed record Nombres(Dictionary<Guid, string> Categorias, Dictionary<Guid, string> Proveedores);

    private static async Task<Nombres> NombresAsync(ICalendarioDbContext db, IReadOnlyList<Obligacion> obligaciones, CancellationToken ct)
    {
        var categorias = obligaciones.Select(o => o.CategoriaGastoId).Distinct().ToList();
        var proveedores = obligaciones.Where(o => o.ProveedorId is not null).Select(o => o.ProveedorId!.Value).Distinct().ToList();
        return new Nombres(
            await db.CategoriasGasto.Where(c => categorias.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nombre, ct),
            await db.Proveedores.Where(p => proveedores.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Nombre, ct));
    }

    private static OcurrenciaDto Dto(Obligacion o, Nombres nombres, ObligacionPago? guardada, DateOnly fechaOriginal, DateOnly hoy)
    {
        var vencimiento = guardada?.FechaVencimiento ?? fechaOriginal;
        var estado = guardada?.EstadoEn(hoy) ?? (vencimiento < hoy ? EstadoOcurrencia.Vencido : EstadoOcurrencia.Pendiente);
        return new OcurrenciaDto(
            o.Id, o.Nombre, nombres.Categorias.GetValueOrDefault(o.CategoriaGastoId, ""),
            o.ProveedorId is { } p ? nombres.Proveedores.GetValueOrDefault(p) : null,
            fechaOriginal, vencimiento, guardada?.Monto ?? o.MontoEstimado, estado,
            guardada is not null && (guardada.FechaVencimiento != fechaOriginal || guardada.Monto != o.MontoEstimado),
            guardada?.PagadoEn, guardada?.MontoPagado, guardada?.GastoId, vencimiento.DayNumber - hoy.DayNumber);
    }
}

/// <summary>RF-CAL-06: crear o cambiar una obligación avisa a los vendedores (CALENDARIO_MODIFICADO).</summary>
internal static class AvisoCalendario
{
    public static Task ObligacionAsync(INotificador notificador, ObligacionDto obligacion, string titulo, CancellationToken ct)
    {
        var vence = obligacion.ProximoVencimiento is { } fecha ? $", próximo vencimiento el {Formato.Fecha(fecha)}" : "";
        return notificador.NotificarAsync(new Aviso(EventosNotificacion.CalendarioModificado, titulo,
            $"{obligacion.Nombre}: {Formato.Pesos(obligacion.MontoEstimado)}{vence}.")
        {
            EntidadTipo = "obligacion",
            EntidadId = obligacion.Id,
        }, ct);
    }
}
