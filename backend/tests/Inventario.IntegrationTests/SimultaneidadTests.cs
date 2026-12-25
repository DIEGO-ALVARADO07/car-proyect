using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Inventario.IntegrationTests;

/// <summary>
/// Dos personas hacen lo mismo (o lo contrario) en el mismo instante. Solo una acción puede ganar y nada
/// se registra dos veces. Cada caso se repite varias veces porque el choque depende del momento exacto.
/// </summary>
public sealed class SimultaneidadTests(ApiFixture fixture)
{
    private const int Repeticiones = 4;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AprobarElMismoConteoALaVez_AjustaElStockUnaSolaVez()
    {
        using var dueno = await ClienteDuenoAsync();
        for (var i = 0; i < Repeticiones; i++)
        {
            var producto = await ProductoConStockAsync(dueno, $"SIM-C{i}", 10m);
            var creado = await dueno.PostAsJsonAsync("/api/v1/inventario/conteos",
                new { nombre = $"Conteo {i}", alcance = "seleccion", productos = new[] { producto } }, Ct);
            var conteo = $"/api/v1/inventario/conteos/{(await JsonAsync(creado, HttpStatusCode.Created)).GetProperty("id").GetGuid()}";
            (await dueno.PutAsJsonAsync($"{conteo}/cantidades", new[] { new { productoId = producto, cantidad = 8m } }, Ct)).EnsureSuccessStatusCode();
            (await dueno.PostAsync($"{conteo}/terminar", null, Ct)).EnsureSuccessStatusCode();

            await SoloUnaGanaAsync(Enumerable.Range(0, 4).Select(_ => dueno.PostAsync($"{conteo}/aprobar", null, Ct)));

            Assert.Equal(8m, await StockAsync(dueno, producto));
        }
    }

