using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>
/// RF-VEN-07 y RF-CAR-01 a 07, 09, 15 a 24: venta a crédito, aprobación del primer crédito, plan
/// de cuotas con intereses y tope de usura, abonos, gestiones de cobro y cartera.
/// </summary>
public sealed class CarteraTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Hoy en UTC; el primer vencimiento a 30 días queda en el futuro en cualquier zona horaria.</summary>
    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Tasa de usura de prueba (efectiva anual) cargada por el Super Admin.</summary>
    private const decimal Usura = 25.5m;

    private static readonly decimal[] CapitalesEnTres = [33_333.33m, 33_333.33m, 33_333.34m];

    [Fact]
    public async Task VentaACreditoDelDueno_CreaElCreditoYSoloLaCuotaInicialEntraACaja()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "CRE-1", precio: 100_000m, costo: 60_000m, stock: 5);
        await AbrirCajaAsync(client, 0m);

        var venta = await VenderAsync(client, VentaCredito(producto, 1, ClienteNuevo("1.020.304"), cuotaInicial: 20_000m, cuotas: 4));

        Assert.Equal("credito", venta.Tipo);
        Assert.Equal(100_000m, venta.Total);
        Assert.NotNull(venta.CreditoId);
        Assert.Equal(4m, await StockAsync(client, producto));

        // RN-08: la venta cuenta completa, pero a la caja entra solo la cuota inicial.
        var caja = await CajaActualAsync(client);
        Assert.Equal(20_000m, caja.EfectivoEsperado);

        var credito = await CreditoAsync(client, venta.CreditoId!.Value);
        Assert.Equal((100_000m, 20_000m, 80_000m, 0m, "al_dia"), (credito.ValorTotal, credito.CuotaInicial, credito.Saldo, credito.InteresTotal, credito.Estado));
        Assert.Equal(4, credito.Cuotas.Count);
        Assert.All(credito.Cuotas, c => Assert.Equal(20_000m, c.Valor));
        Assert.Equal(Hoy.AddDays(30), credito.Cuotas[0].FechaVencimiento);
        Assert.Equal(Hoy.AddDays(30).AddMonths(3), credito.Cuotas[3].FechaVencimiento);

        // RF-CAR-20: si el Dueño vende él mismo, el cliente queda habilitado sin solicitud.
        var cliente = await client.GetFromJsonAsync<JsonElement>($"/api/v1/clientes/{venta.Cliente!.Id}", Ct);
        Assert.True(cliente.GetProperty("creditoHabilitado").GetBoolean());
        Assert.Equal("1020304", cliente.GetProperty("numeroDocumento").GetString());
    }

    [Fact]
    public async Task PrimerCreditoDelVendedor_EsperaAprobacionYAlAprobarseVende()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var producto = await ProductoConStockAsync(dueno, "SOL-1", precio: 50_000m, costo: 30_000m, stock: 10);
        using var vendedor = await ClienteVendedorAsync(empresa);
        var cajaVendedor = await AbrirCajaAsync(vendedor, 0m);

        // RF-CAR-15: el cliente no tiene crédito habilitado: queda una solicitud y no se toca nada.
        var solicitud = await SolicitarAsync(vendedor, VentaCredito(producto, 2, ClienteNuevo("555"), cuotaInicial: 10_000m));
        Assert.Equal(("pendiente", 100_000m, 10_000m), (solicitud.Estado, solicitud.Total, solicitud.CuotaInicial));
        Assert.Equal(10m, await StockAsync(dueno, producto));
        Assert.Empty((await CajaActualAsync(vendedor)).Movimientos);

        var otra = await vendedor.PostAsJsonAsync("/api/v1/ventas", VentaCredito(producto, 1, ClienteNuevo("555")), Ct);
        var aprobarVendedor = await vendedor.PostAsync($"/api/v1/solicitudes-credito/{solicitud.Id}/aprobar", null, Ct);
        await AssertProblemaAsync(otra, HttpStatusCode.Conflict, "solicitud.pendiente");
        Assert.Equal(HttpStatusCode.Forbidden, aprobarVendedor.StatusCode);

        var pendientes = await dueno.GetFromJsonAsync<PaginaDto<SolicitudCarteraDto>>("/api/v1/solicitudes-credito?estado=pendiente", Ct);
        Assert.Equal(solicitud.Id, Assert.Single(pendientes!.Items).Id);

        // RF-CAR-16: al aprobar se registra la venta a nombre del vendedor y en su caja.
        var aprobada = await dueno.PostAsync($"/api/v1/solicitudes-credito/{solicitud.Id}/aprobar", null, Ct);
        Assert.True(aprobada.StatusCode == HttpStatusCode.Created, await aprobada.Content.ReadAsStringAsync(Ct));
        var venta = (await aprobada.Content.ReadFromJsonAsync<VentaDto>(Ct))!;
        Assert.Equal((cajaVendedor.UsuarioId, cajaVendedor.Id), (venta.VendedorId, venta.SesionCajaId));
        Assert.NotNull(venta.CreditoId);
        Assert.Equal(8m, await StockAsync(dueno, producto));
        Assert.Equal(10_000m, (await CajaActualAsync(vendedor)).EfectivoEsperado);

        var leida = await vendedor.GetFromJsonAsync<SolicitudCarteraDto>($"/api/v1/solicitudes-credito/{solicitud.Id}", Ct);
        Assert.Equal(("aprobada", (Guid?)venta.Id), (leida!.Estado, leida.VentaId));

        // RF-CAR-17: con el cliente habilitado, el vendedor vende a crédito sin pedir permiso.
        var segunda = await VenderAsync(vendedor, VentaCredito(producto, 1, null, clienteId: venta.Cliente!.Id));
        Assert.Equal("credito", segunda.Tipo);
    }

    [Fact]
    public async Task Solicitud_SeRechazaSeCancelaYVence()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var producto = await ProductoConStockAsync(dueno, "SOL-R", precio: 40_000m, costo: 20_000m, stock: 5);
        using var vendedor = await ClienteVendedorAsync(empresa);
        await AbrirCajaAsync(vendedor, 0m);

        var primera = await SolicitarAsync(vendedor, VentaCredito(producto, 1, ClienteNuevo("700")));
        var sinMotivo = await dueno.PostAsJsonAsync($"/api/v1/solicitudes-credito/{primera.Id}/rechazar", new { motivo = "" }, Ct);
        var rechazo = await dueno.PostAsJsonAsync($"/api/v1/solicitudes-credito/{primera.Id}/rechazar", new { motivo = "Sin referencias" }, Ct);
        var aprobarRechazada = await dueno.PostAsync($"/api/v1/solicitudes-credito/{primera.Id}/aprobar", null, Ct);

        await AssertProblemaAsync(sinMotivo, HttpStatusCode.BadRequest, "venta.datos");
        var rechazada = (await rechazo.Content.ReadFromJsonAsync<SolicitudCarteraDto>(Ct))!;
        Assert.Equal(("rechazada", "Sin referencias"), (rechazada.Estado, rechazada.MotivoRechazo));
        await AssertProblemaAsync(aprobarRechazada, HttpStatusCode.Conflict, "solicitud.resuelta");

        var segunda = await SolicitarAsync(vendedor, VentaCredito(producto, 1, ClienteNuevo("700")));
        var cancelada = await vendedor.PostAsync($"/api/v1/solicitudes-credito/{segunda.Id}/cancelar", null, Ct);
        Assert.Equal("cancelada", (await cancelada.Content.ReadFromJsonAsync<SolicitudCarteraDto>(Ct))!.Estado);

        // RF-CAR-20: pasado su plazo, la solicitud vence y ya no se puede aprobar.
        var tercera = await SolicitarAsync(vendedor, VentaCredito(producto, 1, ClienteNuevo("700")));
        await EjecutarAdminAsync($"UPDATE solicitudes_credito SET expira_en = now() - interval '1 hour' WHERE id = '{tercera.Id}'");
        var vencida = await dueno.GetFromJsonAsync<SolicitudCarteraDto>($"/api/v1/solicitudes-credito/{tercera.Id}", Ct);
        var aprobarVencida = await dueno.PostAsync($"/api/v1/solicitudes-credito/{tercera.Id}/aprobar", null, Ct);
        Assert.Equal("vencida", vencida!.Estado);
        await AssertProblemaAsync(aprobarVencida, HttpStatusCode.Conflict, "solicitud.vencida");

        // La vencida no bloquea una solicitud nueva para el mismo cliente.
        var cuarta = await SolicitarAsync(vendedor, VentaCredito(producto, 1, ClienteNuevo("700")));
        Assert.Equal("pendiente", cuarta.Estado);
        Assert.Equal(5m, await StockAsync(dueno, producto));
    }

    [Fact]
    public async Task Abonos_SeAplicanALaCuotaMasAntiguaYEntranALaCaja()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "ABO-1", precio: 90_000m, costo: 50_000m, stock: 2);
        await AbrirCajaAsync(client, 0m);
        var venta = await VenderAsync(client, VentaCredito(producto, 1, ClienteNuevo("800"), cuotas: 3));
        var creditoId = venta.CreditoId!.Value;

        var primero = await AbonarAsync(client, creditoId, new { valor = 45_000m, metodoPago = "nequi", referencia = "NQ-1" });
        Assert.Equal(45_000m, primero.Saldo);
        Assert.Equal(("pagada", "parcial", "pendiente"), (primero.Cuotas[0].Estado, primero.Cuotas[1].Estado, primero.Cuotas[2].Estado));
        Assert.Equal(15_000m, primero.Cuotas[1].Pagado);
        Assert.Equal(("A-000001", 45_000m, "nequi"), (primero.Abonos[0].Numero, primero.Abonos[0].Valor, primero.Abonos[0].MetodoPago));

        // RN-09: un abono no supera el saldo.
        var excede = await client.PostAsJsonAsync($"/api/v1/cartera/creditos/{creditoId}/abonos", new { valor = 50_000m }, Ct);
        await AssertProblemaAsync(excede, HttpStatusCode.Conflict, "abono.excede_saldo");

        var ultimo = await AbonarAsync(client, creditoId, new { valor = 45_000m });
        Assert.Equal((0m, "pagado", "A-000002"), (ultimo.Saldo, ultimo.Estado, ultimo.Abonos[1].Numero));
        Assert.All(ultimo.Cuotas, c => Assert.Equal("pagada", c.Estado));

        var pagado = await client.PostAsJsonAsync($"/api/v1/cartera/creditos/{creditoId}/abonos", new { valor = 1m }, Ct);
        await AssertProblemaAsync(pagado, HttpStatusCode.Conflict, "credito.no_activo");

        // Los abonos entran a la caja de quien los recibe (RF-CAR-07).
        var caja = await CajaActualAsync(client);
        Assert.Equal(45_000m, caja.EfectivoEsperado);
        Assert.Equal(45_000m, caja.PorMetodo.Single(m => m.MetodoPago == "nequi").Neto);
        Assert.Equal(90_000m, caja.PorTipo.Single(t => t.Tipo == "abono").Total);
    }

    [Fact]
    public async Task AbonoSinCajaAbierta_NoSeRegistra()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var producto = await ProductoConStockAsync(dueno, "ABO-SC", precio: 10_000m, costo: 5_000m, stock: 1);
        await AbrirCajaAsync(dueno, 0m);
        var venta = await VenderAsync(dueno, VentaCredito(producto, 1, ClienteNuevo("801"), cuotas: 1));
        using var vendedor = await ClienteVendedorAsync(empresa);

        var response = await vendedor.PostAsJsonAsync($"/api/v1/cartera/creditos/{venta.CreditoId}/abonos", new { valor = 1_000m }, Ct);

        await AssertProblemaAsync(response, HttpStatusCode.Conflict, "caja.sin_sesion");
    }

    [Fact]
    public async Task AnularVentaACredito_SinAbonosSiConAbonosNo()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "ANU-C", precio: 60_000m, costo: 30_000m, stock: 4);
        await AbrirCajaAsync(client, 0m);

        var sinAbonos = await VenderAsync(client, VentaCredito(producto, 1, ClienteNuevo("900"), cuotaInicial: 10_000m));
        var anulada = await client.PostAsJsonAsync($"/api/v1/ventas/{sinAbonos.Id}/anular", new { motivo = "Se arrepintió" }, Ct);
        Assert.Equal(HttpStatusCode.OK, anulada.StatusCode);
        Assert.Equal("anulado", (await CreditoAsync(client, sinAbonos.CreditoId!.Value)).Estado);
        Assert.Equal(4m, await StockAsync(client, producto));
        Assert.Equal(0m, (await CajaActualAsync(client)).EfectivoEsperado); // la cuota inicial se devolvió

        // RN-10: con abonos no se anula (se registra una devolución).
        var conAbonos = await VenderAsync(client, VentaCredito(producto, 1, ClienteNuevo("900")));
        await AbonarAsync(client, conAbonos.CreditoId!.Value, new { valor = 5_000m });
        var rechazada = await client.PostAsJsonAsync($"/api/v1/ventas/{conAbonos.Id}/anular", new { motivo = "Error" }, Ct);

        await AssertProblemaAsync(rechazada, HttpStatusCode.Conflict, "credito.con_abonos");
        Assert.Equal(3m, await StockAsync(client, producto));
        Assert.Equal("al_dia", (await CreditoAsync(client, conAbonos.CreditoId!.Value)).Estado);
    }

    [Fact]
    public async Task Mora_ApareceEnCarteraYBloqueaElCreditoNuevoDelVendedor()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var producto = await ProductoConStockAsync(dueno, "MOR-1", precio: 30_000m, costo: 10_000m, stock: 10);
        await AbrirCajaAsync(dueno, 0m);
        var venta = await VenderAsync(dueno, VentaCredito(producto, 1, ClienteNuevo("1000"), cuotas: 2));
        var creditoId = venta.CreditoId!.Value;

        // La primera cuota venció hace 40 días.
        await EjecutarAdminAsync(
            $"UPDATE credito_cuotas SET fecha_vencimiento = '{Hoy.AddDays(-40):yyyy-MM-dd}' WHERE credito_id = '{creditoId}' AND numero = 1");

        var vencidos = await dueno.GetFromJsonAsync<PaginaDto<CreditoResumenCarteraDto>>("/api/v1/cartera/creditos?estado=vencido", Ct);
        var fila = Assert.Single(vencidos!.Items);
        Assert.Equal((creditoId, "vencido"), (fila.Id, fila.Estado));
        Assert.InRange(fila.DiasMora, 39, 41);
        Assert.Single((await dueno.GetFromJsonAsync<PaginaDto<CreditoResumenCarteraDto>>("/api/v1/cartera/creditos?moraMinima=31", Ct))!.Items);
        Assert.Empty((await dueno.GetFromJsonAsync<PaginaDto<CreditoResumenCarteraDto>>("/api/v1/cartera/creditos?moraMaxima=30", Ct))!.Items);
        Assert.Empty((await dueno.GetFromJsonAsync<PaginaDto<CreditoResumenCarteraDto>>("/api/v1/cartera/creditos?estado=al_dia", Ct))!.Items);

        var credito = await CreditoAsync(dueno, creditoId);
        Assert.Equal(("vencido", "vencida"), (credito.Estado, credito.Cuotas[0].Estado));

        // RF-CAR-18: el vendedor no le da otro crédito a un cliente en mora; el Dueño sí puede.
        using var vendedor = await ClienteVendedorAsync(empresa);
        await AbrirCajaAsync(vendedor, 0m);
        var bloqueada = await vendedor.PostAsJsonAsync("/api/v1/ventas", VentaCredito(producto, 1, null, clienteId: venta.Cliente!.Id), Ct);
        await AssertProblemaAsync(bloqueada, HttpStatusCode.Conflict, "credito.cliente_en_mora");
        await VenderAsync(dueno, VentaCredito(producto, 1, null, clienteId: venta.Cliente!.Id));

        // RF-CAR-09: gestión de cobro con promesa de pago.
        var sinFecha = await vendedor.PostAsJsonAsync($"/api/v1/cartera/creditos/{creditoId}/gestiones",
            new { canal = "llamada", resultado = "promesa_pago", valorPromesa = 15_000m }, Ct);
        var promesa = await vendedor.PostAsJsonAsync($"/api/v1/cartera/creditos/{creditoId}/gestiones",
            new { canal = "llamada", resultado = "promesa_pago", fechaPromesaPago = Hoy.AddDays(3), valorPromesa = 15_000m, nota = "Paga el viernes" }, Ct);
        await AssertProblemaAsync(sinFecha, HttpStatusCode.BadRequest, "credito.datos");
        Assert.Equal(HttpStatusCode.OK, promesa.StatusCode);

        // RF-CAR-06: ficha del cliente.
        var ficha = await vendedor.SeccionAsync<FichaCarteraDto>($"/api/v1/clientes/{venta.Cliente!.Id}/ficha", "cartera", Ct);
        Assert.Equal((60_000m, 2), (ficha!.SaldoTotal, ficha.CreditosActivos));
        var gestion = Assert.Single(ficha.Creditos.Single(c => c.Id == creditoId).Gestiones);
        Assert.Equal(("llamada", "promesa_pago", (DateOnly?)Hoy.AddDays(3), (decimal?)15_000m),
            (gestion.Canal, gestion.Resultado, gestion.FechaPromesaPago, gestion.ValorPromesa));
    }

    [Fact]
    public async Task CupoYHabilitacion_LosManejaElDueno()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var producto = await ProductoConStockAsync(dueno, "CUP-1", precio: 70_000m, costo: 30_000m, stock: 5);
        var creado = await dueno.PostAsJsonAsync("/api/v1/clientes", ClienteNuevo("1100"), Ct);
        var clienteId = (await creado.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        using var vendedor = await ClienteVendedorAsync(empresa);
        var sinPermiso = await vendedor.PutAsJsonAsync($"/api/v1/clientes/{clienteId}/credito", new { creditoHabilitado = true }, Ct);
        var config = await dueno.PutAsJsonAsync($"/api/v1/clientes/{clienteId}/credito", new { creditoHabilitado = true, cupoCredito = 50_000m }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.StatusCode);
        Assert.Equal(HttpStatusCode.OK, config.StatusCode);

        // RF-CAR-17 / 04: habilitado, vende sin solicitud, pero sin pasar el cupo.
        await AbrirCajaAsync(vendedor, 0m);
        var excede = await vendedor.PostAsJsonAsync("/api/v1/ventas", VentaCredito(producto, 1, null, clienteId: clienteId, cuotaInicial: 10_000m), Ct);
        await AssertProblemaAsync(excede, HttpStatusCode.Conflict, "credito.cupo_excedido");
        var dentro = await VenderAsync(vendedor, VentaCredito(producto, 1, null, clienteId: clienteId, cuotaInicial: 30_000m));
        Assert.NotNull(dentro.CreditoId);

        var ficha = await dueno.SeccionAsync<FichaCarteraDto>($"/api/v1/clientes/{clienteId}/ficha", "cartera", Ct);
        Assert.Equal((40_000m, (decimal?)10_000m), (ficha!.SaldoTotal, ficha.CupoDisponible));
    }

    [Fact]
    public async Task VentaACredito_ValidaClienteAutorizacionYPlan()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "VAL-1", precio: 20_000m, costo: 10_000m, stock: 5);
        await AbrirCajaAsync(client, 0m);

        var sinCliente = await client.PostAsJsonAsync("/api/v1/ventas", VentaCredito(producto, 1, null), Ct);
        var sinAutorizacion = await client.PostAsJsonAsync("/api/v1/ventas", VentaCredito(producto, 1,
            new { tipoDocumento = "cc", numeroDocumento = "1200", nombre = "Sin autorización", autorizaDatos = false }), Ct);
        var sinPlan = await client.PostAsJsonAsync("/api/v1/ventas", new
        {
            tipo = "credito",
            cliente = ClienteNuevo("1201"),
            lineas = new[] { new { productoId = producto, cantidad = 1 } },
        }, Ct);
        var inicialTotal = await client.PostAsJsonAsync("/api/v1/ventas", VentaCredito(producto, 1, ClienteNuevo("1202"), cuotaInicial: 20_000m), Ct);
        var fechaPasada = await client.PostAsJsonAsync("/api/v1/ventas", new
        {
            tipo = "credito",
            cliente = ClienteNuevo("1203"),
            lineas = new[] { new { productoId = producto, cantidad = 1 } },
            credito = new { numeroCuotas = 2, frecuencia = "mensual", fechaPrimerVencimiento = Hoy.AddDays(-2) },
        }, Ct);

        await AssertProblemaAsync(sinCliente, HttpStatusCode.BadRequest, "venta.credito_sin_cliente");
        await AssertProblemaAsync(sinAutorizacion, HttpStatusCode.BadRequest, "credito.sin_autorizacion_datos");
        await AssertProblemaAsync(sinPlan, HttpStatusCode.BadRequest, "venta.credito_sin_plan");
        await AssertProblemaAsync(inicialTotal, HttpStatusCode.BadRequest, "venta.datos");
        await AssertProblemaAsync(fechaPasada, HttpStatusCode.BadRequest, "credito.datos");
        Assert.Equal(5m, await StockAsync(client, producto));
        Assert.Empty((await CajaActualAsync(client)).Movimientos);
    }

    [Fact]
    public async Task Intereses_RespetanLaUsuraYSeCongelanEnElCredito()
    {
        await AsegurarUsuraAsync();
        using var client = await ClienteDuenoAsync();

        // RF-CAR-22: 3 % mensual = 42,576 % efectivo anual, por encima de la usura.
        var alta = await client.PutAsJsonAsync("/api/v1/cartera/politica", Politica("simple_sobre_saldo", 3m), Ct);
        await AssertProblemaAsync(alta, HttpStatusCode.Conflict, "credito.usura");

        var guardada = await client.PutAsJsonAsync("/api/v1/cartera/politica", Politica("simple_sobre_saldo", 1.5m), Ct);
        var politica = await guardada.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(HttpStatusCode.OK, guardada.StatusCode);
        Assert.Equal(19.562m, politica.GetProperty("tasaEfectivaAnualPct").GetDecimal());
        Assert.Equal(Usura, politica.GetProperty("tasaUsuraVigentePct").GetDecimal());

        // RF-CAR-24: el plan muestra capital e interés por cuota.
        var plan = await SimularAsync(client, 300_000m, 3);
        Assert.Equal(300_000m, plan.Cuotas.Sum(c => c.Capital));
        Assert.Equal(plan.InteresTotal, plan.Cuotas.Sum(c => c.Interes));
        Assert.True(plan.InteresTotal > 0);
        Assert.True(plan.Cuotas[0].Interes > plan.Cuotas[2].Interes); // el interés baja con el saldo
        Assert.InRange(plan.TasaEfectivaAnualPct, 1m, Usura);

        var producto = await ProductoConStockAsync(client, "INT-1", precio: 300_000m, costo: 200_000m, stock: 2);
        await AbrirCajaAsync(client, 0m);
        var venta = await VenderAsync(client, VentaCredito(producto, 1, ClienteNuevo("1300"), cuotas: 3));

        // RN-20: cambiar la política después no altera el crédito.
        var sinInteres = await client.PutAsJsonAsync("/api/v1/cartera/politica", Politica("ninguno", 0m), Ct);
        Assert.Equal(HttpStatusCode.OK, sinInteres.StatusCode);
        var credito = await CreditoAsync(client, venta.CreditoId!.Value);
        Assert.Equal(("simple_sobre_saldo", plan.InteresTotal), (credito.TipoInteres, credito.InteresTotal));
        Assert.Equal(300_000m + plan.InteresTotal, credito.Saldo);
        Assert.Equal(0m, (await SimularAsync(client, 300_000m, 3)).InteresTotal);

        // Interés fijo sobre el total: tasa × capital × meses, repartido por igual.
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/cartera/politica", Politica("fijo_sobre_total", 1m), Ct)).StatusCode);
        var fijo = await SimularAsync(client, 100_000m, 2);
        var meses = (fijo.Cuotas[1].FechaVencimiento.DayNumber - fijo.FechaInicio.DayNumber) / 30m;
        Assert.Equal(decimal.Round(100_000m * 0.01m * meses, 2, MidpointRounding.AwayFromZero), fijo.InteresTotal);
    }

    [Fact]
    public async Task Simulacion_SinInteresReparteElCapital()
    {
        using var client = await ClienteDuenoAsync();

        var plan = await SimularAsync(client, 100_000m, 3);
        var unica = await client.PostAsJsonAsync("/api/v1/cartera/simulacion",
            new { capital = 10_000m, numeroCuotas = 2, frecuencia = "unica", fechaPrimerVencimiento = Hoy.AddDays(10) }, Ct);

        Assert.Equal(CapitalesEnTres, plan.Cuotas.Select(c => c.Capital));
        Assert.Equal((0m, 0m, 100_000m), (plan.InteresTotal, plan.TasaEfectivaAnualPct, plan.Total));
        await AssertProblemaAsync(unica, HttpStatusCode.BadRequest, "credito.datos");
    }

    [Fact]
    public async Task Usura_LaRegistraElSuperAdminSinCruzarPeriodos()
    {
        await AsegurarUsuraAsync();
        var sa = await fixture.LoginAsync(ApiFixture.SuperAdminEmail, ApiFixture.SuperAdminPassword, Ct);
        using var admin = fixture.CrearCliente(sa.AccessToken);
        using var dueno = await ClienteDuenoAsync();
        var (desde, hasta) = PeriodoUsura();

        var cruzada = await admin.PutAsJsonAsync($"/api/v1/admin/tasas-usura/{desde.AddDays(5):yyyy-MM-dd}",
            new { vigenciaHasta = hasta.AddDays(10), tasaEfectivaAnualPct = 20m }, Ct);
        var invalida = await admin.PutAsJsonAsync("/api/v1/admin/tasas-usura/2001-01-01",
            new { vigenciaHasta = "2000-12-01", tasaEfectivaAnualPct = 20m }, Ct);
        var deDueno = await dueno.GetAsync("/api/v1/admin/tasas-usura", Ct);
        var tasas = await admin.GetFromJsonAsync<List<JsonElement>>("/api/v1/admin/tasas-usura", Ct);

        await AssertProblemaAsync(cruzada, HttpStatusCode.Conflict, "usura.solapada");
        await AssertProblemaAsync(invalida, HttpStatusCode.BadRequest, "usura.datos");
        Assert.Equal(HttpStatusCode.Forbidden, deDueno.StatusCode);
        var vigente = tasas!.Single(t => t.GetProperty("vigenciaDesde").GetString() == $"{desde:yyyy-MM-dd}");
        Assert.Equal(Usura, vigente.GetProperty("tasaEfectivaAnualPct").GetDecimal());
        Assert.Equal(1.911m, vigente.GetProperty("tasaMensualEquivalentePct").GetDecimal());
    }

    [Fact]
    public async Task Rls_AislaLaCarteraYProtegeLaBitacora()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        Guid creditoA = Guid.Empty;
        foreach (var empresa in new[] { a, b })
        {
            using var client = await ClienteDuenoAsync(empresa);
            var producto = await ProductoConStockAsync(client, "RLS-C", precio: 10_000m, costo: 1_000m, stock: 2);
            await AbrirCajaAsync(client, 0m);
            var venta = await VenderAsync(client, VentaCredito(producto, 1, ClienteNuevo("1400")));
            if (empresa == a) creditoA = venta.CreditoId!.Value;
        }

        using (var clienteB = await ClienteDuenoAsync(b))
        {
            var ajeno = await clienteB.GetAsync($"/api/v1/cartera/creditos/{creditoA}", Ct);
            Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        }

        await using var db = fixture.CrearCarteraDbContextApp(new TenantContextSistema(a.TenantId));
        var creditos = await db.Creditos.IgnoreQueryFilters().ToListAsync(Ct);
        Assert.All(creditos, c => Assert.Equal(a.TenantId, c.TenantId));

        // La cartera no se borra y la bitácora de cobro no se edita.
        foreach (var sql in new[] { "DELETE FROM creditos", "DELETE FROM abonos", "UPDATE gestiones_cobro SET nota = 'x'" })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, Ct));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
    }

    // ---------- Ayudas ----------

    internal static object ClienteNuevo(string documento) => new
    {
        tipoDocumento = "cc",
        numeroDocumento = documento,
        nombre = $"Cliente {documento}",
        telefono = "3001234567",
        autorizaDatos = true,
    };

    internal static object VentaCredito(
        Guid productoId, decimal cantidad, object? cliente, Guid? clienteId = null, decimal cuotaInicial = 0, int cuotas = 3) => new
    {
        tipo = "credito",
        clienteId,
        cliente,
        lineas = new[] { new { productoId, cantidad } },
        pagos = cuotaInicial > 0 ? new[] { new { metodoPago = "efectivo", valor = cuotaInicial } } : [],
        credito = new { numeroCuotas = cuotas, frecuencia = "mensual", fechaPrimerVencimiento = Hoy.AddDays(30) },
    };

    private static object Politica(string tipoInteres, decimal tasa) => new
    {
        requiereAprobacionPrimerCredito = true,
        bloquearSiMora = true,
        horasValidezSolicitud = 24,
        tipoInteres,
        tasaInteresMensualPct = tasa,
        recargoMoraTipo = "ninguno",
        recargoMoraValor = 0m,
        recargoMoraPeriodicidad = "unico",
        diasGracia = 0,
        recordatorioWhatsappActivo = false,
        diasRecordatorioPrevio = 2,
        recordarDiaVencimiento = true,
        recordarMoraCadaDias = 7,
    };

    /// <summary>Periodo fijo que cubre hoy (desde el primer día del mes anterior, un año).</summary>
    private static (DateOnly Desde, DateOnly Hasta) PeriodoUsura()
    {
        var desde = new DateOnly(Hoy.Year, Hoy.Month, 1).AddMonths(-1);
        return (desde, desde.AddDays(366));
    }

    private async Task AsegurarUsuraAsync()
    {
        var sa = await fixture.LoginAsync(ApiFixture.SuperAdminEmail, ApiFixture.SuperAdminPassword, Ct);
        using var admin = fixture.CrearCliente(sa.AccessToken);
        var (desde, hasta) = PeriodoUsura();
        var response = await admin.PutAsJsonAsync($"/api/v1/admin/tasas-usura/{desde:yyyy-MM-dd}",
            new { vigenciaHasta = hasta, tasaEfectivaAnualPct = Usura, fuente = "Prueba" }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task EjecutarAdminAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(sql, conn);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private async Task<HttpClient> ClienteVendedorAsync(EmpresaPrueba empresa)
    {
        var email = await fixture.CrearVendedorAsync(empresa, Ct);
        var tokens = await fixture.LoginAsync(email, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private static async Task<Guid> ProductoConStockAsync(HttpClient client, string referencia, decimal precio, decimal costo, decimal stock)
    {
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia, nombre = $"Producto {referencia}", precioVenta = precio, costo });
        var ajuste = await client.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = producto.Id, cantidadFinal = stock, motivo = "Conteo inicial" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ajuste.StatusCode);
        return producto.Id;
    }

    private static async Task<decimal> StockAsync(HttpClient client, Guid productoId) =>
        (await client.SeccionAsync<ExistenciasProductoDto>($"/api/v1/productos/{productoId}/ficha", "existencias", Ct))!.Total;

    private static async Task<SesionCajaDto> AbrirCajaAsync(HttpClient client, decimal monto)
    {
        var response = await client.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = monto }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SesionCajaDto>(Ct))!;
    }

    private static async Task<SesionCajaDto> CajaActualAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<SesionCajaDto>("/api/v1/caja/sesiones/actual", Ct))!;

    private static async Task<VentaDto> VenderAsync(HttpClient client, object venta)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", venta, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<VentaDto>(Ct))!;
    }

    private static async Task<SolicitudCarteraDto> SolicitarAsync(HttpClient client, object venta)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", venta, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<SolicitudCarteraDto>(Ct))!;
    }

    private static async Task<CreditoCarteraDto> CreditoAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<CreditoCarteraDto>($"/api/v1/cartera/creditos/{id}", Ct))!;

    private static async Task<CreditoCarteraDto> AbonarAsync(HttpClient client, Guid creditoId, object abono)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/cartera/creditos/{creditoId}/abonos", abono, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<CreditoCarteraDto>(Ct))!;
    }

    private static async Task<PlanCarteraDto> SimularAsync(HttpClient client, decimal capital, int cuotas)
    {
        var response = await client.PostAsJsonAsync("/api/v1/cartera/simulacion",
            new { capital, numeroCuotas = cuotas, frecuencia = "mensual", fechaPrimerVencimiento = Hoy.AddDays(30) }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PlanCarteraDto>(Ct))!;
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == estado, $"{response.StatusCode}: {cuerpo}");
        Assert.Equal(codigo, JsonDocument.Parse(cuerpo).RootElement.GetProperty("code").GetString());
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record CuotaCarteraDto(int Numero, DateOnly FechaVencimiento, decimal Capital, decimal Interes, decimal Valor, decimal Pagado, decimal Pendiente, string Estado);

