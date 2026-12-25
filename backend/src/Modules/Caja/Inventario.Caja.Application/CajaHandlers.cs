using Inventario.Caja.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Caja.Application;

/// <param name="SucursalId">Null = sucursal principal.</param>
public sealed record AbrirCajaCommand(Guid? SucursalId, decimal MontoApertura);

/// <param name="Valor">Siempre positivo; el sentido lo da el tipo (retiro resta, ingreso suma).</param>
/// <param name="VerTodas">Supervisor: puede operar la caja de otro vendedor.</param>
public sealed record MovimientoManualCommand(
    Guid SesionId, TipoMovimientoCaja Tipo, MetodoPago? MetodoPago, decimal Valor, string? Descripcion, bool VerTodas);

public sealed record CerrarCajaCommand(Guid SesionId, decimal EfectivoContado, string? Justificacion, bool VerTodas);

public sealed record SesionesQuery(
    Guid? UsuarioId, Guid? SucursalId, EstadoSesionCaja? Estado, DateTimeOffset? Desde, DateTimeOffset? Hasta,
    int? Pagina, int? Tamano, bool VerTodas);

/// <summary>
/// RF-CAJ-01: el vendedor abre su caja con el monto inicial. Solo una sesión abierta por caja y
/// por vendedor; la caja del vendedor en esa sucursal se crea la primera vez.
/// </summary>
public sealed class AbrirCajaHandler(ICajaDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<SesionCajaDto>> HandleAsync(AbrirCajaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<SesionCajaDto>(CajaErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<SesionCajaDto>(CajaErrores.SinUsuario);

        var abierta = await db.Sesiones.AsNoTracking()
            .Where(s => s.UsuarioId == usuarioId && s.Estado == EstadoSesionCaja.Abierta)
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        if (abierta is { } abiertaId) return Result.Failure<SesionCajaDto>(CajaErrores.YaAbierta(abiertaId));

        // RF-PLT-05: si el usuario tiene sucursales asignadas, solo abre caja en ellas (sin elegir: la
        // principal si la tiene asignada, si no la primera de las suyas).
        var asignadas = await db.SucursalesDeUsuario.Where(s => s.UsuarioId == usuarioId).Select(s => s.SucursalId).ToListAsync(ct);
        var sucursalId = await db.Sucursales
            .Where(s => s.Activa && (command.SucursalId != null ? s.Id == command.SucursalId
                : asignadas.Count == 0 ? s.EsPrincipal : asignadas.Contains(s.Id)))
            .OrderByDescending(s => s.EsPrincipal).ThenBy(s => s.Nombre)
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        if (sucursalId is null) return Result.Failure<SesionCajaDto>(CajaErrores.SucursalNoEncontrada);
        if (asignadas.Count > 0 && !asignadas.Contains(sucursalId.Value)) return Result.Failure<SesionCajaDto>(CajaErrores.SucursalNoAsignada);

        var ahora = clock.GetUtcNow();
        var caja = await db.Cajas.FirstOrDefaultAsync(c => c.SucursalId == sucursalId && c.UsuarioId == usuarioId, ct);
        if (caja is null)
        {
            var nombre = await db.Usuarios.Where(u => u.Id == usuarioId).Select(u => u.Nombre).FirstOrDefaultAsync(ct);
            caja = CajaRegistradora.ParaUsuario(tenantId, sucursalId.Value, usuarioId, nombre ?? "vendedor", ahora);
            db.Cajas.Add(caja);
        }
        if (!caja.Activa) return Result.Failure<SesionCajaDto>(CajaErrores.CajaInactiva);

        SesionCaja sesion;
        try { sesion = SesionCaja.Abrir(caja, usuarioId, command.MontoApertura, ahora); }
        catch (DomainException ex) { return Result.Failure<SesionCajaDto>(CajaErrores.Datos(ex)); }

        db.Sesiones.Add(sesion);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.EsDuplicado())
        {
            // Dos aperturas simultáneas: los índices únicos dejan pasar solo una.
            return Result.Failure<SesionCajaDto>(
                AppError.Conflict("caja.sesion_abierta", "Ya tienes una caja abierta: ciérrala antes de abrir otra."));
        }

        return Result.Success((await LecturaCaja.SesionAsync(db, sesion.Id, ct))!);
    }
}

/// <summary>Una sesión con su libro de caja y totales. Null = la sesión abierta del usuario.</summary>
public sealed class ObtenerSesionCajaHandler(ICajaDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<SesionCajaDto>> HandleAsync(Guid? sesionId, bool verTodas, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<SesionCajaDto>(CajaErrores.SinUsuario);

        var id = sesionId ?? await db.Sesiones.AsNoTracking()
            .Where(s => s.UsuarioId == usuarioId && s.Estado == EstadoSesionCaja.Abierta)
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        if (id is null) return Result.Failure<SesionCajaDto>(CajaErrores.SinSesion);

        var sesion = await LecturaCaja.SesionAsync(db, id.Value, ct);
        // RN-12: el vendedor solo ve su propia caja; el Dueño ve todas.
        if (sesion is null || (!verTodas && sesion.UsuarioId != usuarioId))
            return Result.Failure<SesionCajaDto>(CajaErrores.SesionNoEncontrada);
        return Result.Success(sesion);
    }
}

