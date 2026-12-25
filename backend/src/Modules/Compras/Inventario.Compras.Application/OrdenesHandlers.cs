using Inventario.Compras.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Compras.Application;

/// <param name="CostoUnitario">Null = el último costo de ese proveedor para el producto.</param>
public sealed record LineaOrdenCommand(Guid ProductoId, decimal Cantidad, decimal? CostoUnitario);

public sealed record CrearOrdenCommand(
    Guid ProveedorId, Guid? SucursalId, DateOnly? FechaEsperada, string? Notas, IReadOnlyList<LineaOrdenCommand> Lineas);

public sealed record EditarOrdenCommand(DateOnly? FechaEsperada, string? Notas, IReadOnlyList<LineaOrdenCommand> Lineas);

/// <param name="Cantidad">Null = la cantidad sugerida de faltantes.</param>
/// <param name="ProveedorId">Null = el proveedor principal del producto.</param>
public sealed record SeleccionFaltante(Guid ProductoId, decimal? Cantidad, Guid? ProveedorId);

public sealed record OrdenesQuery(Guid? ProveedorId, EstadoOrdenCompra? Estado, DateOnly? Desde, DateOnly? Hasta, int? Pagina, int? Tamano);

/// <summary>RF-COM-04: orden de compra a un proveedor, armada a mano (queda en borrador).</summary>
public sealed class CrearOrdenHandler(ServicioOrdenes servicio, IUnidadDeTrabajo unidad, ITenantContext tenant)
{
    public async Task<Result<OrdenCompraDto>> HandleAsync(CrearOrdenCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is null) return Result.Failure<OrdenCompraDto>(ComprasErrores.SinEmpresa);
        if (command.Lineas is not { Count: > 0 }) return Result.Failure<OrdenCompraDto>(ComprasErrores.SinSeleccion);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            var orden = await servicio.CrearAsync(command, ct2);
            return orden.IsSuccess
                ? Result.Success((await LecturaCompras.OrdenAsync(servicio.Db, orden.Value, ct2))!)
                : Result.Failure<OrdenCompraDto>(orden.Error!);
        }, ct);
    }
}

/// <summary>
/// RF-COM-04: de los faltantes seleccionados genera UNA orden por proveedor (el que se eligió o el
/// principal de cada producto), con la cantidad sugerida si no se indicó otra.
/// </summary>
public sealed class OrdenesDesdeFaltantesHandler(ServicioOrdenes servicio, IUnidadDeTrabajo unidad, ITenantContext tenant)
{
    public async Task<Result<List<OrdenCompraDto>>> HandleAsync(
        IReadOnlyList<SeleccionFaltante> seleccion, Guid? sucursalId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(seleccion);
        if (tenant.TenantId is null) return Result.Failure<List<OrdenCompraDto>>(ComprasErrores.SinEmpresa);
        if (seleccion.Count == 0) return Result.Failure<List<OrdenCompraDto>>(ComprasErrores.SinSeleccion);

        var db = servicio.Db;
        var ids = seleccion.Select(s => s.ProductoId).Distinct().ToList();
        var productos = await db.Productos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (ids.FirstOrDefault(id => !productos.ContainsKey(id)) is var faltante && faltante != Guid.Empty)
            return Result.Failure<List<OrdenCompraDto>>(ComprasErrores.ProductoNoEncontrado(faltante));

        var principales = await db.ProductoProveedores
            .Where(pp => ids.Contains(pp.ProductoId))
            .OrderByDescending(pp => pp.EsPrincipal)
            .ToListAsync(ct);
        var asignadas = seleccion.Select(s => (Seleccion: s,
            ProveedorId: s.ProveedorId ?? principales.FirstOrDefault(pp => pp.ProductoId == s.ProductoId)?.ProveedorId)).ToList();
        var sinProveedor = asignadas.Where(a => a.ProveedorId is null).Select(a => productos[a.Seleccion.ProductoId].Referencia).ToList();
        if (sinProveedor.Count > 0) return Result.Failure<List<OrdenCompraDto>>(ComprasErrores.SinProveedor(sinProveedor));

        // Las cantidades que no se indicaron toman la sugerida de faltantes.
        var stock = await db.Existencias
            .Where(e => ids.Contains(e.ProductoId) && (sucursalId == null || e.SucursalId == sucursalId))
            .GroupBy(e => e.ProductoId)
            .Select(g => new { g.Key, Cantidad = g.Sum(e => e.Cantidad) })
            .ToDictionaryAsync(x => x.Key, x => x.Cantidad, ct);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            var creadas = new List<Guid>();
            foreach (var grupo in asignadas.GroupBy(a => a.ProveedorId!.Value).OrderBy(g => g.Key))
            {
                var lineas = grupo
                    .GroupBy(a => a.Seleccion.ProductoId)
                    .Select(g =>
                    {
                        var producto = productos[g.Key];
                        var cantidad = g.Any(a => a.Seleccion.Cantidad is not null)
                            ? g.Sum(a => a.Seleccion.Cantidad ?? 0)
                            : ConsultaFaltantes.Sugerida(stock.GetValueOrDefault(g.Key), producto.StockMinimo, producto.StockMaximo);
                        return new LineaOrdenCommand(g.Key, cantidad, null);
                    }).ToList();

                var orden = await servicio.CrearAsync(new CrearOrdenCommand(grupo.Key, sucursalId, null, null, lineas), ct2);
                if (!orden.IsSuccess) return Result.Failure<List<OrdenCompraDto>>(orden.Error!);
                creadas.Add(orden.Value);
            }

            var dtos = new List<OrdenCompraDto>(creadas.Count);
            foreach (var id in creadas) dtos.Add((await LecturaCompras.OrdenAsync(db, id, ct2))!);
            return Result.Success(dtos);
        }, ct);
    }
}

