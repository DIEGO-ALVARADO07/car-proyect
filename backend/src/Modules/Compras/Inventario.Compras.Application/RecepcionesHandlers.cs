using Inventario.Calendario.Application;
using Inventario.Catalogo.Application;
using Inventario.Compras.Domain;
using Inventario.Existencias.Application;
using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Compras.Application;

/// <param name="ProductoId">Null = línea de la factura que todavía no se asocia a un producto (RF-COM-11).</param>
/// <param name="CostoUnitario">Costo de la factura. Null = el costo esperado de la orden o el último de ese proveedor.</param>
/// <param name="PrecioVentaNuevo">Precio de venta que valida el empleado; null = se deja el vigente.</param>
/// <param name="DescripcionFactura">Cómo la describe la factura del proveedor.</param>
public sealed record LineaRecepcionCommand(
    Guid? ProductoId,
    decimal Cantidad,
    decimal? CostoUnitario,
    decimal? PrecioVentaNuevo,
    string? ReferenciaProveedor,
    bool? Incluida,
    string? DescripcionFactura = null);

/// <param name="Lineas">Vacío con orden de compra = se cargan las cantidades pendientes de la orden.</param>
/// <param name="Fecha">Día en que llegó la mercancía (por defecto hoy, RN-30).</param>
public sealed record CrearRecepcionCommand(
    Guid ProveedorId,
    Guid? OrdenCompraId,
    Guid? SucursalId,
    DateOnly? Fecha,
    string? NumeroFacturaProveedor,
    DateOnly? FechaFactura,
    string? Notas,
    IReadOnlyList<LineaRecepcionCommand>? Lineas,
    decimal? TotalFactura = null);

/// <param name="TotalFactura">Total impreso en la factura (con impuestos): es el valor del pago que se agenda.</param>
public sealed record RevisarRecepcionCommand(
    string? NumeroFacturaProveedor, DateOnly? FechaFactura, string? Notas, IReadOnlyList<LineaRecepcionCommand> Lineas,
    decimal? TotalFactura = null);

public sealed record RecepcionesQuery(
    Guid? ProveedorId, EstadoRecepcion? Estado, DateOnly? Desde, DateOnly? Hasta, string? Factura, int? Pagina, int? Tamano);

