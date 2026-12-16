using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;

namespace Inventario.IntegrationTests;

/// <summary>RF-FIN-01, 02, 03 y 06, RN-08 y RN-15: panel del Dueño y flujo de caja.</summary>
public sealed class FinanzasTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Tres días alrededor de hoy: cubre la fecha local de la empresa en cualquier zona horaria.</summary>
    private static string Rango => $"desde={Hoy.AddDays(-1):yyyy-MM-dd}&hasta={Hoy.AddDays(1):yyyy-MM-dd}";

    [Fact]
    public async Task Panel_SeparaVentaDeFlujoYCuadraConLoRegistrado()
    {
        using var client = await ClienteDuenoAsync();
        await EscenarioAsync(client);

        var panel = await PanelAsync(client, Rango);
        var r = panel.Actual;

        // RN-08: la venta a crédito cuenta completa como venta y margen del día.
        Assert.Equal((2, 200_000m, 150_000m, 350_000m), (r.NumeroVentas, r.VentasContado, r.VentasCredito, r.TotalVentas));
        Assert.Equal((180_000m, 170_000m, 48.57m), (r.CostoVentas, r.MargenBruto, r.MargenPct));
        // RN-15: utilidad = margen − gastos (de la caja y por fuera).
        Assert.Equal((50_000m, 120_000m, 20_000m, 1), (r.Gastos, r.Utilidad, r.AbonosRecibidos, r.VentasAnuladas));
        // Flujo: solo el dinero. Entra lo cobrado (contado, cuota inicial, abono); sale la devolución y los gastos.
        Assert.Equal((300_000m, 100_000m, 200_000m), (r.Entradas, r.Salidas, r.FlujoEfectivoNeto));

        // RF-FIN-02: por método de pago, vendedor, productos y categoría de gasto.
        var efectivo = panel.PorMetodoPago.Single(m => m.MetodoPago == "efectivo");
        Assert.Equal((230_000m, 50_000m, 10_000m, 170_000m), (efectivo.Cobrado, efectivo.Devuelto, efectivo.Pagado, efectivo.Neto));
        var transferencia = panel.PorMetodoPago.Single(m => m.MetodoPago == "transferencia");
        Assert.Equal((20_000m, 40_000m), (transferencia.Cobrado, transferencia.Pagado));
        var vendedor = Assert.Single(panel.PorVendedor);
        Assert.Equal((2, 350_000m, 170_000m), (vendedor.NumeroVentas, vendedor.TotalVentas, vendedor.MargenBruto));
        Assert.Equal(["FIN-A", "FIN-B"], panel.TopPorVentas.Select(p => p.Referencia)); // 200.000 vs 150.000
        Assert.Equal(["FIN-B", "FIN-A"], panel.TopPorMargen.Select(p => p.Referencia)); // 90.000 vs 80.000
        Assert.Equal([("Arriendo", 40_000m), ("Transporte", 10_000m)], panel.GastosPorCategoria.Select(g => (g.Categoria, g.Total)));

        // La suma día por día es el total del periodo.
        Assert.Equal(r.TotalVentas, panel.PorDia.Sum(d => d.TotalVentas));
        Assert.Equal(r.FlujoEfectivoNeto, panel.PorDia.Sum(d => d.FlujoEfectivoNeto));

        // RF-FIN-03: el periodo anterior (mismos tres días antes) está vacío; sin base no hay porcentaje.
        Assert.Equal(0m, panel.Anterior.TotalVentas);
        Assert.Equal(Hoy.AddDays(-4), panel.Anterior.Desde);
        Assert.Null(panel.Variacion.TotalVentas);
    }

    [Fact]
    public async Task FlujoDeCaja_SeExportaAExcelConCadaMovimiento()
    {
        using var client = await ClienteDuenoAsync();
        await EscenarioAsync(client);

        var response = await client.GetAsync($"/api/v1/finanzas/flujo-caja/excel?{Rango}", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var libro = new XLWorkbook(await response.Content.ReadAsStreamAsync(Ct));
        Assert.Equal(["Resumen", "Por día", "Movimientos"], libro.Worksheets.Select(h => h.Name));
        var resumen = libro.Worksheet("Resumen");
        var flujo = resumen.RowsUsed().Single(f => f.Cell(1).GetString() == "Flujo de efectivo neto");
        Assert.Equal(200_000d, flujo.Cell(2).GetDouble());

        // 7 movimientos de caja (cobros, cuota inicial, abono, devolución, gasto) + 1 gasto por fuera.
        var movimientos = libro.Worksheet("Movimientos").RowsUsed().Skip(1).ToList();
        Assert.Equal(8, movimientos.Count);
        Assert.Equal(300_000d, movimientos.Sum(f => f.Cell(5).IsEmpty() ? 0 : f.Cell(5).GetDouble()));
        Assert.Equal(100_000d, movimientos.Sum(f => f.Cell(6).IsEmpty() ? 0 : f.Cell(6).GetDouble()));
        Assert.Contains(movimientos, f => f.Cell(2).GetString().StartsWith("Gasto por fuera de caja (Arriendo)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Periodos_SemanaYMesYPermisos()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var client = await ClienteDuenoAsync(empresa);

        // Semana de lunes a domingo; la anterior son los siete días previos.
        var semana = await PanelAsync(client, "periodo=semana&fecha=2026-12-16"); // miércoles
        Assert.Equal((new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 20)), (semana.Actual.Desde, semana.Actual.Hasta));
        Assert.Equal((new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 13)), (semana.Anterior.Desde, semana.Anterior.Hasta));
        Assert.Equal(7, semana.PorDia.Count);

        // Mes calendario; el anterior es el mes anterior completo (marzo tiene 31 días, febrero 28).
        var mes = await PanelAsync(client, "periodo=mes&fecha=2027-03-10");
        Assert.Equal((new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 31)), (mes.Actual.Desde, mes.Actual.Hasta));
        Assert.Equal((new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)), (mes.Anterior.Desde, mes.Anterior.Hasta));

        var invertido = await client.GetAsync("/api/v1/finanzas/panel?desde=2027-01-10&hasta=2027-01-01", Ct);
        var periodoMalo = await client.GetAsync("/api/v1/finanzas/panel?periodo=trimestre", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invertido.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, periodoMalo.StatusCode);

        // Solo el Dueño (finanzas.ver) ve el panel; otra empresa no ve estas ventas.
        var email = await fixture.CrearVendedorAsync(empresa, Ct);
        using var vendedor = fixture.CrearCliente((await fixture.LoginAsync(email, empresa.DuenoPassword, Ct)).AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/finanzas/panel", Ct)).StatusCode);

        await EscenarioAsync(client);
        using var otra = await ClienteDuenoAsync();
        Assert.Equal(0, (await PanelAsync(otra, Rango)).Actual.NumeroVentas);
    }

    // ---------- Ayudas ----------

    /// <summary>
    /// Hoy, con el Dueño y su caja: venta de contado A×2 = 200.000 (150.000 efectivo + 50.000 Nequi);
    /// venta de contado B = 50.000 anulada; venta a crédito B×3 = 150.000 con cuota inicial de 30.000
    /// en efectivo y abono de 20.000 por transferencia; gasto de 10.000 en efectivo desde la caja y
    /// arriendo de 40.000 por transferencia (por fuera). Costos: A 60.000 y B 20.000.
    /// </summary>
    private static async Task EscenarioAsync(HttpClient client)
    {
        var a = await ProductoAsync(client, "FIN-A", 100_000m, 60_000m);
        var b = await ProductoAsync(client, "FIN-B", 50_000m, 20_000m);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).StatusCode);

        await VenderAsync(client, new
        {
            lineas = new[] { new { productoId = a, cantidad = 2m } },
            pagos = new object[] { new { metodoPago = "efectivo", valor = 150_000m }, new { metodoPago = "nequi", valor = 50_000m } },
        });
        var anulada = await VenderAsync(client, new
        {
            lineas = new[] { new { productoId = b, cantidad = 1m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 50_000m } },
        });
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/ventas/{anulada.GetProperty("id").GetGuid()}/anular",
            new { motivo = "Error de digitación" }, Ct)).StatusCode);

        var credito = await VenderAsync(client, new
        {
            tipo = "credito",
            cliente = new { tipoDocumento = "cc", numeroDocumento = "777", nombre = "Cliente Finanzas", autorizaDatos = true },
            lineas = new[] { new { productoId = b, cantidad = 3m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 30_000m } },
            credito = new { numeroCuotas = 2, frecuencia = "mensual", fechaPrimerVencimiento = Hoy.AddDays(30) },
        });
        var abono = await client.PostAsJsonAsync($"/api/v1/cartera/creditos/{credito.GetProperty("creditoId").GetGuid()}/abonos",
            new { valor = 20_000m, metodoPago = "transferencia" }, Ct);
        Assert.Equal(HttpStatusCode.OK, abono.StatusCode);

        var categorias = await client.GetFromJsonAsync<List<JsonElement>>("/api/v1/gastos/categorias", Ct);
        Guid Categoria(string nombre) => categorias!.Single(c => c.GetProperty("nombre").GetString() == nombre).GetProperty("id").GetGuid();
        foreach (var gasto in new object[]
        {
            new { categoriaGastoId = Categoria("Transporte"), descripcion = "Domicilio", valor = 10_000m, metodoPago = "efectivo" },
            new { categoriaGastoId = Categoria("Arriendo"), descripcion = "Arriendo", valor = 40_000m, metodoPago = "transferencia" },
        })
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/gastos", gasto, Ct)).StatusCode);
    }

    private static async Task<Guid> ProductoAsync(HttpClient client, string referencia, decimal precio, decimal costo)
    {
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia, nombre = $"Producto {referencia}", precioVenta = precio, costo });
        var ajuste = await client.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = producto.Id, cantidadFinal = 10m, motivo = "Inicial" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ajuste.StatusCode);
        return producto.Id;
    }

    private static async Task<JsonElement> VenderAsync(HttpClient client, object venta)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", venta, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<PanelFinanzasTestDto> PanelAsync(HttpClient client, string filtros)
    {
        var response = await client.GetAsync($"/api/v1/finanzas/panel?{filtros}", Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PanelFinanzasTestDto>(Ct))!;
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record ResumenFinancieroTestDto(
    DateOnly Desde, DateOnly Hasta, int NumeroVentas, decimal VentasContado, decimal VentasCredito, decimal TotalVentas,
    decimal CostoVentas, decimal MargenBruto, decimal MargenPct, decimal Gastos, decimal Utilidad, decimal AbonosRecibidos,
    decimal Entradas, decimal Salidas, decimal FlujoEfectivoNeto, int VentasAnuladas);

public sealed record VariacionTestDto(decimal? TotalVentas);

public sealed record DiaFinancieroTestDto(DateOnly Fecha, decimal TotalVentas, decimal FlujoEfectivoNeto);

public sealed record MetodoPagoTestDto(string MetodoPago, decimal Cobrado, decimal Devuelto, decimal Pagado, decimal Neto);

public sealed record VendedorTestDto(int NumeroVentas, decimal TotalVentas, decimal MargenBruto);

public sealed record ProductoTopTestDto(string Referencia, decimal TotalVentas, decimal MargenBruto);

public sealed record GastoCategoriaTestDto(string Categoria, decimal Total);

public sealed record PanelFinanzasTestDto(
    ResumenFinancieroTestDto Actual, ResumenFinancieroTestDto Anterior, VariacionTestDto Variacion, List<DiaFinancieroTestDto> PorDia,
    List<MetodoPagoTestDto> PorMetodoPago, List<VendedorTestDto> PorVendedor, List<ProductoTopTestDto> TopPorVentas,
    List<ProductoTopTestDto> TopPorMargen, List<GastoCategoriaTestDto> GastosPorCategoria);
