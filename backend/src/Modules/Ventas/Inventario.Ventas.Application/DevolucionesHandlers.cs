using Inventario.Caja.Application;
using Inventario.Caja.Domain;
using Inventario.Cartera.Application;
using Inventario.Existencias.Application;
using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Application;

public sealed record LineaDevolucionCommand(Guid LineaId, decimal Cantidad);

/// <param name="MetodoReembolso">Cómo se le devuelve el dinero (efectivo por defecto); no aplica si todo baja del crédito.</param>
public sealed record DevolucionCommand(string? Motivo, bool ReintegraStock, MetodoPago? MetodoReembolso, List<LineaDevolucionCommand>? Lineas);

public sealed record DevolucionLineaDto(Guid LineaId, Guid ProductoId, string Referencia, string Descripcion, decimal Cantidad, decimal Valor);

public sealed record DevolucionDto(
    Guid Id, string Numero, Guid VentaId, string VentaNumero, DateTimeOffset Fecha, string Motivo, decimal Total, bool ReintegraStock,
    decimal AplicadoCredito, decimal Reembolsado, MetodoPago? MetodoReembolso, Guid UsuarioId, List<DevolucionLineaDto> Lineas);

internal static class LecturaDevoluciones
{
    public static DevolucionDto Dto(Devolucion d, Venta venta) => new(
        d.Id, d.Numero, venta.Id, venta.Numero, d.Fecha, d.Motivo, d.Total, d.ReintegraStock, d.AplicadoCredito, d.Reembolsado,
        d.MetodoReembolso, d.UsuarioId,
        [.. d.Detalles.Select(x =>
        {
            var linea = venta.Lineas.First(l => l.Id == x.VentaDetalleId);
            return new DevolucionLineaDto(linea.Id, x.ProductoId, linea.Referencia, linea.Descripcion, x.Cantidad, x.Valor);
        })]);
}

