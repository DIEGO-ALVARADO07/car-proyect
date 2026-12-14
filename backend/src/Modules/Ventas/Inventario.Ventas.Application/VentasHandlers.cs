using Inventario.Caja.Application;
using Inventario.Caja.Domain;
using Inventario.Existencias.Application;
using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Application;

/// <param name="Descuento">Descuento de la línea en pesos (opcional).</param>
public sealed record LineaVentaCommand(Guid ProductoId, decimal Cantidad, decimal? Descuento);

public sealed record PagoVentaCommand(MetodoPago MetodoPago, decimal Valor, string? Referencia);

/// <param name="ClienteId">Cliente existente, o bien...</param>
/// <param name="Cliente">...los datos de uno nuevo (si el documento ya existe, se usa ese cliente).</param>
/// <param name="DescuentoGeneral">Descuento sobre toda la venta en pesos; se reparte entre las líneas.</param>
/// <param name="DescuentoSinTope">El usuario puede descontar sin el tope de porcentaje (Dueño).</param>
public sealed record RegistrarVentaCommand(
    TipoVenta Tipo,
    Guid? ClienteId,
    DatosCliente? Cliente,
    IReadOnlyList<LineaVentaCommand> Lineas,
    decimal? DescuentoGeneral,
    IReadOnlyList<PagoVentaCommand> Pagos,
    string? Notas,
    bool DescuentoSinTope,
    bool VerCostos);

public sealed record VentasQuery(
    DateTimeOffset? Desde,
    DateTimeOffset? Hasta,
    Guid? VendedorId,
    TipoVenta? Tipo,
    Guid? ClienteId,
    EstadoVenta? Estado,
    EstadoFacturacion? Facturacion,
    bool? RequiereFacturaElectronica,
    string? Numero,
    int? Pagina,
    int? Tamano,
    bool VerTodas);