/// <summary>
/// RF-COM-06: carga una recepción (con o sin orden) que queda EN REVISIÓN: todavía no cambia
/// stock, costos, precios ni calendario (RN-27). Una factura del proveedor se carga una sola vez (RN-29).
/// </summary>
public sealed class CrearRecepcionHandler(
    IComprasDbContext db, ServicioRecepciones servicio, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<RecepcionDto>> HandleAsync(CrearRecepcionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Falla(ComprasErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Falla(ComprasErrores.SinUsuario);

        var destino = await servicio.DestinoAsync(command.ProveedorId, command.OrdenCompraId, command.SucursalId, ct);
        if (!destino.IsSuccess) return Falla(destino.Error!);
        var (proveedorId, sucursalId, orden) = destino.Value;

        // Con orden y sin líneas: llega lo que falta de la orden (recepción total por defecto).
        var pedidas = command.Lineas is { Count: > 0 } || orden is null
            ? command.Lineas ?? []
            : [.. orden.Lineas.Where(l => l.Pendiente > 0).Select(l => new LineaRecepcionCommand(l.ProductoId, l.Pendiente, null, null, null, true))];
        var lineas = await servicio.PrepararLineasAsync(proveedorId, orden, pedidas, ct);
        if (!lineas.IsSuccess) return Falla(lineas.Error!);

        var datos = new DatosRecepcion(command.NumeroFacturaProveedor, command.FechaFactura, command.Notas, command.TotalFactura);
        var hoy = await ContextoCompras.HoyAsync(db, tenantId, clock, ct);
        if (command.Fecha is { } fecha && fecha > hoy)
            return Falla(ComprasErrores.Datos(new DomainException("La fecha de llegada no puede ser futura.")));

        Recepcion recepcion;
        try
        {
            recepcion = Recepcion.Crear(tenantId, sucursalId, proveedorId, orden?.Id, command.Fecha ?? hoy, datos,
                lineas.Value, usuarioId, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Falla(ComprasErrores.Datos(ex));
        }

        if (await servicio.FacturaYaCargadaAsync(recepcion, ct)) return Falla(ComprasErrores.FacturaDuplicada(recepcion.NumeroFacturaProveedor!));

        db.Recepciones.Add(recepcion);
        await db.SaveChangesAsync(ct);
        return Result.Success((await LecturaCompras.RecepcionAsync(db, recepcion.Id, ct))!);
    }

    private static Result<RecepcionDto> Falla(AppError error) => Result.Failure<RecepcionDto>(error);
}

/// <summary>RF-COM-10: pantalla de revisión: corrige cantidades, costos, precio de venta y líneas que no llegaron.</summary>
public sealed class RevisarRecepcionHandler(
    IComprasDbContext db, ServicioRecepciones servicio, IUnidadDeTrabajo unidad, TimeProvider clock)
{
    public async Task<Result<RecepcionDto>> HandleAsync(Guid id, RevisarRecepcionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await unidad.EjecutarAsync(t => RevisarAsync(id, command, t), ct);
    }

    private async Task<Result<RecepcionDto>> RevisarAsync(Guid id, RevisarRecepcionCommand command, CancellationToken ct)
    {
        await db.BloquearRecepcionAsync(id, ct);
        var recepcion = await db.Recepciones.Include(r => r.Lineas).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (recepcion is null) return Result.Failure<RecepcionDto>(ComprasErrores.RecepcionNoEncontrada);

        var orden = recepcion.OrdenCompraId is { } ordenId
            ? await db.OrdenesCompra.AsNoTracking().Include(o => o.Lineas).FirstOrDefaultAsync(o => o.Id == ordenId, ct)
            : null;
        var lineas = await servicio.PrepararLineasAsync(recepcion.ProveedorId, orden, command.Lineas ?? [], ct);
        if (!lineas.IsSuccess) return Result.Failure<RecepcionDto>(lineas.Error!);

        try
        {
            recepcion.Revisar(new DatosRecepcion(command.NumeroFacturaProveedor, command.FechaFactura, command.Notas, command.TotalFactura),
                lineas.Value, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Result.Failure<RecepcionDto>(ComprasErrores.Datos(ex));
        }

        if (await servicio.FacturaYaCargadaAsync(recepcion, ct))
            return Result.Failure<RecepcionDto>(ComprasErrores.FacturaDuplicada(recepcion.NumeroFacturaProveedor!));

        await db.SaveChangesAsync(ct);
        return Result.Success((await LecturaCompras.RecepcionAsync(db, id, ct))!);
    }
}

/// <summary>
/// RF-COM-06 / RN-27 / RN-28: el empleado oprime Guardar. En UNA transacción: suma el stock en el
/// kardex con el costo de la factura, recalcula el costo promedio (RN-14), deja el precio de venta
/// que validó, actualiza el costo y la referencia de ese proveedor, suma lo recibido a la orden y
/// agenda el pago en el calendario: día de llegada + días de crédito del proveedor (RN-30, RF-COM-07).
/// </summary>
public sealed class ConfirmarRecepcionHandler(
    IComprasDbContext db,
    ServicioRecepciones servicio,
    IRegistroMovimientos kardex,
    RecepcionCatalogo catalogo,
    IRegistroObligaciones calendario,
    IUnidadDeTrabajo unidad,
    IUsuarioActual usuario,
    TimeProvider clock)
{
    public async Task<Result<RecepcionDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<RecepcionDto>(ComprasErrores.SinUsuario);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            await db.BloquearRecepcionAsync(id, ct2);
            var recepcion = await db.Recepciones.Include(r => r.Lineas).FirstOrDefaultAsync(r => r.Id == id, ct2);
            if (recepcion is null) return Result.Failure<RecepcionDto>(ComprasErrores.RecepcionNoEncontrada);
            if (await servicio.FacturaYaCargadaAsync(recepcion, ct2))
                return Result.Failure<RecepcionDto>(ComprasErrores.FacturaDuplicada(recepcion.NumeroFacturaProveedor!));

            var proveedor = await db.Proveedores.Where(p => p.Id == recepcion.ProveedorId)
                .Select(p => new { p.Nombre, p.DiasCredito }).FirstAsync(ct2);
            var diasCredito = proveedor.DiasCredito;
            var ahora = clock.GetUtcNow();
            try { recepcion.Confirmar(diasCredito, usuarioId, ahora); }
            catch (DomainException ex) { return Result.Failure<RecepcionDto>(AppError.Conflict("recepcion.estado", ex.Message)); }

            var incluidas = recepcion.LineasIncluidas.ToList();
            var ids = incluidas.Select(l => l.ProductoId!.Value).Distinct().ToList();
            // Antes de leer el stock: dos recepciones del mismo producto a la vez perderían un costo promedio (RN-14).
            await catalogo.ReservarProductosAsync(ids, ct2);
            var stockAnterior = await db.Existencias.Where(e => ids.Contains(e.ProductoId))
                .GroupBy(e => e.ProductoId)
                .Select(g => new { g.Key, Cantidad = g.Sum(e => e.Cantidad) })
                .ToDictionaryAsync(x => x.Key, x => x.Cantidad, ct2);

            var costos = await catalogo.AplicarAsync(recepcion.ProveedorId,
                [.. incluidas.Select(l => new EntradaCompra(l.ProductoId!.Value, l.Cantidad, l.CostoUnitario,
                    stockAnterior.GetValueOrDefault(l.ProductoId!.Value), l.ReferenciaProveedor, l.PrecioVentaNuevo))], ct2);
            if (!costos.IsSuccess) return Result.Failure<RecepcionDto>(costos.Error!);

            var motivo = recepcion.NumeroFacturaProveedor is { } factura ? $"Factura {factura}" : "Recepción sin factura";
            var entradas = incluidas.Select(l => new SolicitudMovimiento(
                l.ProductoId!.Value, recepcion.SucursalId, TipoMovimiento.Compra, l.Cantidad, CostoUnitario: l.CostoUnitario,
                DocumentoTipo: DocumentosCompra.Recepcion, DocumentoId: recepcion.Id, Motivo: motivo)).ToList();
            var movimientos = await kardex.RegistrarAsync(entradas, permitirNegativo: true, ct2);
            if (!movimientos.IsSuccess) return Result.Failure<RecepcionDto>(movimientos.Error!);

            if (recepcion.OrdenCompraId is { } ordenId)
            {
                await db.BloquearOrdenAsync(ordenId, ct2);
                var orden = await db.OrdenesCompra.Include(o => o.Lineas).FirstAsync(o => o.Id == ordenId, ct2);
                try
                {
                    foreach (var linea in incluidas.Where(l => l.OrdenCompraDetalleId is not null))
                        orden.RegistrarRecibido(linea.OrdenCompraDetalleId!.Value, linea.Cantidad, ahora);
                }
                catch (DomainException ex)
                {
                    return Result.Failure<RecepcionDto>(AppError.Conflict("orden_compra.cerrada", ex.Message));
                }
            }

            await db.SaveChangesAsync(ct2);

            // RF-COM-07: la factura queda agendada para pagar (si tiene valor): su total impreso o, sin él, la suma de las líneas.
            if (recepcion.MontoAPagar > 0)
            {
                var nombre = recepcion.NumeroFacturaProveedor is { } numero
                    ? $"Factura {numero} de {proveedor.Nombre}"
                    : $"Mercancía de {proveedor.Nombre} recibida el {recepcion.Fecha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}";
                var obligacion = await calendario.CrearDeRecepcionAsync(new ObligacionDeRecepcion(
                    recepcion.Id, recepcion.ProveedorId, recepcion.SucursalId, recepcion.MontoAPagar, recepcion.FechaVencimientoPago!.Value,
                    nombre.Length > 120 ? nombre[..120] : nombre), ct2);
                if (!obligacion.IsSuccess) return Result.Failure<RecepcionDto>(obligacion.Error!);
            }

            return Result.Success((await LecturaCompras.RecepcionAsync(db, id, ct2))!);
        }, ct);
    }
}