public sealed record AbonoCarteraDto(string Numero, decimal Valor, string MetodoPago);

public sealed record GestionCarteraDto(string Canal, string Resultado, DateOnly? FechaPromesaPago, decimal? ValorPromesa);

public sealed record CreditoCarteraDto(
    Guid Id, Guid VentaId, decimal ValorTotal, decimal CuotaInicial, decimal InteresTotal, decimal Saldo, string TipoInteres,
    string Estado, int DiasMora, List<CuotaCarteraDto> Cuotas, List<AbonoCarteraDto> Abonos, List<GestionCarteraDto> Gestiones);

public sealed record CreditoResumenCarteraDto(Guid Id, string Estado, int DiasMora, decimal Saldo);

public sealed record FichaCarteraDto(decimal SaldoTotal, int CreditosActivos, decimal? CupoDisponible, List<CreditoCarteraDto> Creditos);

public sealed record SolicitudCarteraDto(
    Guid Id, string Estado, decimal Total, decimal CuotaInicial, Guid SolicitadoPor, Guid? VentaId, string? MotivoRechazo);

public sealed record CuotaPlanCarteraDto(int Numero, DateOnly FechaVencimiento, decimal Capital, decimal Interes, decimal Valor);

public sealed record PlanCarteraDto(
    decimal Capital, decimal InteresTotal, decimal Total, decimal TasaEfectivaAnualPct, decimal? TasaUsuraPct, DateOnly FechaInicio,
    List<CuotaPlanCarteraDto> Cuotas);
