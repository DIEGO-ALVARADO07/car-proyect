using Inventario.Caja.Application;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Application;

/// <param name="VerTodas">Quien aprueba créditos ve todas; el vendedor, solo las suyas.</param>
public sealed record SolicitudesQuery(EstadoSolicitudCredito? Estado, Guid? ClienteId, int? Pagina, int? Tamano, bool VerTodas);

/// <summary>
/// RF-CAR-16: el Dueño aprueba la solicitud. En UNA transacción se registra la venta a crédito (a
/// nombre del vendedor que la pidió y en su caja si sigue abierta; si no, en la de quien aprueba),
/// se crea el crédito y el cliente queda habilitado para crédito (RN-18).
/// </summary>
public sealed class AprobarSolicitudCreditoHandler(
    IVentasDbContext db,
    IRegistroCaja caja,
    ServicioVentas servicio,
    IUnidadDeTrabajo unidad,
    ITenantContext tenant,
    IUsuarioActual usuario,
    INotificador notificador,
    TimeProvider clock)
{
    public async Task<Result<VentaDto>> HandleAsync(Guid id, bool verCostos, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Result.Failure<VentaDto>(VentasErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<VentaDto>(VentasErrores.SinUsuario);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            await db.BloquearSolicitudAsync(id, ct2);
            var solicitud = await db.SolicitudesCredito.FirstOrDefaultAsync(s => s.Id == id, ct2);
            if (solicitud is null) return Result.Failure<VentaDto>(VentasErrores.SolicitudNoEncontrada);
            var ahora = clock.GetUtcNow();
            if (LecturaSolicitudes.Error(solicitud, ahora) is { } error) return Result.Failure<VentaDto>(error);

            var cliente = await db.Clientes.FirstAsync(c => c.Id == solicitud.ClienteId, ct2);
            var sesion = await caja.SesionAbiertaDeUsuarioAsync(solicitud.SolicitadoPor, ct2)
                ?? await caja.SesionAbiertaDelUsuarioAsync(ct2);
            if (sesion is null) return Result.Failure<VentaDto>(VentasErrores.SinCajaParaAprobar);

            var lineas = await servicio.LineasDelCarritoAsync(solicitud.Carrito, ct2);
            if (!lineas.IsSuccess) return Result.Failure<VentaDto>(lineas.Error!);

            cliente.HabilitarCredito(usuarioId, ahora);
            var venta = await servicio.GuardarAsync(new VentaAGuardar(
                TipoVenta.Credito, tenantId, sesion, cliente.Id, solicitud.SolicitadoPor, lineas.Value,
                solicitud.Carrito.DescuentoGeneral,
                [.. solicitud.Carrito.Pagos.Select(p => new PagoNuevo(p.MetodoPago, p.Valor, p.Referencia))],
                solicitud.Carrito.Notas,
                new PlanCreditoCommand(solicitud.NumeroCuotas, solicitud.Frecuencia, solicitud.FechaPrimerVencimiento),
                solicitud.Id), ct2);
            if (!venta.IsSuccess) return Result.Failure<VentaDto>(venta.Error!);

            solicitud.Aprobar(usuarioId, venta.Value, ahora);
            await db.SaveChangesAsync(ct2);
            await notificador.NotificarAsync(new Aviso(EventosNotificacion.CreditoSolicitudResuelta, "Crédito aprobado",
                $"Se aprobó el crédito de {cliente.Nombre} y la venta quedó registrada.")
                { EntidadTipo = "venta", EntidadId = venta.Value, UsuarioDestino = solicitud.SolicitadoPor }, ct2);
            return Result.Success(await servicio.LeerAsync(venta.Value, verCostos, ct2));
        }, ct);
    }
}