/// <summary>RN-27: descartar una recepción en revisión no deja ningún efecto.</summary>
public sealed class DescartarRecepcionHandler(IComprasDbContext db, IUnidadDeTrabajo unidad, TimeProvider clock)
{
    public async Task<Result<RecepcionDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearRecepcionAsync(id, t);
            var recepcion = await db.Recepciones.Include(r => r.Lineas).FirstOrDefaultAsync(r => r.Id == id, t);
            if (recepcion is null) return Result.Failure<RecepcionDto>(ComprasErrores.RecepcionNoEncontrada);

            try { recepcion.Descartar(clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<RecepcionDto>(AppError.Conflict("recepcion.estado", ex.Message)); }

            await db.SaveChangesAsync(t);
            return Result.Success((await LecturaCompras.RecepcionAsync(db, id, t))!);
        }, ct);
    }
}

public sealed class ObtenerRecepcionHandler(IComprasDbContext db)
{
    public async Task<Result<RecepcionDto>> HandleAsync(Guid id, CancellationToken ct) =>
        await LecturaCompras.RecepcionAsync(db, id, ct) is { } recepcion
            ? Result.Success(recepcion)
            : Result.Failure<RecepcionDto>(ComprasErrores.RecepcionNoEncontrada);
}

public sealed class ListarRecepcionesHandler(IComprasDbContext db)
{
    public async Task<Pagina<RecepcionResumenDto>> HandleAsync(RecepcionesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (numero, tamano) = Paginacion.Normalizar(query.Pagina, query.Tamano);
        var recepciones = db.Recepciones.AsNoTracking();
        if (query.ProveedorId is { } proveedorId) recepciones = recepciones.Where(r => r.ProveedorId == proveedorId);
        if (query.Estado is { } estado) recepciones = recepciones.Where(r => r.Estado == estado);
        if (query.Desde is { } desde) recepciones = recepciones.Where(r => r.Fecha >= desde);
        if (query.Hasta is { } hasta) recepciones = recepciones.Where(r => r.Fecha <= hasta);
        if (!string.IsNullOrWhiteSpace(query.Factura))
        {
            var factura = query.Factura.Trim().ToUpperInvariant();
            recepciones = recepciones.Where(r => r.NumeroFacturaProveedor != null && r.NumeroFacturaProveedor.Contains(factura));
        }

        var total = await recepciones.CountAsync(ct);
        var items = await recepciones.OrderByDescending(r => r.CreadoEn)
            .Skip((numero - 1) * tamano).Take(tamano)
            .Select(r => new RecepcionResumenDto(
                r.Id, r.Estado, r.Fecha, r.ProveedorId,
                db.Proveedores.Where(p => p.Id == r.ProveedorId).Select(p => p.Nombre).FirstOrDefault() ?? "",
                r.NumeroFacturaProveedor, r.Total, r.FechaVencimientoPago,
                db.OrdenesCompra.Where(o => o.Id == r.OrdenCompraId).Select(o => o.Numero).FirstOrDefault(), r.Origen))
            .ToListAsync(ct);
        return new Pagina<RecepcionResumenDto>(items, numero, tamano, total);
    }
}