/// <summary>
/// RF-VEN-01 a 09: registra una venta de contado. En UNA transacción: toma el consecutivo,
/// guarda la venta con el costo congelado, descuenta el stock en el kardex y registra los pagos
/// en la caja abierta del vendedor. Si algo falla (stock insuficiente, caja cerrada), no queda nada.
/// </summary>
public sealed class RegistrarVentaHandler(
    IVentasDbContext db,
    IRegistroCaja caja,
    IRegistroMovimientos kardex,
    IConsecutivos consecutivos,
    IUnidadDeTrabajo unidad,
    ITenantContext tenant,
    IUsuarioActual usuario,
    TimeProvider clock)
{
    public const string PrefijoVenta = "V-";

    public async Task<Result<VentaDto>> HandleAsync(RegistrarVentaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Falla(VentasErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Falla(VentasErrores.SinUsuario);
        if (command.Tipo == TipoVenta.Credito) return Falla(VentasErrores.CreditoNoDisponible);
        if (command.Lineas is not { Count: > 0 }) return Falla(VentasErrores.SinLineas);
        if (command.ClienteId is not null && command.Cliente is not null) return Falla(VentasErrores.ClienteAmbiguo);

        // RF-VEN-01: sin caja abierta no hay venta.
        var sesion = await caja.SesionAbiertaDelUsuarioAsync(ct);
        if (sesion is null) return Falla(CajaErrores.SinSesion);

        var lineas = await PrepararLineasAsync(command.Lineas, ct);
        if (!lineas.IsSuccess) return Falla(lineas.Error!);

        if (!command.DescuentoSinTope && await ValidarTopeDescuentoAsync(usuarioId, lineas.Value, command.DescuentoGeneral ?? 0, ct) is { } exceso)
            return Falla(exceso);

        var permitirNegativo = await db.Configuraciones
            .Where(c => c.TenantId == tenantId).Select(c => c.PermitirStockNegativo).FirstOrDefaultAsync(ct);
        var ahora = clock.GetUtcNow();
        var tope = await TopeFacturaElectronicaAsync(tenantId, ahora, ct);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            var cliente = await ResolverClienteAsync(tenantId, command, ahora, ct2);
            if (!cliente.IsSuccess) return Falla(cliente.Error!);

            var numero = await consecutivos.SiguienteAsync(TiposConsecutivo.Venta, sesion.SucursalId, PrefijoVenta, ct2);
            Venta venta;
            try
            {
                venta = Venta.RegistrarContado(
                    tenantId, sesion.SucursalId, numero, cliente.Value, usuarioId, sesion.Id, lineas.Value,
                    command.DescuentoGeneral ?? 0,
                    [.. (command.Pagos ?? []).Select(p => new PagoNuevo(p.MetodoPago, p.Valor, p.Referencia))],
                    tope, command.Notas, ahora);
            }
            catch (DomainException ex)
            {
                return Falla(VentasErrores.Datos(ex));
            }

            db.Ventas.Add(venta);
            await db.SaveChangesAsync(ct2);

            // RF-VEN-09 / RF-INV-09: el stock sale con el costo congelado de la venta.
            var salidas = venta.Lineas.Select(l => new SolicitudMovimiento(
                l.ProductoId, venta.SucursalId, TipoMovimiento.Venta, -l.Cantidad,
                CostoUnitario: l.CostoUnitario, DocumentoTipo: DocumentosVenta.Venta, DocumentoId: venta.Id)).ToList();
            var movimientos = await kardex.RegistrarAsync(salidas, permitirNegativo, ct2);
            if (!movimientos.IsSuccess) return Falla(movimientos.Error!);

            // RN-08: a la caja entra solo lo efectivamente pagado.
            var ingresos = venta.Pagos.Select(p => new SolicitudMovimientoCaja(
                TipoMovimientoCaja.Venta, p.MetodoPago, p.Valor, DocumentosVenta.Venta, venta.Id, $"Venta {venta.Numero}")).ToList();
            var registro = await caja.RegistrarAsync(sesion.Id, ingresos, ct2);
            if (!registro.IsSuccess) return Falla(registro.Error!);

            return Result.Success((await LecturaVentas.VentaAsync(db, venta.Id, command.VerCostos, ct2))!);
        }, ct);
    }

    /// <summary>Toma precio, costo y descripción de cada producto. RN-03: sin precio no se vende.</summary>
    private async Task<Result<List<LineaVentaNueva>>> PrepararLineasAsync(IReadOnlyList<LineaVentaCommand> pedidas, CancellationToken ct)
    {
        var ids = pedidas.Select(l => l.ProductoId).Distinct().ToList();
        var productos = await db.Productos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        var lineas = new List<LineaVentaNueva>(pedidas.Count);
        foreach (var pedida in pedidas)
        {
            if (!productos.TryGetValue(pedida.ProductoId, out var producto))
                return Result.Failure<List<LineaVentaNueva>>(VentasErrores.ProductoNoEncontrado(pedida.ProductoId));
            if (producto.Estado == EstadosProducto.Inactivo)
                return Result.Failure<List<LineaVentaNueva>>(VentasErrores.ProductoInactivo(producto.Referencia));
            if (producto.PrecioVenta is not { } precio)
                return Result.Failure<List<LineaVentaNueva>>(VentasErrores.SinPrecio(producto.Referencia));

            lineas.Add(new LineaVentaNueva(
                producto.Id, producto.Referencia, producto.Nombre ?? producto.Referencia, pedida.Cantidad, precio,
                pedida.Descuento ?? 0, producto.CostoPromedio ?? 0));
        }
        return Result.Success(lineas);
    }

    /// <summary>RF-VEN-03: ni cada línea ni la venta completa pueden pasar el % máximo del vendedor.</summary>
    private async Task<AppError?> ValidarTopeDescuentoAsync(
        Guid usuarioId, List<LineaVentaNueva> lineas, decimal descuentoGeneral, CancellationToken ct)
    {
        var tope = await db.Usuarios.Where(u => u.Id == usuarioId).Select(u => u.DescuentoMaximoPct).FirstOrDefaultAsync(ct);
        decimal brutoTotal = 0, descuentoTotal = descuentoGeneral;
        foreach (var linea in lineas)
        {
            var bruto = linea.Cantidad * linea.PrecioUnitario;
            if (linea.Descuento > 0 && linea.Descuento * 100 > tope * bruto) return VentasErrores.DescuentoExcedido(tope);
            brutoTotal += bruto;
            descuentoTotal += linea.Descuento;
        }
        return descuentoTotal > 0 && descuentoTotal * 100 > tope * brutoTotal ? VentasErrores.DescuentoExcedido(tope) : null;
    }

    /// <summary>RF-VEN-17: 5 UVT del año de la venta en la zona horaria de la empresa (o del último año cargado).</summary>
    private async Task<decimal?> TopeFacturaElectronicaAsync(Guid tenantId, DateTimeOffset ahora, CancellationToken ct)
    {
        var zona = await db.Empresas.Where(e => e.Id == tenantId).Select(e => e.ZonaHoraria).FirstOrDefaultAsync(ct);
        var anio = FechaLocal(ahora, zona).Year;
        var uvt = await db.ValoresUvt.Where(u => u.Anio <= anio).OrderByDescending(u => u.Anio)
            .Select(u => (decimal?)u.Valor).FirstOrDefaultAsync(ct);
        return uvt * Facturacion.UvtFacturaElectronica;
    }

    private static DateTimeOffset FechaLocal(DateTimeOffset ahora, string? zona)
    {
        try { return zona is null ? ahora : TimeZoneInfo.ConvertTime(ahora, TimeZoneInfo.FindSystemTimeZoneById(zona)); }
        catch (TimeZoneNotFoundException) { return ahora; }
        catch (InvalidTimeZoneException) { return ahora; }
    }

    /// <summary>RF-VEN-08: cliente opcional. Con datos nuevos, si el documento ya existe se usa ese cliente.</summary>
    private async Task<Result<Guid?>> ResolverClienteAsync(Guid tenantId, RegistrarVentaCommand command, DateTimeOffset ahora, CancellationToken ct)
    {
        if (command.ClienteId is { } clienteId)
            return await db.Clientes.AnyAsync(c => c.Id == clienteId, ct)
                ? Result.Success<Guid?>(clienteId)
                : Result.Failure<Guid?>(VentasErrores.ClienteNoEncontrado);

        if (command.Cliente is not { } datos) return Result.Success<Guid?>(null);

        Cliente nuevo;
        try { nuevo = Cliente.Crear(tenantId, datos, ahora); }
        catch (DomainException ex) { return Result.Failure<Guid?>(VentasErrores.Datos(ex)); }

        var existente = await db.Clientes
            .Where(c => c.TipoDocumento == nuevo.TipoDocumento && c.NumeroDocumento == nuevo.NumeroDocumento)
            .Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
        if (existente is not null) return Result.Success(existente);

        db.Clientes.Add(nuevo);
        return Result.Success<Guid?>(nuevo.Id);
    }

    private static Result<VentaDto> Falla(AppError error) => Result.Failure<VentaDto>(error);
}