/// <summary>RF-CAR-16: el Dueño rechaza la solicitud con motivo. No queda venta.</summary>
public sealed class RechazarSolicitudCreditoHandler(
    IVentasDbContext db, IUnidadDeTrabajo unidad, IUsuarioActual usuario, INotificador notificador, TimeProvider clock)
{
    public async Task<Result<SolicitudCreditoDto>> HandleAsync(Guid id, string? motivo, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<SolicitudCreditoDto>(VentasErrores.SinUsuario);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearSolicitudAsync(id, t);
            var solicitud = await db.SolicitudesCredito.FirstOrDefaultAsync(s => s.Id == id, t);
            if (solicitud is null) return Result.Failure<SolicitudCreditoDto>(VentasErrores.SolicitudNoEncontrada);
            var ahora = clock.GetUtcNow();
            if (LecturaSolicitudes.Error(solicitud, ahora) is { } error) return Result.Failure<SolicitudCreditoDto>(error);

            try { solicitud.Rechazar(motivo, usuarioId, ahora); }
            catch (DomainException ex) { return Result.Failure<SolicitudCreditoDto>(VentasErrores.Datos(ex)); }

            await db.SaveChangesAsync(t);
            await notificador.NotificarAsync(new Aviso(EventosNotificacion.CreditoSolicitudResuelta, "Crédito rechazado",
                $"Se rechazó la solicitud de crédito por {Formato.Pesos(solicitud.Total)}." + (string.IsNullOrWhiteSpace(motivo) ? "" : $" Motivo: {motivo.Trim()}"))
                { EntidadTipo = "solicitud_credito", EntidadId = solicitud.Id, UsuarioDestino = solicitud.SolicitadoPor }, t);
            return Result.Success((await LecturaSolicitudes.SolicitudAsync(db, id, ahora, t))!);
        }, ct);
    }
}

/// <summary>El vendedor que la pidió (o el Dueño) retira una solicitud pendiente.</summary>
public sealed class CancelarSolicitudCreditoHandler(IVentasDbContext db, IUnidadDeTrabajo unidad, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<SolicitudCreditoDto>> HandleAsync(Guid id, bool puedeAprobar, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<SolicitudCreditoDto>(VentasErrores.SinUsuario);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearSolicitudAsync(id, t);
            var solicitud = await db.SolicitudesCredito.FirstOrDefaultAsync(s => s.Id == id, t);
            if (solicitud is null || (!puedeAprobar && solicitud.SolicitadoPor != usuarioId))
                return Result.Failure<SolicitudCreditoDto>(VentasErrores.SolicitudNoEncontrada);
            var ahora = clock.GetUtcNow();
            if (LecturaSolicitudes.Error(solicitud, ahora) is { } error) return Result.Failure<SolicitudCreditoDto>(error);

            solicitud.Cancelar(usuarioId, ahora);
            await db.SaveChangesAsync(t);
            return Result.Success((await LecturaSolicitudes.SolicitudAsync(db, id, ahora, t))!);
        }, ct);
    }
}

/// <summary>RF-CAR-16: bandeja de solicitudes (el Dueño ve todas; el vendedor, las suyas).</summary>
public sealed class ListarSolicitudesCreditoHandler(IVentasDbContext db, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<Pagina<SolicitudCreditoDto>>> HandleAsync(SolicitudesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<Pagina<SolicitudCreditoDto>>(VentasErrores.SinUsuario);

        var ahora = clock.GetUtcNow();
        var (numero, tamano) = Paginacion.Normalizar(query.Pagina, query.Tamano);
        var solicitudes = db.SolicitudesCredito.AsNoTracking();
        if (!query.VerTodas) solicitudes = solicitudes.Where(s => s.SolicitadoPor == usuarioId);
        if (query.ClienteId is { } clienteId) solicitudes = solicitudes.Where(s => s.ClienteId == clienteId);
        solicitudes = query.Estado switch
        {
            EstadoSolicitudCredito.Pendiente => solicitudes.Where(s => s.Estado == EstadoSolicitudCredito.Pendiente && s.ExpiraEn > ahora),
            EstadoSolicitudCredito.Vencida => solicitudes.Where(s => s.Estado == EstadoSolicitudCredito.Vencida
                || (s.Estado == EstadoSolicitudCredito.Pendiente && s.ExpiraEn <= ahora)),
            { } estado => solicitudes.Where(s => s.Estado == estado),
            null => solicitudes,
        };

        var total = await solicitudes.CountAsync(ct);
        var pagina = await solicitudes.OrderByDescending(s => s.CreadoEn)
            .Skip((numero - 1) * tamano).Take(tamano).ToListAsync(ct);
        var items = await LecturaSolicitudes.SolicitudesAsync(db, pagina, ahora, ct);
        return Result.Success(new Pagina<SolicitudCreditoDto>(items, numero, tamano, total));
    }
}