/// <summary>A dónde entra la mercancía: el proveedor y la sucursal ya validados, y la orden que la espera (si hay).</summary>
public sealed record DestinoRecepcion(Guid ProveedorId, Guid SucursalId, OrdenCompra? Orden);

/// <summary>Pasos comunes de la recepción, a mano o desde la factura PDF.</summary>
public sealed class ServicioRecepciones(IComprasDbContext db)
{
    /// <summary>El proveedor activo, la orden suya que todavía admite recepción y la sucursal (la indicada, la de la orden o la principal).</summary>
    public async Task<Result<DestinoRecepcion>> DestinoAsync(Guid proveedorId, Guid? ordenCompraId, Guid? sucursalId, CancellationToken ct)
    {
        var proveedor = await db.Proveedores.FirstOrDefaultAsync(p => p.Id == proveedorId, ct);
        if (proveedor is null) return Falla(ComprasErrores.ProveedorNoEncontrado);
        if (!proveedor.Activo) return Falla(ComprasErrores.ProveedorInactivo);

        OrdenCompra? orden = null;
        if (ordenCompraId is { } ordenId)
        {
            orden = await db.OrdenesCompra.AsNoTracking().Include(o => o.Lineas).FirstOrDefaultAsync(o => o.Id == ordenId, ct);
            if (orden is null) return Falla(ComprasErrores.OrdenNoEncontrada);
            if (orden.ProveedorId != proveedorId) return Falla(ComprasErrores.OrdenOtroProveedor);
            if (!orden.AdmiteRecepcion) return Falla(ComprasErrores.OrdenCerrada);
        }

        return await ContextoCompras.SucursalAsync(db, sucursalId ?? orden?.SucursalId, ct) is { } sucursal
            ? Result.Success(new DestinoRecepcion(proveedorId, sucursal, orden))
            : Falla(ComprasErrores.SucursalNoEncontrada);

        static Result<DestinoRecepcion> Falla(AppError error) => Result.Failure<DestinoRecepcion>(error);
    }

