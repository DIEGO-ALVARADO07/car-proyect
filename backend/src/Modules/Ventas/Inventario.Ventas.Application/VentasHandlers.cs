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

/// <param name="Descuento">Descuento de la línea en pesos (opcional).</param>
public sealed record LineaVentaCommand(Guid ProductoId, decimal Cantidad, decimal? Descuento);

public sealed record PagoVentaCommand(MetodoPago MetodoPago, decimal Valor, string? Referencia);

/// <summary>RF-CAR-01: el plan que pide el cliente.</summary>
public sealed record PlanCreditoCommand(int NumeroCuotas, FrecuenciaCuotas Frecuencia, DateOnly FechaPrimerVencimiento);

/// <param name="ClienteId">Cliente existente, o bien...</param>
/// <param name="Cliente">...los datos de uno nuevo (si el documento ya existe, se usa ese cliente; en
/// crédito además se actualizan sus datos y autorizaciones con lo que se diligenció).</param>
/// <param name="DescuentoGeneral">Descuento sobre toda la venta en pesos; se reparte entre las líneas.</param>
/// <param name="Pagos">Contado: los pagos (suman el total). Crédito: la cuota inicial (puede no haber).</param>
/// <param name="DescuentoSinTope">El usuario puede descontar sin el tope de porcentaje (Dueño).</param>
/// <param name="PuedeAprobarCredito">El usuario aprueba créditos (Dueño): no necesita solicitud.</param>
public sealed record RegistrarVentaCommand(
    TipoVenta Tipo,
    Guid? ClienteId,
    DatosCliente? Cliente,
    IReadOnlyList<LineaVentaCommand> Lineas,
    decimal? DescuentoGeneral,
    IReadOnlyList<PagoVentaCommand> Pagos,
    string? Notas,
    bool DescuentoSinTope,
    bool VerCostos,
    PlanCreditoCommand? Credito = null,
    bool PuedeAprobarCredito = false);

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
    bool VerTodas,
    bool Exportar = false);

