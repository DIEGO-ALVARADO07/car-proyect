using Inventario.Caja.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Caja.Application;

/// <summary>
/// Registra dinero en el libro de caja con la fila de la sesión bloqueada: si la caja se está
/// cerrando, espera; si ya se cerró, no registra nada. No guarda por fuera de la transacción del
/// caso de uso que lo llama (venta, anulación, retiro).
/// </summary>
internal sealed class RegistroCaja(ICajaDbContext db, IUsuarioActual usuario, TimeProvider clock) : IRegistroCaja
{
    public async Task<SesionAbiertaDto?> SesionAbiertaDelUsuarioAsync(CancellationToken ct) =>
        usuario.UsuarioId is { } usuarioId ? await SesionAbiertaDeUsuarioAsync(usuarioId, ct) : null;

    public Task<SesionAbiertaDto?> SesionAbiertaDeUsuarioAsync(Guid usuarioId, CancellationToken ct) =>
        db.Sesiones.AsNoTracking()
            .Where(s => s.UsuarioId == usuarioId && s.Estado == EstadoSesionCaja.Abierta)
            .Select(s => new SesionAbiertaDto(s.Id, s.CajaId, s.SucursalId, s.UsuarioId))
            .FirstOrDefaultAsync(ct);

    public Task<SesionAbiertaDto?> SesionAbiertaAsync(Guid sesionId, CancellationToken ct) =>
        db.Sesiones.AsNoTracking()
            .Where(s => s.Id == sesionId && s.Estado == EstadoSesionCaja.Abierta)
            .Select(s => new SesionAbiertaDto(s.Id, s.CajaId, s.SucursalId, s.UsuarioId))
            .FirstOrDefaultAsync(ct);

    public async Task<Result> RegistrarAsync(Guid sesionId, IReadOnlyList<SolicitudMovimientoCaja> solicitudes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitudes);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure(CajaErrores.SinUsuario);
        if (solicitudes.Count == 0) return Result.Success();

        await db.BloquearSesionAsync(sesionId, ct);

        // Se lee después del bloqueo y sin caché: el estado es el de este instante.
        var sesion = await db.Sesiones.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sesionId, ct);
        if (sesion is null) return Result.Failure(CajaErrores.SesionNoEncontrada);
        if (!sesion.EstaAbierta) return Result.Failure(CajaErrores.SesionCerrada);

        var ahora = clock.GetUtcNow();
        var movimientos = new List<MovimientoCaja>(solicitudes.Count);
        try
        {
            foreach (var s in solicitudes)
                movimientos.Add(MovimientoCaja.Registrar(
                    sesion, s.Tipo, s.MetodoPago, s.Valor, s.DocumentoTipo, s.DocumentoId, s.Descripcion, usuarioId, ahora));
        }
        catch (DomainException ex)
        {
            return Result.Failure(CajaErrores.Datos(ex));
        }

        // Un retiro, un gasto o el reembolso de una devolución en efectivo no puede sacar más efectivo del que hay en la caja.
        var retiroEfectivo = movimientos
            .Where(m => (m.Tipo is TipoMovimientoCaja.Retiro or TipoMovimientoCaja.Gasto or TipoMovimientoCaja.Devolucion)
                && m.MetodoPago == MetodoPago.Efectivo)
            .Sum(m => m.Valor);
        if (retiroEfectivo < 0)
        {
            var disponible = await ConsultasCaja.EfectivoEsperadoAsync(db, sesionId, sesion.MontoApertura, ct);
            if (disponible + retiroEfectivo < 0) return Result.Failure(CajaErrores.EfectivoInsuficiente(disponible));
        }

        db.Movimientos.AddRange(movimientos);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