    /// <summary>
    /// Valida los productos y completa cada línea: enlace con la línea de la orden (por producto),
    /// costo (el de la factura, o el esperado de la orden, o el último del proveedor) y el precio de
    /// venta vigente para compararlo en la revisión.
    /// </summary>
    public async Task<Result<List<LineaRecepcionNueva>>> PrepararLineasAsync(
        Guid proveedorId, OrdenCompra? orden, IReadOnlyList<LineaRecepcionCommand> pedidas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedidas);
        var ids = pedidas.Where(l => l.ProductoId is not null).Select(l => l.ProductoId!.Value).Distinct().ToList();
        var productos = await db.Productos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var condiciones = await db.ProductoProveedores
            .Where(pp => pp.ProveedorId == proveedorId && ids.Contains(pp.ProductoId))
            .ToDictionaryAsync(pp => pp.ProductoId, ct);

        var lineas = new List<LineaRecepcionNueva>(pedidas.Count);
        foreach (var pedida in pedidas)
        {
            // RF-COM-11: línea de la factura sin producto todavía; no se puede confirmar incluida hasta asociarla.
            if (pedida.ProductoId is not { } productoId)
            {
                lineas.Add(new LineaRecepcionNueva(
                    null, null, pedida.ReferenciaProveedor, pedida.DescripcionFactura, pedida.Cantidad, pedida.CostoUnitario ?? 0,
                    pedida.Incluida ?? true, null, null));
                continue;
            }

            if (!productos.TryGetValue(productoId, out var producto))
                return Result.Failure<List<LineaRecepcionNueva>>(ComprasErrores.ProductoNoEncontrado(productoId));
            if (producto.Estado == "inactivo")
                return Result.Failure<List<LineaRecepcionNueva>>(ComprasErrores.ProductoInactivo(producto.Referencia));

            var deOrden = orden?.Lineas.FirstOrDefault(l => l.ProductoId == productoId);
            var vinculo = condiciones.GetValueOrDefault(productoId);
            lineas.Add(new LineaRecepcionNueva(
                productoId, deOrden?.Id, pedida.ReferenciaProveedor ?? deOrden?.ReferenciaProveedor ?? vinculo?.ReferenciaProveedor,
                pedida.DescripcionFactura, pedida.Cantidad, pedida.CostoUnitario ?? deOrden?.CostoUnitario ?? vinculo?.Costo ?? producto.CostoPromedio ?? 0,
                pedida.Incluida ?? true, producto.PrecioVenta, pedida.PrecioVentaNuevo));
        }
        return Result.Success(lineas);
    }

    /// <summary>RN-29: el mismo PDF ya está en otra recepción viva de este proveedor (fecha de esa recepción).</summary>
    public Task<DateOnly?> ArchivoYaCargadoAsync(Guid proveedorId, string sha256, CancellationToken ct) =>
        db.Recepciones.Where(r => r.ProveedorId == proveedorId && r.ArchivoSha256 == sha256 && r.Estado != EstadoRecepcion.Descartada)
            .Select(r => (DateOnly?)r.Fecha).FirstOrDefaultAsync(ct);

    /// <summary>RN-29: otra recepción viva (no descartada) con la misma factura del mismo proveedor.</summary>
    public Task<bool> FacturaYaCargadaAsync(Recepcion recepcion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recepcion);
        return recepcion.NumeroFacturaProveedor is not { } numero
            ? Task.FromResult(false)
            : db.Recepciones.AnyAsync(r => r.Id != recepcion.Id && r.ProveedorId == recepcion.ProveedorId
                && r.NumeroFacturaProveedor == numero && r.Estado != EstadoRecepcion.Descartada, ct);
    }
}