/// <summary>Historial de sesiones de caja, la más reciente primero.</summary>
public sealed class ListarSesionesCajaHandler(ICajaDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<Pagina<SesionCajaResumenDto>>> HandleAsync(SesionesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<Pagina<SesionCajaResumenDto>>(CajaErrores.SinUsuario);

        var (numero, tamano) = Paginacion.Normalizar(query.Pagina, query.Tamano);
        var sesiones = db.Sesiones.AsNoTracking();
        if (!query.VerTodas) sesiones = sesiones.Where(s => s.UsuarioId == usuarioId);
        else if (query.UsuarioId is { } filtroUsuario) sesiones = sesiones.Where(s => s.UsuarioId == filtroUsuario);
        if (query.SucursalId is { } sucursalId) sesiones = sesiones.Where(s => s.SucursalId == sucursalId);
        if (query.Estado is { } estado) sesiones = sesiones.Where(s => s.Estado == estado);
        if (query.Desde is { } desde) sesiones = sesiones.Where(s => s.AbiertaEn >= desde);
        if (query.Hasta is { } hasta) sesiones = sesiones.Where(s => s.AbiertaEn <= hasta);

        var total = await sesiones.CountAsync(ct);
        var items = await sesiones
            .OrderByDescending(s => s.AbiertaEn).ThenByDescending(s => s.Id)
            .Skip((numero - 1) * tamano).Take(tamano)
            .Select(s => new SesionCajaResumenDto(
                s.Id,
                db.Cajas.Where(c => c.Id == s.CajaId).Select(c => c.Nombre).FirstOrDefault() ?? "",
                s.SucursalId,
                s.UsuarioId,
                db.Usuarios.Where(u => u.Id == s.UsuarioId).Select(u => u.Nombre).FirstOrDefault() ?? "",
                s.Estado,
                s.AbiertaEn,
                s.MontoApertura,
                s.EfectivoEsperado ?? s.MontoApertura + (db.Movimientos
                    .Where(m => m.SesionCajaId == s.Id && m.MetodoPago == MetodoPago.Efectivo)
                    .Sum(m => (decimal?)m.Valor) ?? 0),
                s.CerradaEn,
                s.EfectivoContado,
                s.Diferencia))
            .ToListAsync(ct);

        return Result.Success(new Pagina<SesionCajaResumenDto>(items, numero, tamano, total));
    }
}

/// <summary>RF-CAJ-02: retiros de efectivo y otros ingresos registrados a mano, con motivo.</summary>
public sealed class RegistrarMovimientoCajaHandler(
    ICajaDbContext db, IRegistroCaja registro, IUnidadDeTrabajo unidad, IUsuarioActual usuario)
{
    public async Task<Result<SesionCajaDto>> HandleAsync(MovimientoManualCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<SesionCajaDto>(CajaErrores.SinUsuario);
        if (command.Tipo is not (TipoMovimientoCaja.Retiro or TipoMovimientoCaja.IngresoOtro))
            return Result.Failure<SesionCajaDto>(CajaErrores.TipoManual);
        if (command.Valor <= 0)
            return Result.Failure<SesionCajaDto>(CajaErrores.Datos(new ArgumentException("El valor debe ser mayor que cero.")));

        var duenoSesion = await db.Sesiones.AsNoTracking()
            .Where(s => s.Id == command.SesionId).Select(s => (Guid?)s.UsuarioId).FirstOrDefaultAsync(ct);
        if (duenoSesion is null || (!command.VerTodas && duenoSesion != usuarioId))
            return Result.Failure<SesionCajaDto>(CajaErrores.SesionNoEncontrada);

        var valor = MovimientoCaja.Sentido(command.Tipo) * command.Valor;
        var solicitud = new SolicitudMovimientoCaja(
            command.Tipo, command.MetodoPago ?? MetodoPago.Efectivo, valor, Descripcion: command.Descripcion);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            var resultado = await registro.RegistrarAsync(command.SesionId, [solicitud], ct2);
            if (!resultado.IsSuccess) return Result.Failure<SesionCajaDto>(resultado.Error!);
            return Result.Success((await LecturaCaja.SesionAsync(db, command.SesionId, ct2))!);
        }, ct);
    }
}