/// <summary>Detalle de una venta (RF-VEN-10). El vendedor solo ve las suyas; el supervisor, todas.</summary>
public sealed class ObtenerVentaHandler(IVentasDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<VentaDto>> HandleAsync(Guid id, bool verTodas, bool verCostos, CancellationToken ct)
    {
        var venta = await LecturaVentas.VentaAsync(db, id, verCostos, ct);
        if (venta is null || (!verTodas && venta.VendedorId != usuario.UsuarioId))
            return Result.Failure<VentaDto>(VentasErrores.VentaNoEncontrada);
        return Result.Success(venta);
    }
}

/// <summary>RF-VEN-14: historial de ventas con filtros, la más reciente primero.</summary>
public sealed class ListarVentasHandler(IVentasDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<Pagina<VentaResumenDto>>> HandleAsync(VentasQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<Pagina<VentaResumenDto>>(VentasErrores.SinUsuario);

        var (numero, tamano) = Paginacion.Normalizar(query.Pagina, query.Tamano);
        var ventas = db.Ventas.AsNoTracking();
        if (!query.VerTodas) ventas = ventas.Where(v => v.VendedorId == usuarioId);
        else if (query.VendedorId is { } vendedorId) ventas = ventas.Where(v => v.VendedorId == vendedorId);
        if (query.Desde is { } desde) ventas = ventas.Where(v => v.Fecha >= desde);
        if (query.Hasta is { } hasta) ventas = ventas.Where(v => v.Fecha <= hasta);
        if (query.Tipo is { } tipo) ventas = ventas.Where(v => v.Tipo == tipo);
        if (query.ClienteId is { } clienteId) ventas = ventas.Where(v => v.ClienteId == clienteId);
        if (query.Estado is { } estado) ventas = ventas.Where(v => v.Estado == estado);
        if (query.RequiereFacturaElectronica is { } requiere) ventas = ventas.Where(v => v.RequiereFacturaElectronica == requiere);
        if (query.Facturacion is { } facturacion)
        {
            ventas = ventas.Where(v => v.EstadoFacturacion == facturacion);
            // "Por facturar" no incluye las anuladas: esas ya no se facturan.
            if (facturacion == EstadoFacturacion.PorFacturar) ventas = ventas.Where(v => v.Estado == EstadoVenta.Registrada);
        }
        if (!string.IsNullOrWhiteSpace(query.Numero))
        {
            var texto = query.Numero.Trim().ToUpperInvariant();
            ventas = ventas.Where(v => v.Numero.Contains(texto));
        }

        var total = await ventas.CountAsync(ct);
        var items = await ventas
            .OrderByDescending(v => v.Fecha).ThenByDescending(v => v.Id)
            .Skip((numero - 1) * tamano).Take(tamano)
            .Select(v => new VentaResumenDto(
                v.Id, v.Numero, v.Fecha, v.Tipo, v.Estado, v.VendedorId,
                db.Usuarios.Where(u => u.Id == v.VendedorId).Select(u => u.Nombre).FirstOrDefault() ?? "",
                v.ClienteId,
                db.Clientes.Where(c => c.Id == v.ClienteId).Select(c => c.Nombre).FirstOrDefault(),
                v.Total, v.RequiereFacturaElectronica, v.EstadoFacturacion, v.NumeroFacturaExterna))
            .ToListAsync(ct);

        return Result.Success(new Pagina<VentaResumenDto>(items, numero, tamano, total));
    }
}