public sealed class ObtenerSolicitudCreditoHandler(IVentasDbContext db, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<SolicitudCreditoDto>> HandleAsync(Guid id, bool verTodas, CancellationToken ct)
    {
        var solicitud = await LecturaSolicitudes.SolicitudAsync(db, id, clock.GetUtcNow(), ct);
        return solicitud is null || (!verTodas && solicitud.SolicitadoPor != usuario.UsuarioId)
            ? Result.Failure<SolicitudCreditoDto>(VentasErrores.SolicitudNoEncontrada)
            : Result.Success(solicitud);
    }
}

internal static class LecturaSolicitudes
{
    /// <summary>Error si la solicitud ya no se puede resolver (vencida o ya resuelta).</summary>
    public static AppError? Error(SolicitudCredito solicitud, DateTimeOffset ahora) => solicitud.EstadoEn(ahora) switch
    {
        EstadoSolicitudCredito.Pendiente => null,
        EstadoSolicitudCredito.Vencida => VentasErrores.SolicitudVencida,
        _ => VentasErrores.SolicitudResuelta,
    };

    public static async Task<SolicitudCreditoDto?> SolicitudAsync(IVentasDbContext db, Guid id, DateTimeOffset ahora, CancellationToken ct)
    {
        var solicitud = await db.SolicitudesCredito.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return solicitud is null ? null : (await SolicitudesAsync(db, [solicitud], ahora, ct))[0];
    }

    /// <summary>Las solicitudes con su cliente y su vendedor, con las mismas consultas para una que para una página.</summary>
    public static async Task<List<SolicitudCreditoDto>> SolicitudesAsync(
        IVentasDbContext db, IReadOnlyList<SolicitudCredito> solicitudes, DateTimeOffset ahora, CancellationToken ct)
    {
        var clienteIds = solicitudes.Select(s => s.ClienteId).Distinct().ToList();
        var vendedorIds = solicitudes.Select(s => s.SolicitadoPor).Distinct().ToList();
        var clientes = await db.Clientes.AsNoTracking().Where(c => clienteIds.Contains(c.Id))
            .Select(c => new ClienteResumenDto(c.Id, c.TipoDocumento, c.NumeroDocumento, c.Nombre, c.Telefono))
            .ToDictionaryAsync(c => c.Id, ct);
        var vendedores = await db.Usuarios.Where(u => vendedorIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nombre, ct);

        return [.. solicitudes.Select(s => new SolicitudCreditoDto(
            s.Id, s.SucursalId, clientes[s.ClienteId], s.SolicitadoPor, vendedores.GetValueOrDefault(s.SolicitadoPor, ""), s.Total,
            s.CuotaInicial, s.NumeroCuotas, s.Frecuencia, s.FechaPrimerVencimiento, s.EstadoEn(ahora), s.CreadoEn, s.ExpiraEn,
            s.ResueltoPor, s.ResueltoEn, s.MotivoRechazo, s.VentaId, s.Carrito.Lineas, s.Carrito.DescuentoGeneral, s.Carrito.Pagos,
            s.Carrito.Notas))];
    }
}
