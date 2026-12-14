using Inventario.Existencias.Application;
using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Existencias.Infrastructure.Persistence;

/// <summary>
/// Registra movimientos de kardex con la fila de existencia bloqueada: primero un
/// INSERT ... ON CONFLICT que crea la existencia si no estaba (o la bloquea si ya estaba), luego
/// lee el saldo, valida y guarda movimiento y existencia juntos. Todo o nada.
/// </summary>
internal sealed class RegistroMovimientos(
    ExistenciasDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock) : IRegistroMovimientos
{
    public async Task<Result<List<MovimientoDto>>> RegistrarAsync(
        IReadOnlyList<SolicitudMovimiento> solicitudes, bool permitirNegativo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitudes);
        if (tenant.TenantId is not { } tenantId) return Falla(ExistenciasErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Falla(ExistenciasErrores.SinUsuario);
        if (solicitudes.Count == 0) return Result.Success(new List<MovimientoDto>());

        var ahora = clock.GetUtcNow();
        var principalId = await db.Sucursales
            .Where(s => s.TenantId == tenantId && s.EsPrincipal && s.Activa)
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);

        // Se bloquean las filas siempre en el mismo orden para que dos ventas simultáneas no se esperen en cruz.
        var orden = solicitudes
            .Select((s, i) => (Solicitud: s, Indice: i, SucursalId: s.SucursalId ?? principalId))
            .OrderBy(x => x.Solicitud.ProductoId).ThenBy(x => x.SucursalId)
            .ToList();

        var transaccionPropia = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var registrados = new MovimientoInventario?[solicitudes.Count];
            foreach (var (solicitud, indice, sucursal) in orden)
            {
                var producto = await db.Productos
                    .Where(p => p.Id == solicitud.ProductoId)
                    .Select(p => new { p.Referencia, p.CostoPromedio })
                    .FirstOrDefaultAsync(ct);
                if (producto is null) return await DeshacerAsync(transaccionPropia, ExistenciasErrores.ProductoNoEncontrado, ct);

                if (sucursal is not { } sucursalId ||
                    !await db.Sucursales.AnyAsync(s => s.Id == sucursalId && s.Activa, ct))
                    return await DeshacerAsync(transaccionPropia, ExistenciasErrores.SucursalNoEncontrada, ct);

                var existencia = await BloquearAsync(tenantId, solicitud.ProductoId, sucursalId, ahora, ct);
                var cantidad = solicitud.CantidadFinal is { } final ? final - existencia.Cantidad : solicitud.Cantidad;
                if (solicitud.CantidadFinal is not null && cantidad == 0)
                {
                    if (solicitud.OmitirSiNoCambia) continue;
                    return await DeshacerAsync(transaccionPropia, ExistenciasErrores.SinCambios, ct);
                }

                var movimiento = MovimientoInventario.Registrar(
                    tenantId, sucursalId, solicitud.ProductoId, solicitud.Tipo, cantidad, existencia.Cantidad,
                    solicitud.CostoUnitario ?? producto.CostoPromedio, solicitud.DocumentoTipo, solicitud.DocumentoId,
                    solicitud.Motivo, usuarioId, ahora);

                var dejaNegativo = movimiento.Cantidad < 0 && movimiento.SaldoResultante < 0;
                if (dejaNegativo && (!permitirNegativo || movimiento.Tipo == TipoMovimiento.AjusteManual))
                    return await DeshacerAsync(transaccionPropia,
                        ExistenciasErrores.StockInsuficiente(producto.Referencia, existencia.Cantidad, -movimiento.Cantidad), ct);

                existencia.Aplicar(movimiento);
                db.Movimientos.Add(movimiento);
                registrados[indice] = movimiento;
            }

            await db.SaveChangesAsync(ct);
            if (transaccionPropia is not null) await transaccionPropia.CommitAsync(ct);

            var ids = registrados.OfType<MovimientoInventario>().Select(m => m.Id).ToList();
            var dtos = await ConsultasInventario.ADto(db, db.Movimientos.AsNoTracking().Where(m => ids.Contains(m.Id)), verCostos: true)
                .ToListAsync(ct);
            return Result.Success(ids.Select(id => dtos.Single(d => d.Id == id)).ToList());
        }
        catch (DomainException ex)
        {
            return await DeshacerAsync(transaccionPropia, ExistenciasErrores.Datos(ex), ct);
        }
        finally
        {
            if (transaccionPropia is not null) await transaccionPropia.DisposeAsync();
        }
    }

    /// <summary>Crea la existencia en cero si no estaba y deja su fila bloqueada hasta terminar la transacción.</summary>
    private async Task<Existencia> BloquearAsync(Guid tenantId, Guid productoId, Guid sucursalId, DateTimeOffset ahora, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO existencias (id, tenant_id, producto_id, sucursal_id, cantidad, actualizado_en)
            VALUES ({Guid.CreateVersion7()}, {tenantId}, {productoId}, {sucursalId}, 0, {ahora})
            ON CONFLICT (producto_id, sucursal_id) DO UPDATE SET actualizado_en = existencias.actualizado_en
            """, ct);

        // Si ya se cargó en esta misma transacción (mismo producto dos veces), EF devuelve la copia
        // en memoria con el saldo que ya lleva aplicado.
        return await db.Existencias.SingleAsync(e => e.ProductoId == productoId && e.SucursalId == sucursalId, ct);
    }

    private async Task<Result<List<MovimientoDto>>> DeshacerAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaccionPropia, AppError error, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        if (transaccionPropia is not null) await transaccionPropia.RollbackAsync(ct);
        return Falla(error);
    }

    private static Result<List<MovimientoDto>> Falla(AppError error) => Result.Failure<List<MovimientoDto>>(error);
}