/// <summary>
/// RF-VEN-12: anula una venta con motivo. Devuelve el stock al kardex y registra la salida del
/// dinero en la caja donde se cobró (o, si ya se cerró, en la caja abierta de quien anula).
/// El número de la venta se conserva (RN-17: sin saltos).
/// </summary>
public sealed class AnularVentaHandler(
    IVentasDbContext db,
    IRegistroCaja caja,
    IRegistroMovimientos kardex,
    IUnidadDeTrabajo unidad,
    IUsuarioActual usuario,
    TimeProvider clock)
{
    public async Task<Result<VentaDto>> HandleAsync(Guid ventaId, string? motivo, bool verCostos, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<VentaDto>(VentasErrores.SinUsuario);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            // Con la venta bloqueada, dos anulaciones simultáneas no devuelven el stock dos veces.
            await db.BloquearVentaAsync(ventaId, ct2);
            var venta = await db.Ventas.Include(v => v.Lineas).Include(v => v.Pagos).FirstOrDefaultAsync(v => v.Id == ventaId, ct2);
            if (venta is null) return Result.Failure<VentaDto>(VentasErrores.VentaNoEncontrada);
            if (venta.Estado == EstadoVenta.Anulada) return Result.Failure<VentaDto>(VentasErrores.YaAnulada);

            try { venta.Anular(motivo, usuarioId, clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<VentaDto>(VentasErrores.Datos(ex)); }

            await db.SaveChangesAsync(ct2);

            var entradas = venta.Lineas.Select(l => new SolicitudMovimiento(
                l.ProductoId, venta.SucursalId, TipoMovimiento.AnulacionVenta, l.Cantidad,
                CostoUnitario: l.CostoUnitario, DocumentoTipo: DocumentosVenta.Venta, DocumentoId: venta.Id,
                Motivo: $"Anulación de {venta.Numero}")).ToList();
            var movimientos = await kardex.RegistrarAsync(entradas, permitirNegativo: true, ct2);
            if (!movimientos.IsSuccess) return Result.Failure<VentaDto>(movimientos.Error!);

            if (venta.Pagos.Count > 0)
            {
                var sesion = await caja.SesionAbiertaAsync(venta.SesionCajaId, ct2) ?? await caja.SesionAbiertaDelUsuarioAsync(ct2);
                if (sesion is null) return Result.Failure<VentaDto>(VentasErrores.SinCajaParaDevolver);

                var salidas = venta.Pagos.Select(p => new SolicitudMovimientoCaja(
                    TipoMovimientoCaja.Anulacion, p.MetodoPago, -p.Valor, DocumentosVenta.Venta, venta.Id,
                    $"Anulación de {venta.Numero}")).ToList();
                var registro = await caja.RegistrarAsync(sesion.Id, salidas, ct2);
                if (!registro.IsSuccess) return Result.Failure<VentaDto>(registro.Error!);
            }

            return Result.Success((await LecturaVentas.VentaAsync(db, venta.Id, verCostos, ct2))!);
        }, ct);
    }
}