    [Fact]
    public async Task AprobarYRechazarLaMismaSolicitudALaVez_DejaUnSoloResultado()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        using var vendedor = fixture.CrearCliente(
            (await fixture.LoginAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword, Ct)).AccessToken);
        (await vendedor.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        var producto = await ProductoConStockAsync(dueno, "SIM-S", 10m);
        var vendidos = 0;

        for (var i = 0; i < Repeticiones; i++)
        {
            var pedida = await vendedor.PostAsJsonAsync("/api/v1/ventas", new
            {
                tipo = "credito",
                cliente = new { tipoDocumento = "cc", numeroDocumento = $"90{i}", nombre = $"Cliente {i}", telefono = "3001234567", autorizaDatos = true },
                lineas = new[] { new { productoId = producto, cantidad = 1m } },
                credito = new { numeroCuotas = 2, frecuencia = "mensual", fechaPrimerVencimiento = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30) },
            }, Ct);
            var solicitud = $"/api/v1/solicitudes-credito/{(await JsonAsync(pedida, HttpStatusCode.Accepted)).GetProperty("id").GetGuid()}";

            await SoloUnaGanaAsync(
            [
                dueno.PostAsync($"{solicitud}/aprobar", null, Ct),
                dueno.PostAsJsonAsync($"{solicitud}/rechazar", new { motivo = "Sin referencias" }, Ct),
                vendedor.PostAsync($"{solicitud}/cancelar", null, Ct),
            ]);

            // Si quedó aprobada hay venta; si quedó rechazada o cancelada, no.
            var final = await dueno.GetFromJsonAsync<JsonElement>(solicitud, Ct);
            var aprobada = final.GetProperty("estado").GetString() == "aprobada";
            Assert.Equal(aprobada, final.GetProperty("ventaId").ValueKind != JsonValueKind.Null);
            if (aprobada) vendidos++;
            Assert.Equal(10m - vendidos, await StockAsync(dueno, producto));
        }
    }

    [Fact]
    public async Task ConfirmarYDescartarLaMismaRecepcionALaVez_DejaUnSoloResultado()
    {
        using var dueno = await ClienteDuenoAsync();
        var proveedor = await CatalogoTests.CrearProveedorAsync(dueno, "Distribuidora Andes", "SIM-P");
        for (var i = 0; i < Repeticiones; i++)
        {
            var producto = await ProductoConStockAsync(dueno, $"SIM-R{i}", 10m);
            var recepcion = $"/api/v1/compras/recepciones/{await RecepcionAsync(dueno, proveedor, producto, 5m, 1_000m)}";

            await SoloUnaGanaAsync(
            [
                dueno.PostAsync($"{recepcion}/confirmar", null, Ct),
                dueno.PostAsync($"{recepcion}/descartar", null, Ct),
            ]);

            var estado = (await dueno.GetFromJsonAsync<JsonElement>(recepcion, Ct)).GetProperty("estado").GetString();
            Assert.Equal(estado == "confirmada" ? 15m : 10m, await StockAsync(dueno, producto));
        }
    }

    [Fact]
    public async Task DosRecepcionesDelMismoProductoALaVez_NoPierdenElCostoPromedio()
    {
        using var dueno = await ClienteDuenoAsync();
        var proveedor = await CatalogoTests.CrearProveedorAsync(dueno, "Bodega Central", "SIM-Q");
        for (var i = 0; i < Repeticiones; i++)
        {
            var producto = await ProductoConStockAsync(dueno, $"SIM-K{i}", 10m); // costo 1.000
            var barata = await RecepcionAsync(dueno, proveedor, producto, 10m, 2_000m);
            var cara = await RecepcionAsync(dueno, proveedor, producto, 10m, 4_000m);

            var respuestas = await Task.WhenAll(
                dueno.PostAsync($"/api/v1/compras/recepciones/{barata}/confirmar", null, Ct),
                dueno.PostAsync($"/api/v1/compras/recepciones/{cara}/confirmar", null, Ct));

            Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            Assert.Equal(30m, await StockAsync(dueno, producto));
            // RN-14: (10×1.000 + 10×2.000 + 10×4.000) / 30, sin importar cuál entró primero.
            var costo = (await dueno.GetFromJsonAsync<ProductoDto>($"/api/v1/productos/{producto}", Ct))!.Costo!.Value;
            Assert.Equal(2_333.33m, costo);
        }
    }

    [Fact]
    public async Task EditarElMismoProductoALaVez_SoloSeGuardaElPrimero()
    {
        using var dueno = await ClienteDuenoAsync();
        for (var i = 0; i < Repeticiones; i++)
        {
            var abierto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = $"SIM-E{i}", nombre = "Original", costo = 1_000m });

            await SoloUnaGanaAsync(Enumerable.Range(0, 4).Select(n => CatalogoTests.EditarProductoAsync(
                dueno, abierto.Id, new { referencia = $"SIM-E{i}", nombre = $"Editado {n}", costo = 1_000m }, abierto.Version)));
        }
    }

    [Fact]
    public async Task EditarUnProductoQueSeRecibioMientrasTanto_ConservaElCostoDeLaRecepcion()
    {
        using var dueno = await ClienteDuenoAsync();
        var proveedor = await CatalogoTests.CrearProveedorAsync(dueno, "Bodega Norte", "SIM-N");
        var id = await ProductoConStockAsync(dueno, "SIM-V", 10m); // costo 1.000
        var abierto = (await dueno.GetFromJsonAsync<ProductoDto>($"/api/v1/productos/{id}", Ct))!;
        var recepcion = await RecepcionAsync(dueno, proveedor, id, 10m, 3_000m);
        (await dueno.PostAsync($"/api/v1/compras/recepciones/{recepcion}/confirmar", null, Ct)).EnsureSuccessStatusCode();

        var guardar = await CatalogoTests.EditarProductoAsync(dueno, id,
            new { referencia = "SIM-V", nombre = "Nombre corregido", precioVenta = 50_000m, costo = abierto.Costo }, abierto.Version);

        Assert.Equal(HttpStatusCode.Conflict, guardar.StatusCode);
        Assert.Equal(2_000m, (await dueno.GetFromJsonAsync<ProductoDto>($"/api/v1/productos/{id}", Ct))!.Costo);
    }

    [Theory]
    [InlineData("/api/v1/categorias", """{"nombre":"Frenos"}""")]
    [InlineData("/api/v1/marcas", """{"nombre":"Bosch"}""")]
    [InlineData("/api/v1/productos", """{"referencia":"SIM-DUP","nombre":"Pastillas"}""")]
    [InlineData("/api/v1/proveedores", """{"nombre":"Andes","codigo":"AND"}""")]
    [InlineData("/api/v1/gastos/categorias", """{"nombre":"Vigilancia"}""")]
    public async Task CrearLoMismoALaVez_UnoSeCreaYElRestoRecibe409(string ruta, string cuerpo)
    {
        using var dueno = await ClienteDuenoAsync();

        await SoloUnaGanaAsync(Enumerable.Range(0, 6).Select(_ =>
            dueno.PostAsync(ruta, new StringContent(cuerpo, System.Text.Encoding.UTF8, "application/json"), Ct)));
    }

    // ---------- Ayudas ----------

    /// <summary>Una respuesta exitosa y las demás 409 con código y mensaje; nunca un 500.</summary>
    private static async Task SoloUnaGanaAsync(IEnumerable<Task<HttpResponseMessage>> acciones)
    {
        var respuestas = await Task.WhenAll(acciones);
        var detalle = string.Join(" | ", await Task.WhenAll(respuestas.Select(async r => $"{(int)r.StatusCode} {await r.Content.ReadAsStringAsync(Ct)}")));
        Assert.True(respuestas.Count(r => r.IsSuccessStatusCode) == 1, detalle);
        foreach (var perdida in respuestas.Where(r => !r.IsSuccessStatusCode))
        {
            Assert.True(perdida.StatusCode == HttpStatusCode.Conflict, detalle);
            Assert.False(string.IsNullOrEmpty((await perdida.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()));
        }
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        return fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);
    }

    private static async Task<Guid> ProductoConStockAsync(HttpClient client, string referencia, decimal stock)
    {
        var producto = await CatalogoTests.CrearProductoAsync(client,
            new { referencia, nombre = $"Producto {referencia}", precioVenta = 50_000m, costo = 1_000m });
        (await client.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = producto.Id, cantidadFinal = stock, motivo = "Conteo inicial" }, Ct)).EnsureSuccessStatusCode();
        return producto.Id;
    }

    private static async Task<Guid> RecepcionAsync(HttpClient client, Guid proveedorId, Guid productoId, decimal cantidad, decimal costoUnitario)
    {
        var response = await client.PostAsJsonAsync("/api/v1/compras/recepciones",
            new { proveedorId, lineas = new[] { new { productoId, cantidad, costoUnitario } } }, Ct);
        return (await JsonAsync(response, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private static async Task<decimal> StockAsync(HttpClient client, Guid productoId) =>
        (await client.SeccionAsync<ExistenciasProductoDto>($"/api/v1/productos/{productoId}/ficha", "existencias", Ct))!.Total;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode esperado)
    {
        Assert.True(response.StatusCode == esperado, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