/// <summary>Solo en borrador: cambia productos, cantidades, costos esperados, fecha y notas.</summary>
public sealed class EditarOrdenHandler(ServicioOrdenes servicio, IUnidadDeTrabajo unidad, TimeProvider clock)
{
    public async Task<Result<OrdenCompraDto>> HandleAsync(Guid id, EditarOrdenCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await unidad.EjecutarAsync(t => EditarAsync(id, command, t), ct);
    }

    private async Task<Result<OrdenCompraDto>> EditarAsync(Guid id, EditarOrdenCommand command, CancellationToken ct)
    {
        var db = servicio.Db;
        await db.BloquearOrdenAsync(id, ct);
        var orden = await db.OrdenesCompra.Include(o => o.Lineas).FirstOrDefaultAsync(o => o.Id == id, ct);
        if (orden is null) return Result.Failure<OrdenCompraDto>(ComprasErrores.OrdenNoEncontrada);
        if (await db.Recepciones.AnyAsync(r => r.OrdenCompraId == id && r.Estado != EstadoRecepcion.Descartada, ct))
            return Result.Failure<OrdenCompraDto>(AppError.Conflict("orden_compra.estado",
                "La orden ya tiene recepciones: no se puede editar. Cree otra orden para lo que falte."));

        var lineas = await servicio.PrepararLineasAsync(orden.ProveedorId, command.Lineas ?? [], ct);
        if (!lineas.IsSuccess) return Result.Failure<OrdenCompraDto>(lineas.Error!);

        try { orden.Editar(command.FechaEsperada, lineas.Value, command.Notas, clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure<OrdenCompraDto>(ComprasErrores.Datos(ex)); }

        await db.SaveChangesAsync(ct);
        return Result.Success((await LecturaCompras.OrdenAsync(db, id, ct))!);
    }
}

public enum AccionOrden
{
    MarcarEnviada,
    Cancelar,
}

/// <summary>RF-COM-05: marcar la orden como enviada al proveedor, o cancelarla si no ha llegado nada.</summary>
public sealed class CambiarEstadoOrdenHandler(IComprasDbContext db, IUnidadDeTrabajo unidad, TimeProvider clock)
{
    public async Task<Result<OrdenCompraDto>> HandleAsync(Guid id, AccionOrden accion, CancellationToken ct)
    {
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearOrdenAsync(id, t);
            var orden = await db.OrdenesCompra.Include(o => o.Lineas).FirstOrDefaultAsync(o => o.Id == id, t);
            if (orden is null) return Result.Failure<OrdenCompraDto>(ComprasErrores.OrdenNoEncontrada);

            try
            {
                if (accion == AccionOrden.MarcarEnviada) orden.MarcarEnviada(clock.GetUtcNow());
                else orden.Cancelar(clock.GetUtcNow());
            }
            catch (DomainException ex)
            {
                return Result.Failure<OrdenCompraDto>(AppError.Conflict("orden_compra.estado", ex.Message));
            }

            await db.SaveChangesAsync(t);
            return Result.Success((await LecturaCompras.OrdenAsync(db, id, t))!);
        }, ct);
    }
}