/// <summary>RF-VEN-11: registra el número de la factura emitida a mano y marca la venta como facturada.</summary>
public sealed class FacturarVentaHandler(IVentasDbContext db, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<VentaDto>> HandleAsync(Guid ventaId, string? numeroFactura, bool verCostos, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<VentaDto>(VentasErrores.SinUsuario);
        var venta = await db.Ventas.FirstOrDefaultAsync(v => v.Id == ventaId, ct);
        if (venta is null) return Result.Failure<VentaDto>(VentasErrores.VentaNoEncontrada);

        try { venta.MarcarFacturada(numeroFactura, usuarioId, clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure<VentaDto>(VentasErrores.Datos(ex)); }

        await db.SaveChangesAsync(ct);
        return Result.Success((await LecturaVentas.VentaAsync(db, venta.Id, verCostos, ct))!);
    }
}

/// <summary>Textos que la venta deja en el kardex y en la caja para enlazar el documento.</summary>
public static class DocumentosVenta
{
    public const string Venta = "venta";
}

/// <summary>Estados del producto tal como los guarda el Catálogo.</summary>
internal static class EstadosProducto
{
    public const string Inactivo = "inactivo";
}

internal static class LecturaVentas
{
    public static async Task<VentaDto?> VentaAsync(IVentasDbContext db, Guid id, bool verCostos, CancellationToken ct)
    {
        var v = await db.Ventas.AsNoTracking()
            .Include(x => x.Lineas).Include(x => x.Pagos)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return null;

        var nombres = await db.Ventas.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                Sucursal = db.Sucursales.Where(s => s.Id == x.SucursalId).Select(s => s.Nombre).FirstOrDefault(),
                Vendedor = db.Usuarios.Where(u => u.Id == x.VendedorId).Select(u => u.Nombre).FirstOrDefault(),
                Cliente = db.Clientes.Where(c => c.Id == x.ClienteId)
                    .Select(c => new ClienteResumenDto(c.Id, c.TipoDocumento, c.NumeroDocumento, c.Nombre, c.Telefono))
                    .FirstOrDefault(),
            })
            .FirstAsync(ct);

        return new VentaDto(
            v.Id, v.Numero, v.Fecha, v.Tipo, v.Estado, v.SucursalId, nombres.Sucursal ?? "", v.VendedorId, nombres.Vendedor ?? "",
            v.SesionCajaId, nombres.Cliente, v.Subtotal, v.DescuentoTotal, v.Total,
            verCostos ? v.CostoTotal : null, verCostos ? v.Margen : null,
            v.RequiereFacturaElectronica, v.EstadoFacturacion, v.NumeroFacturaExterna, v.FacturadaEn,
            v.MotivoAnulacion, v.AnuladaEn, v.Notas,
            [.. v.Lineas.OrderBy(l => l.Id).Select(l => new VentaLineaDto(
                l.Id, l.ProductoId, l.Referencia, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Descuento, l.Subtotal,
                verCostos ? l.CostoUnitario : null))],
            [.. v.Pagos.OrderBy(p => p.Id).Select(p => new VentaPagoDto(p.MetodoPago, p.Valor, p.Referencia))]);
    }
}