/// <summary>
/// RF-VEN-01 a 09: registra una venta. De contado, en UNA transacción: toma el consecutivo, guarda
/// la venta con el costo congelado, descuenta el stock en el kardex y registra los pagos en la caja
/// abierta del vendedor. A crédito (RF-VEN-07): igual, pero a la caja entra solo la cuota inicial y
/// se crea el crédito con su plan; si el cliente aún no tiene crédito habilitado y la política lo
/// pide, queda una solicitud para el Dueño y no se toca ni el stock ni la caja (RF-CAR-15).
/// </summary>
public sealed class RegistrarVentaHandler(
    IVentasDbContext db,
    IRegistroCaja caja,
    IRegistroCreditos creditos,
    ServicioVentas servicio,
    IUnidadDeTrabajo unidad,
    ITenantContext tenant,
    IUsuarioActual usuario,
    INotificador notificador,
    TimeProvider clock)
{
    public async Task<Result<RegistroVentaDto>> HandleAsync(RegistrarVentaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Falla(VentasErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Falla(VentasErrores.SinUsuario);
        if (command.Lineas is not { Count: > 0 }) return Falla(VentasErrores.SinLineas);
        if (command.ClienteId is not null && command.Cliente is not null) return Falla(VentasErrores.ClienteAmbiguo);
        var esCredito = command.Tipo == TipoVenta.Credito;
        if (esCredito && command.ClienteId is null && command.Cliente is null) return Falla(VentasErrores.CreditoSinCliente);
        if (esCredito && command.Credito is null) return Falla(VentasErrores.CreditoSinPlan);

        // RF-VEN-01: sin caja abierta no hay venta.
        var sesion = await caja.SesionAbiertaDelUsuarioAsync(ct);
        if (sesion is null) return Falla(CajaErrores.SinSesion);

        var lineas = await servicio.PrepararLineasAsync(command.Lineas, ct);
        if (!lineas.IsSuccess) return Falla(lineas.Error!);

        var descuentoGeneral = command.DescuentoGeneral ?? 0;
        if (!command.DescuentoSinTope && await servicio.ValidarTopeDescuentoAsync(usuarioId, lineas.Value, descuentoGeneral, ct) is { } exceso)
            return Falla(exceso);

        var pagos = (command.Pagos ?? []).Select(p => new PagoNuevo(p.MetodoPago, p.Valor, p.Referencia)).ToList();
        var ahora = clock.GetUtcNow();

        if (!esCredito)
        {
            return await unidad.EjecutarAsync(async ct2 =>
            {
                var cliente = await ResolverClienteAsync(tenantId, command, actualizar: false, ahora, ct2);
                if (!cliente.IsSuccess) return Falla(cliente.Error!);

                var venta = await servicio.GuardarAsync(new VentaAGuardar(
                    TipoVenta.Contado, tenantId, sesion, cliente.Value?.Id, usuarioId, lineas.Value, descuentoGeneral, pagos,
                    command.Notas, null, null), ct2);
                return venta.IsSuccess
                    ? Result.Success(new RegistroVentaDto(await servicio.LeerAsync(venta.Value, command.VerCostos, ct2), null))
                    : Falla(venta.Error!);
            }, ct);
        }

        decimal total;
        try { total = Venta.CalcularTotal(lineas.Value, descuentoGeneral); }
        catch (DomainException ex) { return Falla(VentasErrores.Datos(ex)); }
        var cuotaInicial = pagos.Sum(p => p.Valor);
        if (cuotaInicial >= total)
            return Falla(VentasErrores.Datos(new DomainException($"La cuota inicial ({cuotaInicial:N2}) debe ser menor que el total ({total:N2}).")));

        var plan = command.Credito!;
        var condiciones = await creditos.CondicionesAsync(ct);

        return await unidad.EjecutarAsync(async ct2 =>
        {
            var resuelto = await ResolverClienteAsync(tenantId, command, actualizar: true, ahora, ct2);
            if (!resuelto.IsSuccess) return Falla(resuelto.Error!);
            var cliente = resuelto.Value!;
            if (!cliente.AutorizaDatos) return Falla(VentasErrores.CreditoSinAutorizacion);

            // RF-CAR-18 y RF-CAR-04: mora y cupo; el Dueño puede pasar por encima.
            var estado = await creditos.EstadoClienteAsync(cliente.Id, ct2);
            var financiado = total - cuotaInicial;
            if (!command.PuedeAprobarCredito)
            {
                if (condiciones.BloquearSiMora && estado.TieneCuotasVencidas) return Falla(VentasErrores.ClienteEnMora);
                if (cliente.CupoCredito > 0 && estado.SaldoPendiente + financiado > cliente.CupoCredito)
                    return Falla(VentasErrores.CupoExcedido(Math.Max(0, cliente.CupoCredito - estado.SaldoPendiente)));
            }

            // El plan se valida (plazo, usura) antes de pedir aprobación o de vender.
            var simulacion = await creditos.SimularAsync(
                new PlanCreditoSolicitud(financiado, plan.NumeroCuotas, plan.Frecuencia, plan.FechaPrimerVencimiento), ct2);
            if (!simulacion.IsSuccess) return Falla(simulacion.Error!);

            if (condiciones.RequiereAprobacionPrimerCredito && !cliente.CreditoHabilitado && !command.PuedeAprobarCredito)
            {
                var solicitud = await CrearSolicitudAsync(tenantId, sesion.SucursalId, usuarioId, cliente, lineas.Value,
                    descuentoGeneral, pagos, command.Notas, total, plan, condiciones.HorasValidezSolicitud, ahora, ct2);
                return solicitud.IsSuccess
                    ? Result.Success(new RegistroVentaDto(null, await LecturaSolicitudes.SolicitudAsync(db, solicitud.Value, ahora, ct2)))
                    : Falla(solicitud.Error!);
            }

            // RF-CAR-20: si el Dueño vende él mismo, el cliente queda habilitado sin solicitud.
            if (command.PuedeAprobarCredito) cliente.HabilitarCredito(usuarioId, ahora);

            var venta = await servicio.GuardarAsync(new VentaAGuardar(
                TipoVenta.Credito, tenantId, sesion, cliente.Id, usuarioId, lineas.Value, descuentoGeneral, pagos,
                command.Notas, plan, null), ct2);
            return venta.IsSuccess
                ? Result.Success(new RegistroVentaDto(await servicio.LeerAsync(venta.Value, command.VerCostos, ct2), null))
                : Falla(venta.Error!);
        }, ct);
    }

    private async Task<Result<Guid>> CrearSolicitudAsync(
        Guid tenantId, Guid sucursalId, Guid usuarioId, Cliente cliente, List<LineaVentaNueva> lineas, decimal descuentoGeneral,
        List<PagoNuevo> pagos, string? notas, decimal total, PlanCreditoCommand plan, int horasValidez, DateTimeOffset ahora,
        CancellationToken ct)
    {
        // Una sola solicitud viva por cliente; las que vencieron se dejan marcadas.
        var anteriores = await db.SolicitudesCredito
            .Where(s => s.ClienteId == cliente.Id && s.Estado == EstadoSolicitudCredito.Pendiente).ToListAsync(ct);
        if (anteriores.Any(s => s.EstadoEn(ahora) == EstadoSolicitudCredito.Pendiente))
            return Result.Failure<Guid>(VentasErrores.SolicitudPendiente);
        foreach (var anterior in anteriores) anterior.MarcarVencida(ahora);

        var carrito = new CarritoSolicitud(
            [.. lineas.Select(l => new LineaCarrito(l.ProductoId, l.Referencia, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Descuento))],
            descuentoGeneral,
            [.. pagos.Select(p => new PagoCarrito(p.MetodoPago, p.Valor, p.Referencia))],
            notas);

        SolicitudCredito solicitud;
        try
        {
            solicitud = SolicitudCredito.Crear(tenantId, sucursalId, cliente.Id, usuarioId, carrito, total,
                plan.NumeroCuotas, plan.Frecuencia, plan.FechaPrimerVencimiento, horasValidez, ahora);
        }
        catch (DomainException ex)
        {
            return Result.Failure<Guid>(VentasErrores.Datos(ex));
        }

        db.SolicitudesCredito.Add(solicitud);
        await db.SaveChangesAsync(ct);

        // RF-CAR-15: el Dueño aprueba o rechaza desde la notificación.
        await notificador.NotificarAsync(new Aviso(EventosNotificacion.CreditoPorAprobar, "Crédito por aprobar",
            $"{cliente.Nombre} pide su primer crédito: {Formato.Pesos(total - pagos.Sum(p => p.Valor))} en {plan.NumeroCuotas} cuotas "
            + $"(compra de {Formato.Pesos(total)}).")
            { EntidadTipo = "solicitud_credito", EntidadId = solicitud.Id }, ct);
        return Result.Success(solicitud.Id);
    }

    /// <summary>
    /// RF-VEN-08: cliente opcional (obligatorio en crédito). Con datos nuevos, si el documento ya
    /// existe se usa ese cliente; en crédito sus datos se actualizan con lo diligenciado (RF-CAR-01).
    /// </summary>
    private async Task<Result<Cliente?>> ResolverClienteAsync(
        Guid tenantId, RegistrarVentaCommand command, bool actualizar, DateTimeOffset ahora, CancellationToken ct)
    {
        if (command.ClienteId is { } clienteId)
        {
            var existente = await db.Clientes.FirstOrDefaultAsync(c => c.Id == clienteId, ct);
            return existente is not null ? Result.Success<Cliente?>(existente) : Result.Failure<Cliente?>(VentasErrores.ClienteNoEncontrado);
        }

        if (command.Cliente is not { } datos) return Result.Success<Cliente?>(null);

        var registro = await LecturaClientes.RegistroAsync(db, tenantId, OrigenAutorizacion.Venta, usuario.UsuarioId, ct);
        Cliente nuevo;
        try { nuevo = Cliente.Crear(tenantId, datos, registro, ahora); }
        catch (DomainException ex) { return Result.Failure<Cliente?>(VentasErrores.Datos(ex)); }

        var mismo = await db.Clientes
            .FirstOrDefaultAsync(c => c.TipoDocumento == nuevo.TipoDocumento && c.NumeroDocumento == nuevo.NumeroDocumento, ct);
        if (mismo is not null)
        {
            if (actualizar)
            {
                try { mismo.Actualizar(datos, registro, ahora); }
                catch (DomainException ex) { return Result.Failure<Cliente?>(VentasErrores.Datos(ex)); }
            }
            return Result.Success<Cliente?>(mismo);
        }

        db.Clientes.Add(nuevo);
        return Result.Success<Cliente?>(nuevo);
    }

    private static Result<RegistroVentaDto> Falla(AppError error) => Result.Failure<RegistroVentaDto>(error);
}

/// <summary>Venta lista para guardar (de contado, a crédito o desde una solicitud aprobada).</summary>
public sealed record VentaAGuardar(
    TipoVenta Tipo,
    Guid TenantId,
    SesionAbiertaDto Sesion,
    Guid? ClienteId,
    Guid VendedorId,
    List<LineaVentaNueva> Lineas,
    decimal DescuentoGeneral,
    List<PagoNuevo> Pagos,
    string? Notas,
    PlanCreditoCommand? Plan,
    Guid? SolicitudCreditoId);

/// <summary>Pasos comunes de la venta que usan el registro directo y la aprobación de una solicitud.</summary>
public sealed class ServicioVentas(
    IVentasDbContext db,
    IRegistroCaja caja,
    IRegistroMovimientos kardex,
    IRegistroCreditos creditos,
    IConsecutivos consecutivos,
    INotificador notificador,
    TimeProvider clock)
{
    public const string PrefijoVenta = "V-";

    /// <summary>
    /// Dentro de la transacción del caso de uso: toma el consecutivo, guarda la venta, descuenta el
    /// stock con el costo congelado, registra el dinero en la caja y, si es a crédito, crea el crédito.
    /// </summary>
    public async Task<Result<Guid>> GuardarAsync(VentaAGuardar v, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(v);
        var ahora = clock.GetUtcNow();
        var permitirNegativo = await db.Configuraciones
            .Where(c => c.TenantId == v.TenantId).Select(c => c.PermitirStockNegativo).FirstOrDefaultAsync(ct);
        var tope = await TopeFacturaElectronicaAsync(v.TenantId, ahora, ct);

        var numero = await consecutivos.SiguienteAsync(TiposConsecutivo.Venta, v.Sesion.SucursalId, PrefijoVenta, ct);
        Venta venta;
        try
        {
            venta = v.Tipo == TipoVenta.Credito
                ? Venta.RegistrarCredito(v.TenantId, v.Sesion.SucursalId, numero, v.ClienteId ?? Guid.Empty, v.VendedorId,
                    v.Sesion.Id, v.Lineas, v.DescuentoGeneral, v.Pagos, tope, v.Notas, ahora)
                : Venta.RegistrarContado(v.TenantId, v.Sesion.SucursalId, numero, v.ClienteId, v.VendedorId,
                    v.Sesion.Id, v.Lineas, v.DescuentoGeneral, v.Pagos, tope, v.Notas, ahora);
        }
        catch (DomainException ex)
        {
            return Result.Failure<Guid>(VentasErrores.Datos(ex));
        }

        db.Ventas.Add(venta);
        await db.SaveChangesAsync(ct);

        // RF-VEN-09 / RF-INV-09: el stock sale con el costo congelado de la venta.
        var salidas = venta.Lineas.Select(l => new SolicitudMovimiento(
            l.ProductoId, venta.SucursalId, TipoMovimiento.Venta, -l.Cantidad,
            CostoUnitario: l.CostoUnitario, DocumentoTipo: DocumentosVenta.Venta, DocumentoId: venta.Id)).ToList();
        var movimientos = await kardex.RegistrarAsync(salidas, permitirNegativo, ct);
        if (!movimientos.IsSuccess) return Result.Failure<Guid>(movimientos.Error!);

        // RN-08: a la caja entra solo lo efectivamente pagado (en crédito, la cuota inicial).
        var ingresos = venta.Pagos.Select(p => new SolicitudMovimientoCaja(
            TipoMovimientoCaja.Venta, p.MetodoPago, p.Valor, DocumentosVenta.Venta, venta.Id,
            venta.Tipo == TipoVenta.Credito ? $"Cuota inicial de la venta {venta.Numero}" : $"Venta {venta.Numero}")).ToList();
        var registro = await caja.RegistrarAsync(v.Sesion.Id, ingresos, ct);
        if (!registro.IsSuccess) return Result.Failure<Guid>(registro.Error!);

        if (v.Tipo == TipoVenta.Credito && v.Plan is { } plan)
        {
            var credito = await creditos.CrearAsync(new NuevoCredito(
                venta.Id, venta.ClienteId!.Value, venta.SucursalId, v.SolicitudCreditoId, venta.Total, venta.CuotaInicial,
                plan.NumeroCuotas, plan.Frecuencia, plan.FechaPrimerVencimiento, venta.VendedorId), ct);
            if (!credito.IsSuccess) return Result.Failure<Guid>(credito.Error!);
        }

        // RF-VEN-15: el Dueño se entera de cada venta (la de crédito como CREDITO_NUEVO).
        await notificador.NotificarAsync(venta.Tipo == TipoVenta.Credito
            ? new Aviso(EventosNotificacion.CreditoNuevo, "Nueva venta a crédito",
                $"Venta {venta.Numero} a crédito por {Formato.Pesos(venta.Total)} (cuota inicial {Formato.Pesos(venta.CuotaInicial)}).")
                { EntidadTipo = "venta", EntidadId = venta.Id }
            : new Aviso(EventosNotificacion.VentaRegistrada, "Venta realizada", $"Venta {venta.Numero} de contado por {Formato.Pesos(venta.Total)}.")
                { EntidadTipo = "venta", EntidadId = venta.Id }, ct);

        return Result.Success(venta.Id);
    }

    public async Task<VentaDto> LeerAsync(Guid ventaId, bool verCostos, CancellationToken ct) =>
        (await LecturaVentas.VentaAsync(db, ventaId, verCostos, ct))!;

    /// <summary>Toma precio, costo y descripción de cada producto. RN-03: sin precio no se vende.</summary>
    public async Task<Result<List<LineaVentaNueva>>> PrepararLineasAsync(IReadOnlyList<LineaVentaCommand> pedidas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedidas);
        var productos = await ProductosAsync(pedidas.Select(l => l.ProductoId), ct);
        var lineas = new List<LineaVentaNueva>(pedidas.Count);
        foreach (var pedida in pedidas)
        {
            if (Validar(productos, pedida.ProductoId) is { } error) return Result.Failure<List<LineaVentaNueva>>(error);
            var producto = productos[pedida.ProductoId];
            if (producto.PrecioVenta is not { } precio)
                return Result.Failure<List<LineaVentaNueva>>(VentasErrores.SinPrecio(producto.Referencia));

            lineas.Add(new LineaVentaNueva(
                producto.Id, producto.Referencia, producto.Nombre ?? producto.Referencia, pedida.Cantidad, precio,
                pedida.Descuento ?? 0, producto.CostoPromedio ?? 0));
        }
        return Result.Success(lineas);
    }

    /// <summary>
    /// Líneas de una solicitud aprobada: el precio y el descuento son los que se le ofrecieron al
    /// cliente; el costo es el de hoy (el del momento en que sale el stock).
    /// </summary>
    public async Task<Result<List<LineaVentaNueva>>> LineasDelCarritoAsync(CarritoSolicitud carrito, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carrito);
        var productos = await ProductosAsync(carrito.Lineas.Select(l => l.ProductoId), ct);
        var lineas = new List<LineaVentaNueva>(carrito.Lineas.Count);
        foreach (var l in carrito.Lineas)
        {
            if (Validar(productos, l.ProductoId) is { } error) return Result.Failure<List<LineaVentaNueva>>(error);
            lineas.Add(new LineaVentaNueva(
                l.ProductoId, l.Referencia, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Descuento,
                productos[l.ProductoId].CostoPromedio ?? 0));
        }
        return Result.Success(lineas);
    }

    /// <summary>RF-VEN-03: ni cada línea ni la venta completa pueden pasar el % máximo del vendedor.</summary>
    public async Task<AppError?> ValidarTopeDescuentoAsync(
        Guid usuarioId, List<LineaVentaNueva> lineas, decimal descuentoGeneral, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lineas);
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

    private Task<Dictionary<Guid, Ventas.Domain.ProductoRef>> ProductosAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        return db.Productos.Where(p => lista.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
    }

    private static AppError? Validar(Dictionary<Guid, Ventas.Domain.ProductoRef> productos, Guid productoId)
    {
        if (!productos.TryGetValue(productoId, out var producto)) return VentasErrores.ProductoNoEncontrado(productoId);
        return producto.Estado == EstadosProducto.Inactivo ? VentasErrores.ProductoInactivo(producto.Referencia) : null;
    }

    /// <summary>RF-VEN-17: 5 UVT del año de la venta en la zona horaria de la empresa (o del último año cargado).</summary>
    private async Task<decimal?> TopeFacturaElectronicaAsync(Guid tenantId, DateTimeOffset ahora, CancellationToken ct)
    {
        var zona = await db.Empresas.Where(e => e.Id == tenantId).Select(e => e.ZonaHoraria).FirstOrDefaultAsync(ct);
        var anio = FechaEmpresa.Local(ahora, zona).Year;
        var uvt = await db.ValoresUvt.Where(u => u.Anio <= anio).OrderByDescending(u => u.Anio)
            .Select(u => (decimal?)u.Valor).FirstOrDefaultAsync(ct);
        return uvt * Facturacion.UvtFacturaElectronica;
    }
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

        var (numero, tamano) = Exportacion.Pagina(query.Pagina, query.Tamano, query.Exportar);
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
/// dinero en la caja donde se cobró (o, si ya se cerró, en la caja abierta de quien anula). Una
/// venta a crédito con abonos no se anula (RN-10).
/// El número de la venta se conserva (RN-17: sin saltos).
/// </summary>
public sealed class AnularVentaHandler(
    IVentasDbContext db,
    IRegistroCaja caja,
    IRegistroMovimientos kardex,
    IRegistroCreditos creditos,
    IUnidadDeTrabajo unidad,
    IUsuarioActual usuario,
    INotificador notificador,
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
            // Lo ya devuelto no se puede volver a devolver al anular: se siguen registrando devoluciones.
            if (await db.Devoluciones.AnyAsync(d => d.VentaId == ventaId, ct2))
                return Result.Failure<VentaDto>(AppError.Conflict("venta.con_devoluciones",
                    "La venta tiene devoluciones: registre otra devolución por lo que falta en vez de anularla."));

            try { venta.Anular(motivo, usuarioId, clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<VentaDto>(VentasErrores.Datos(ex)); }

            await db.SaveChangesAsync(ct2);

            // RN-10: el crédito se anula con la venta solo si no tiene abonos.
            if (venta.Tipo == TipoVenta.Credito)
            {
                var credito = await creditos.AnularDeVentaAsync(venta.Id, ct2);
                if (!credito.IsSuccess) return Result.Failure<VentaDto>(credito.Error!);
            }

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

            await notificador.NotificarAsync(new Aviso(EventosNotificacion.VentaAnulada, "Venta anulada",
                $"Se anuló la venta {venta.Numero} por {Formato.Pesos(venta.Total)}." + (string.IsNullOrWhiteSpace(motivo) ? "" : $" Motivo: {motivo.Trim()}"))
                { EntidadTipo = "venta", EntidadId = venta.Id }, ct2);
            return Result.Success((await LecturaVentas.VentaAsync(db, venta.Id, verCostos, ct2))!);
        }, ct);
    }
}