public sealed class ObtenerOrdenHandler(IComprasDbContext db)
{
    public async Task<Result<OrdenCompraDto>> HandleAsync(Guid id, CancellationToken ct) =>
        await LecturaCompras.OrdenAsync(db, id, ct) is { } orden
            ? Result.Success(orden)
            : Result.Failure<OrdenCompraDto>(ComprasErrores.OrdenNoEncontrada);
}

public sealed class ListarOrdenesHandler(IComprasDbContext db)
{
    public async Task<Pagina<OrdenResumenDto>> HandleAsync(OrdenesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (numero, tamano) = Paginacion.Normalizar(query.Pagina, query.Tamano);
        var ordenes = db.OrdenesCompra.AsNoTracking();
        if (query.ProveedorId is { } proveedorId) ordenes = ordenes.Where(o => o.ProveedorId == proveedorId);
        if (query.Estado is { } estado) ordenes = ordenes.Where(o => o.Estado == estado);
        if (query.Desde is { } desde) ordenes = ordenes.Where(o => o.Fecha >= desde);
        if (query.Hasta is { } hasta) ordenes = ordenes.Where(o => o.Fecha <= hasta);

        var total = await ordenes.CountAsync(ct);
        var items = await ordenes.OrderByDescending(o => o.CreadoEn)
            .Skip((numero - 1) * tamano).Take(tamano)
            .Select(o => new OrdenResumenDto(
                o.Id, o.Numero, o.Fecha, o.Estado, o.ProveedorId,
                db.Proveedores.Where(p => p.Id == o.ProveedorId).Select(p => p.Nombre).FirstOrDefault() ?? "",
                o.TotalEstimado, o.Lineas.Count))
            .ToListAsync(ct);
        return new Pagina<OrdenResumenDto>(items, numero, tamano, total);
    }
}