/// <summary>
/// RF-CAJ-03: cierre con arqueo. El sistema calcula el efectivo esperado, el usuario digita lo
/// contado y la diferencia (si la hay) queda registrada con su justificación (RN-13).
/// </summary>
public sealed class CerrarCajaHandler(
    ICajaDbContext db, IUnidadDeTrabajo unidad, IUsuarioActual usuario, INotificador notificador, TimeProvider clock)
{
    public async Task<Result<SesionCajaDto>> HandleAsync(CerrarCajaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<SesionCajaDto>(CajaErrores.SinUsuario);

        var duenoSesion = await db.Sesiones.AsNoTracking()
            .Where(s => s.Id == command.SesionId).Select(s => (Guid?)s.UsuarioId).FirstOrDefaultAsync(ct);
        if (duenoSesion is null || (!command.VerTodas && duenoSesion != usuarioId))
            return Result.Failure<SesionCajaDto>(CajaErrores.SesionNoEncontrada);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            // Con la sesión bloqueada ninguna venta puede entrar mientras se hace el arqueo.
            await db.BloquearSesionAsync(command.SesionId, ct2);
            var sesion = await db.Sesiones.FirstAsync(s => s.Id == command.SesionId, ct2);
            if (!sesion.EstaAbierta) return Result.Failure<SesionCajaDto>(CajaErrores.SesionCerrada);

            var esperado = await ConsultasCaja.EfectivoEsperadoAsync(db, sesion.Id, sesion.MontoApertura, ct2);
            try { sesion.Cerrar(esperado, command.EfectivoContado, command.Justificacion, usuarioId, clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<SesionCajaDto>(CajaErrores.Datos(ex)); }

            await db.SaveChangesAsync(ct2);
            var dto = (await LecturaCaja.SesionAsync(db, sesion.Id, ct2))!;

            // RF-CAJ-04: una diferencia en el arqueo avisa al Dueño.
            if (sesion.Diferencia is { } diferencia && diferencia != 0)
            {
                var sentido = diferencia > 0 ? "sobrante" : "faltante";
                await notificador.NotificarAsync(new Aviso(EventosNotificacion.CierreCajaDiferencia, "Cierre de caja con diferencia",
                    $"{dto.UsuarioNombre} cerró {dto.CajaNombre} con un {sentido} de {Formato.Pesos(Math.Abs(diferencia))}."
                    + (string.IsNullOrWhiteSpace(sesion.Justificacion) ? "" : $" Justificación: {sesion.Justificacion}"))
                {
                    EntidadTipo = "sesion_caja",
                    EntidadId = sesion.Id,
                }, ct2);
            }
            return Result.Success(dto);
        }, ct);
    }
}

/// <summary>Arma el detalle de una sesión: libro de caja, totales por método y por tipo.</summary>
internal static class LecturaCaja
{
    public static async Task<SesionCajaDto?> SesionAsync(ICajaDbContext db, Guid sesionId, CancellationToken ct)
    {
        var dato = await db.Sesiones.AsNoTracking()
            .Where(s => s.Id == sesionId)
            .Select(s => new
            {
                Sesion = s,
                CajaNombre = db.Cajas.Where(c => c.Id == s.CajaId).Select(c => c.Nombre).FirstOrDefault(),
                UsuarioNombre = db.Usuarios.Where(u => u.Id == s.UsuarioId).Select(u => u.Nombre).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(ct);
        if (dato is null) return null;

        var movimientos = await db.Movimientos.AsNoTracking()
            .Where(m => m.SesionCajaId == sesionId)
            .OrderBy(m => m.Fecha).ThenBy(m => m.Id)
            .Select(m => new MovimientoCajaDto(
                m.Id, m.Tipo, m.MetodoPago, m.Valor, m.DocumentoTipo, m.DocumentoId, m.Descripcion, m.UsuarioId, m.Fecha))
            .ToListAsync(ct);

        var porMetodo = movimientos
            .GroupBy(m => m.MetodoPago)
            .OrderBy(g => g.Key)
            .Select(g => new TotalMetodoDto(
                g.Key, g.Where(m => m.Valor > 0).Sum(m => m.Valor), -g.Where(m => m.Valor < 0).Sum(m => m.Valor), g.Sum(m => m.Valor)))
            .ToList();
        var porTipo = movimientos
            .GroupBy(m => m.Tipo)
            .OrderBy(g => g.Key)
            .Select(g => new TotalTipoDto(g.Key, g.Sum(m => m.Valor)))
            .ToList();

        var s = dato.Sesion;
        var esperado = s.EfectivoEsperado
            ?? s.MontoApertura + movimientos.Where(m => m.MetodoPago == MetodoPago.Efectivo).Sum(m => m.Valor);

        return new SesionCajaDto(
            s.Id, s.CajaId, dato.CajaNombre ?? "", s.SucursalId, s.UsuarioId, dato.UsuarioNombre ?? "", s.Estado,
            s.AbiertaEn, s.MontoApertura, esperado, s.CerradaEn, s.EfectivoContado, s.Diferencia, s.Justificacion,
            porMetodo, porTipo, movimientos);
    }
}