/// <summary>
/// RF-VEN-13: devolución parcial o total de productos de una venta (permiso de anular). Reintegra el
/// stock si el producto vuelve en buen estado; en contado se reembolsa por la caja abierta de quien la
/// registra; a crédito baja el saldo y solo se reembolsa lo que el cliente pagó de más (RN-10). Todo
/// en una transacción.
/// </summary>
public sealed class RegistrarDevolucionHandler(
    IVentasDbContext db,
    IRegistroCaja caja,
    IRegistroMovimientos kardex,
    IRegistroCreditos creditos,
    IConsecutivos consecutivos,
    IUnidadDeTrabajo unidad,
    IUsuarioActual usuario,
    INotificador notificador,
    TimeProvider clock)
{
    public const string Prefijo = "D-";

    public async Task<Result<DevolucionDto>> HandleAsync(Guid ventaId, DevolucionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<DevolucionDto>(VentasErrores.SinUsuario);

        return await unidad.EjecutarAsync(async t =>
        {
            // Con la venta bloqueada, dos devoluciones simultáneas no devuelven la misma unidad.
            await db.BloquearVentaAsync(ventaId, t);
            var venta = await db.Ventas.Include(v => v.Lineas).FirstOrDefaultAsync(v => v.Id == ventaId, t);
            if (venta is null) return Result.Failure<DevolucionDto>(VentasErrores.VentaNoEncontrada);

            var previas = await db.Devoluciones.Where(d => d.VentaId == ventaId).SelectMany(d => d.Detalles)
                .GroupBy(d => d.VentaDetalleId)
                .Select(g => new { LineaId = g.Key, Cantidad = g.Sum(x => x.Cantidad), Valor = g.Sum(x => x.Valor) })
                .ToDictionaryAsync(g => g.LineaId, g => new YaDevuelto(g.Cantidad, g.Valor), t);

            var lineas = new List<LineaDevolucion>();
            foreach (var l in command.Lineas ?? [])
            {
                var linea = venta.Lineas.FirstOrDefault(x => x.Id == l.LineaId);
                if (linea is null) return Result.Failure<DevolucionDto>(AppError.Validation("devolucion.linea", "Una de las líneas no es de esta venta."));
                lineas.Add(new LineaDevolucion(linea, l.Cantidad));
            }

            var numero = await consecutivos.SiguienteAsync(TiposConsecutivo.Devolucion, venta.SucursalId, Prefijo, t);
            Devolucion devolucion;
            try { devolucion = Devolucion.Crear(venta, numero, command.Motivo, command.ReintegraStock, lineas, previas, usuarioId, clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<DevolucionDto>(AppError.Validation("devolucion.datos", ex.Message)); }

            // A crédito: primero baja lo que falta por pagar.
            var aplicado = 0m;
            if (venta.Tipo == TipoVenta.Credito)
            {
                var descuento = await creditos.DescontarDevolucionAsync(venta.Id, devolucion.Total, t);
                if (!descuento.IsSuccess) return Result.Failure<DevolucionDto>(descuento.Error!);
                aplicado = descuento.Value;
            }

            var metodo = command.MetodoReembolso ?? MetodoPago.Efectivo;
            Guid? sesionId = null;
            var reembolso = devolucion.Total - aplicado;
            if (reembolso > 0)
            {
                var sesion = await caja.SesionAbiertaDelUsuarioAsync(t);
                if (sesion is null) return Result.Failure<DevolucionDto>(VentasErrores.SinCajaParaDevolver);
                var salida = await caja.RegistrarAsync(sesion.Id,
                [
                    new SolicitudMovimientoCaja(TipoMovimientoCaja.Devolucion, metodo, -reembolso, DocumentosVenta.Devolucion, devolucion.Id,
                        $"Devolución {numero} de la venta {venta.Numero}"),
                ], t);
                if (!salida.IsSuccess) return Result.Failure<DevolucionDto>(salida.Error!);
                sesionId = sesion.Id;
            }
            devolucion.Liquidar(aplicado, metodo, sesionId);
            db.Devoluciones.Add(devolucion);
            await db.SaveChangesAsync(t);

            if (devolucion.ReintegraStock)
            {
                var entradas = devolucion.Detalles.Select(d => new SolicitudMovimiento(
                    d.ProductoId, venta.SucursalId, TipoMovimiento.Devolucion, d.Cantidad, CostoUnitario: d.CostoUnitario,
                    DocumentoTipo: DocumentosVenta.Devolucion, DocumentoId: devolucion.Id,
                    Motivo: $"Devolución {numero} de la venta {venta.Numero}")).ToList();
                var movimientos = await kardex.RegistrarAsync(entradas, permitirNegativo: true, t);
                if (!movimientos.IsSuccess) return Result.Failure<DevolucionDto>(movimientos.Error!);
            }

            await notificador.NotificarAsync(new Aviso(EventosNotificacion.VentaAnulada, "Devolución de productos",
                $"Devolución {numero} de la venta {venta.Numero} por {Formato.Pesos(devolucion.Total)}. Motivo: {devolucion.Motivo}")
                { EntidadTipo = "venta", EntidadId = venta.Id }, t);
            return Result.Success(LecturaDevoluciones.Dto(devolucion, venta));
        }, ct);
    }
}

/// <summary>Devoluciones de una venta, la más reciente primero. El vendedor solo ve las de sus ventas; el supervisor, todas.</summary>
public sealed class ListarDevolucionesHandler(IVentasDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<List<DevolucionDto>>> HandleAsync(Guid ventaId, bool verTodas, CancellationToken ct)
    {
        var venta = await db.Ventas.AsNoTracking().Include(v => v.Lineas).FirstOrDefaultAsync(v => v.Id == ventaId, ct);
        if (venta is null || (!verTodas && venta.VendedorId != usuario.UsuarioId))
            return Result.Failure<List<DevolucionDto>>(VentasErrores.VentaNoEncontrada);
        var devoluciones = await db.Devoluciones.AsNoTracking().Include(d => d.Detalles)
            .Where(d => d.VentaId == ventaId).OrderByDescending(d => d.Fecha).ToListAsync(ct);
        return Result.Success(devoluciones.Select(d => LecturaDevoluciones.Dto(d, venta)).ToList());
    }
}