/// <summary>RF-VEN-11: registra el número de la factura emitida a mano y marca la venta como facturada.</summary>
public sealed class FacturarVentaHandler(IVentasDbContext db, IUnidadDeTrabajo unidad, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<VentaDto>> HandleAsync(Guid ventaId, string? numeroFactura, bool verCostos, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<VentaDto>(VentasErrores.SinUsuario);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearVentaAsync(ventaId, t);
            var venta = await db.Ventas.FirstOrDefaultAsync(v => v.Id == ventaId, t);
            if (venta is null) return Result.Failure<VentaDto>(VentasErrores.VentaNoEncontrada);

            try { venta.MarcarFacturada(numeroFactura, usuarioId, clock.GetUtcNow()); }
            catch (DomainException ex) { return Result.Failure<VentaDto>(VentasErrores.Datos(ex)); }

            await db.SaveChangesAsync(t);
            return Result.Success((await LecturaVentas.VentaAsync(db, venta.Id, verCostos, t))!);
        }, ct);
    }
}

/// <summary>Textos que la venta deja en el kardex y en la caja para enlazar el documento.</summary>
public static class DocumentosVenta
{
    public const string Venta = "venta";
    public const string Devolucion = "devolucion";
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
                CreditoId = db.Creditos.Where(c => c.VentaId == x.Id).Select(c => (Guid?)c.Id).FirstOrDefault(),
            })
            .FirstAsync(ct);
        var devoluciones = await db.Devoluciones.AsNoTracking().Include(d => d.Detalles)
            .Where(d => d.VentaId == id).OrderByDescending(d => d.Fecha).ToListAsync(ct);

        return new VentaDto(
            v.Id, v.Numero, v.Fecha, v.Tipo, v.Estado, v.SucursalId, nombres.Sucursal ?? "", v.VendedorId, nombres.Vendedor ?? "",
            v.SesionCajaId, nombres.Cliente, v.Subtotal, v.DescuentoTotal, v.Total,
            verCostos ? v.CostoTotal : null, verCostos ? v.Margen : null,
            v.RequiereFacturaElectronica, v.EstadoFacturacion, v.NumeroFacturaExterna, v.FacturadaEn,
            v.MotivoAnulacion, v.AnuladaEn, v.Notas,
            [.. v.Lineas.OrderBy(l => l.Id).Select(l => new VentaLineaDto(
                l.Id, l.ProductoId, l.Referencia, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Descuento, l.Subtotal,
                verCostos ? l.CostoUnitario : null))],
            [.. v.Pagos.OrderBy(p => p.Id).Select(p => new VentaPagoDto(p.MetodoPago, p.Valor, p.Referencia))],
            nombres.CreditoId,
            [.. devoluciones.Select(d => LecturaDevoluciones.Dto(d, v))]);
    }
}