internal static class LecturaCompras
{
    public static async Task<OrdenCompraDto?> OrdenAsync(IComprasDbContext db, Guid id, CancellationToken ct)
    {
        var o = await db.OrdenesCompra.AsNoTracking().Include(x => x.Lineas).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (o is null) return null;

        var proveedor = await db.Proveedores.Where(p => p.Id == o.ProveedorId).Select(p => new { p.Nombre, p.Codigo }).FirstAsync(ct);
        var ids = o.Lineas.Select(l => l.ProductoId).ToList();
        var productos = await db.Productos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        return new OrdenCompraDto(
            o.Id, o.Numero, o.Fecha, o.FechaEsperada, o.Estado, o.SucursalId, o.ProveedorId, proveedor.Nombre, proveedor.Codigo,
            o.TotalEstimado, o.Notas, o.CreadoPor, o.CreadoEn, o.EnviadaEn,
            [.. o.Lineas.OrderBy(l => productos.GetValueOrDefault(l.ProductoId)?.Referencia, StringComparer.Ordinal).Select(l => new OrdenLineaDto(
                l.Id, l.ProductoId, productos.GetValueOrDefault(l.ProductoId)?.Referencia ?? "", productos.GetValueOrDefault(l.ProductoId)?.Nombre,
                l.ReferenciaProveedor, l.CantidadPedida, l.CantidadRecibida, l.Pendiente, l.CostoUnitario))]);
    }

    public static async Task<RecepcionDto?> RecepcionAsync(IComprasDbContext db, Guid id, CancellationToken ct)
    {
        var r = await db.Recepciones.AsNoTracking().Include(x => x.Lineas).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return null;

        var proveedor = await db.Proveedores.Where(p => p.Id == r.ProveedorId).Select(p => p.Nombre).FirstAsync(ct);
        var orden = r.OrdenCompraId is { } ordenId
            ? await db.OrdenesCompra.Where(o => o.Id == ordenId).Select(o => o.Numero).FirstOrDefaultAsync(ct)
            : null;
        var usuario = await db.Usuarios.Where(u => u.Id == r.RecibidoPor).Select(u => u.Nombre).FirstOrDefaultAsync(ct);
        var ids = r.Lineas.Where(l => l.ProductoId is not null).Select(l => l.ProductoId!.Value).ToList();
        var productos = await db.Productos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        return new RecepcionDto(
            r.Id, r.Estado, r.Origen, r.Fecha, r.SucursalId, r.ProveedorId, proveedor, r.OrdenCompraId, orden,
            r.NumeroFacturaProveedor, r.FechaFactura, r.Total, r.TotalFactura, r.DiasCredito, r.FechaVencimientoPago, r.RecibidoPor, usuario ?? "",
            r.ConfirmadoEn, r.Notas, r.ArchivoNombre, [.. r.AdvertenciasLectura],
            [.. r.Lineas.OrderBy(l => l.Linea).Select(l =>
            {
                var producto = l.ProductoId is { } pid ? productos.GetValueOrDefault(pid) : null;
                return new RecepcionLineaDto(
                    l.Id, l.Linea, l.ProductoId, producto?.Referencia, producto?.Nombre, l.ReferenciaProveedor, l.DescripcionFactura,
                    l.OrdenCompraDetalleId, l.Incluida, l.Cantidad, l.CostoUnitario, l.Subtotal, producto?.CostoPromedio,
                    l.PrecioVentaAnterior, l.PrecioVentaNuevo);
            })]);
    }
}