/// <summary>RF-COM-05: la orden en Excel para enviársela al proveedor (con su referencia de cada producto).</summary>
public sealed class ExportarOrdenHandler(IComprasDbContext db, IExcelCompras excel)
{
    public async Task<Result<ArchivoDto>> HandleAsync(Guid id, bool verCostos, CancellationToken ct)
    {
        var orden = await LecturaCompras.OrdenAsync(db, id, ct);
        if (orden is null) return Result.Failure<ArchivoDto>(ComprasErrores.OrdenNoEncontrada);

        List<(string, string)> cabecera =
        [
            ("Orden de compra", orden.Numero),
            ("Proveedor", orden.ProveedorCodigo is null ? orden.ProveedorNombre : $"{orden.ProveedorNombre} ({orden.ProveedorCodigo})"),
            ("Fecha", orden.Fecha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)),
        ];
        if (orden.FechaEsperada is { } esperada) cabecera.Add(("Entrega esperada", esperada.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        if (orden.Notas is { } notas) cabecera.Add(("Notas", notas));

        string[] encabezados =
        [
            "Referencia proveedor", "Referencia", "Producto", "Cantidad",
            .. (verCostos ? ["Costo unitario", "Subtotal"] : Array.Empty<string>()),
        ];
        var filas = orden.Lineas.Select(l => (object?[])
        [
            l.ReferenciaProveedor, l.Referencia, l.Nombre, l.CantidadPedida,
            .. (verCostos ? new object?[] { l.CostoUnitario, l.CostoUnitario is { } c ? decimal.Round(c * l.CantidadPedida, 2) : null } : []),
        ]).ToList();

        return Result.Success(new ArchivoDto(excel.Tabla("Orden de compra", cabecera, encabezados, filas), $"{orden.Numero}.xlsx"));
    }
}

/// <summary>Pasos comunes para crear órdenes (a mano o desde faltantes).</summary>
public sealed class ServicioOrdenes(
    IComprasDbContext db, IConsecutivos consecutivos, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public const string PrefijoOrden = "OC-";

    public IComprasDbContext Db => db;

    /// <summary>Dentro de la transacción: toma el consecutivo y guarda la orden. Devuelve su Id.</summary>
    public async Task<Result<Guid>> CrearAsync(CrearOrdenCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<Guid>(ComprasErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<Guid>(ComprasErrores.SinUsuario);

        var proveedor = await db.Proveedores.FirstOrDefaultAsync(p => p.Id == command.ProveedorId, ct);
        if (proveedor is null) return Result.Failure<Guid>(ComprasErrores.ProveedorNoEncontrado);
        if (!proveedor.Activo) return Result.Failure<Guid>(ComprasErrores.ProveedorInactivo);

        var sucursal = await ContextoCompras.SucursalAsync(db, command.SucursalId, ct);
        if (sucursal is null) return Result.Failure<Guid>(ComprasErrores.SucursalNoEncontrada);

        var lineas = await PrepararLineasAsync(proveedor.Id, command.Lineas ?? [], ct);
        if (!lineas.IsSuccess) return Result.Failure<Guid>(lineas.Error!);

        var hoy = await ContextoCompras.HoyAsync(db, tenantId, clock, ct);
        var numero = await consecutivos.SiguienteAsync(TiposConsecutivo.OrdenCompra, sucursal.Value, PrefijoOrden, ct);
        OrdenCompra orden;
        try
        {
            orden = OrdenCompra.Crear(tenantId, sucursal.Value, proveedor.Id, numero, hoy, command.FechaEsperada, lineas.Value,
                command.Notas, usuarioId, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Result.Failure<Guid>(ComprasErrores.Datos(ex));
        }

        db.OrdenesCompra.Add(orden);
        await db.SaveChangesAsync(ct);
        return Result.Success(orden.Id);
    }

    /// <summary>Valida los productos y completa la referencia y el costo de ese proveedor.</summary>
    public async Task<Result<List<LineaOrdenNueva>>> PrepararLineasAsync(
        Guid proveedorId, IReadOnlyList<LineaOrdenCommand> pedidas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedidas);
        var ids = pedidas.Select(l => l.ProductoId).Distinct().ToList();
        var productos = await db.Productos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var condiciones = await db.ProductoProveedores
            .Where(pp => pp.ProveedorId == proveedorId && ids.Contains(pp.ProductoId))
            .ToDictionaryAsync(pp => pp.ProductoId, ct);

        var lineas = new List<LineaOrdenNueva>(pedidas.Count);
        foreach (var pedida in pedidas)
        {
            if (!productos.TryGetValue(pedida.ProductoId, out var producto))
                return Result.Failure<List<LineaOrdenNueva>>(ComprasErrores.ProductoNoEncontrado(pedida.ProductoId));
            if (producto.Estado == "inactivo")
                return Result.Failure<List<LineaOrdenNueva>>(ComprasErrores.ProductoInactivo(producto.Referencia));
            var vinculo = condiciones.GetValueOrDefault(pedida.ProductoId);
            lineas.Add(new LineaOrdenNueva(pedida.ProductoId, vinculo?.ReferenciaProveedor, pedida.Cantidad,
                pedida.CostoUnitario ?? vinculo?.Costo));
        }
        return Result.Success(lineas);
    }
}

internal static class ContextoCompras
{
    /// <summary>La sucursal indicada (si está activa) o la principal de la empresa.</summary>
    public static Task<Guid?> SucursalAsync(IComprasDbContext db, Guid? sucursalId, CancellationToken ct) =>
        db.Sucursales
            .Where(s => s.Activa && (sucursalId == null ? s.EsPrincipal : s.Id == sucursalId))
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(ct);

    public static async Task<DateOnly> HoyAsync(IComprasDbContext db, Guid tenantId, TimeProvider clock, CancellationToken ct)
    {
        var zona = await db.Empresas.Where(e => e.Id == tenantId).Select(e => e.ZonaHoraria).FirstOrDefaultAsync(ct);
        return FechaEmpresa.Hoy(clock.GetUtcNow(), zona);
    }
}
