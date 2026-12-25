using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Inventario.IntegrationTests;

/// <summary>RF-VEN-13: devoluciones parciales o totales, con o sin reingreso al stock, en contado y a crédito.</summary>
public sealed class DevolucionesTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly HoyBogota => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).DateTime);

    [Fact]
    public async Task Contado_DevolucionParcialYTotalReembolsaPorLaCajaYAjustaElStock()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        using var vendedor = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword);
        var producto = await ProductoAsync(dueno, "DV-1", 10_000m, 10);
        await AbrirCajaAsync(dueno, 50_000m);
        var venta = await VenderAsync(dueno, new
        {
            lineas = new[] { new { productoId = producto, cantidad = 3m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 30_000m } },
        });
        var linea = venta.GetProperty("lineas")[0].GetProperty("id").GetGuid();
        var ventaId = venta.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.PostAsJsonAsync($"/api/v1/ventas/{ventaId}/devoluciones",
            new { motivo = "x", lineas = new[] { new { lineaId = linea, cantidad = 1m } } }, Ct)).StatusCode);

        // Una unidad que vuelve al stock: se reembolsa en efectivo.
        var primera = await DevolverAsync(dueno, ventaId, new { motivo = "No le sirvió", reintegraStock = true, lineas = new[] { new { lineaId = linea, cantidad = 1m } } });
        Assert.Equal((10_000m, 0m, 10_000m, "efectivo"), (primera.Total, primera.AplicadoCredito, primera.Reembolsado, primera.MetodoReembolso));
        Assert.StartsWith("D-", primera.Numero, StringComparison.Ordinal);
        Assert.Equal(8m, await StockAsync(dueno, producto));

        // Las otras dos llegaron dañadas: no vuelven al stock. No se devuelve más de lo vendido.
        await DevolverAsync(dueno, ventaId, new { motivo = "Dañadas", reintegraStock = false, lineas = new[] { new { lineaId = linea, cantidad = 2m } } });
        Assert.Equal(8m, await StockAsync(dueno, producto));
        await AssertProblemaAsync(await dueno.PostAsJsonAsync($"/api/v1/ventas/{ventaId}/devoluciones",
            new { motivo = "Otra", lineas = new[] { new { lineaId = linea, cantidad = 1m } } }, Ct), HttpStatusCode.BadRequest, "devolucion.datos");

        // Con devoluciones la venta ya no se anula; la caja y el panel reflejan los reembolsos.
        await AssertProblemaAsync(await dueno.PostAsJsonAsync($"/api/v1/ventas/{ventaId}/anular", new { motivo = "x" }, Ct),
            HttpStatusCode.Conflict, "venta.con_devoluciones");
        var caja = await dueno.GetFromJsonAsync<JsonElement>("/api/v1/caja/sesiones/actual", Ct);
        Assert.Equal(50_000m, caja.GetProperty("efectivoEsperado").GetDecimal());
        var panel = await dueno.GetFromJsonAsync<JsonElement>("/api/v1/finanzas/panel?periodo=dia", Ct);
        var actual = panel.GetProperty("actual");
        Assert.Equal((0m, 30_000m), (actual.GetProperty("totalVentas").GetDecimal(), actual.GetProperty("salidas").GetDecimal()));
        // El costo de las dos dañadas se pierde: margen = 0 − (3 × 6.000 − 1 × 6.000).
        Assert.Equal(-12_000m, actual.GetProperty("margenBruto").GetDecimal());

        var lista = await dueno.SeccionAsync<List<DevolucionPruebaDto>>($"/api/v1/ventas/{ventaId}", "devoluciones", Ct);
        Assert.Equal(2, lista!.Count);
    }

    [Fact]
    public async Task Credito_LaDevolucionBajaElSaldoYSoloSeReembolsaLoPagadoDeMas()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var politica = await dueno.PutAsJsonAsync("/api/v1/cartera/politica", new
        {
            requiereAprobacionPrimerCredito = false, bloquearSiMora = false, horasValidezSolicitud = 24,
            tipoInteres = "ninguno", tasaInteresMensualPct = 0m, recargoMoraTipo = "ninguno", recargoMoraValor = 0m,
            recargoMoraPeriodicidad = "unico", diasGracia = 0,
            recordatorioWhatsappActivo = false, diasRecordatorioPrevio = 2, recordarDiaVencimiento = true, recordarMoraCadaDias = 7,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, politica.StatusCode);
        var producto = await ProductoAsync(dueno, "DV-2", 50_000m, 5);
        await AbrirCajaAsync(dueno, 0m);

        // 2 unidades = 100.000; cuota inicial 20.000; dos cuotas de 40.000.
        var venta = await VenderAsync(dueno, new
        {
            tipo = "credito",
            cliente = new { tipoDocumento = "cc", numeroDocumento = "80123456", nombre = "Carlos Ruiz", telefono = "3001112233", autorizaDatos = true },
            lineas = new[] { new { productoId = producto, cantidad = 2m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 20_000m } },
            credito = new { numeroCuotas = 2, frecuencia = "mensual", fechaPrimerVencimiento = HoyBogota.AddDays(30) },
        });
        var ventaId = venta.GetProperty("id").GetGuid();
        var linea = venta.GetProperty("lineas")[0].GetProperty("id").GetGuid();
        var creditos = await dueno.GetFromJsonAsync<JsonElement>("/api/v1/cartera/creditos", Ct);
        var credito = creditos.GetProperty("items").EnumerateArray().Single(c => c.GetProperty("ventaId").GetGuid() == ventaId).GetProperty("id").GetGuid();

        // Abona 50.000: saldo 30.000. Devuelve una unidad (50.000): baja el saldo a 0 y se le reembolsan 20.000.
        (await dueno.PostAsJsonAsync($"/api/v1/cartera/creditos/{credito}/abonos", new { valor = 50_000m, metodoPago = "efectivo" }, Ct)).EnsureSuccessStatusCode();
        var devolucion = await DevolverAsync(dueno, ventaId, new
        {
            motivo = "Pidió otra referencia", reintegraStock = true, metodoReembolso = "nequi",
            lineas = new[] { new { lineaId = linea, cantidad = 1m } },
        });
        Assert.Equal((50_000m, 30_000m, 20_000m, "nequi"), (devolucion.Total, devolucion.AplicadoCredito, devolucion.Reembolsado, devolucion.MetodoReembolso));

        var detalle = await dueno.GetFromJsonAsync<JsonElement>($"/api/v1/cartera/creditos/{credito}", Ct);
        Assert.Equal((0m, "pagado"), (detalle.GetProperty("saldo").GetDecimal(), detalle.GetProperty("estado").GetString()));
        Assert.Equal(4m, await StockAsync(dueno, producto));
    }

    // ---------- Ayudas ----------

    private async Task<HttpClient> ClienteAsync(string email, string password) =>
        fixture.CrearCliente((await fixture.LoginAsync(email, password, Ct)).AccessToken);

    private static async Task<Guid> ProductoAsync(HttpClient client, string referencia, decimal precio, decimal stock)
    {
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia, nombre = $"Producto {referencia}", precioVenta = precio, costo = precio * 0.6m });
        (await client.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = stock, motivo = "Inicial" }, Ct))
            .EnsureSuccessStatusCode();
        return producto.Id;
    }

    private static async Task AbrirCajaAsync(HttpClient client, decimal monto) =>
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = monto }, Ct)).StatusCode);

    private static async Task<JsonElement> VenderAsync(HttpClient client, object venta)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", venta, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<DevolucionPruebaDto> DevolverAsync(HttpClient client, Guid ventaId, object devolucion)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/ventas/{ventaId}/devoluciones", devolucion, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<DevolucionPruebaDto>(Ct))!;
    }

    private static async Task<decimal> StockAsync(HttpClient client, Guid productoId) =>
        (await client.SeccionAsync<JsonElement>($"/api/v1/productos/{productoId}/ficha", "existencias", Ct)).GetProperty("total").GetDecimal();

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == estado, $"{response.StatusCode}: {cuerpo}");
        Assert.Equal(codigo, JsonDocument.Parse(cuerpo).RootElement.GetProperty("code").GetString());
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record DevolucionPruebaDto(
    Guid Id, string Numero, decimal Total, bool ReintegraStock, decimal AplicadoCredito, decimal Reembolsado, string? MetodoReembolso);
