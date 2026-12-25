using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>Los listados que se calculan en bloque dicen lo mismo que el detalle de cada elemento.</summary>
public sealed class ListadosTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly HoyBogota => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).DateTime);

    [Fact]
    public async Task Obligaciones_LaListaTraeElMismoProximoVencimientoQueElDetalle()
    {
        using var dueno = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var categoria = await CategoriaAsync(dueno);
        var inicio = HoyBogota.AddDays(-10);
        var mensual = await ObligacionAsync(dueno, new { nombre = "Arriendo", categoriaGastoId = categoria, montoEstimado = 100m, frecuencia = "semanal", fechaInicio = inicio });
        var unica = await ObligacionAsync(dueno, new { nombre = "Letrero", categoriaGastoId = categoria, montoEstimado = 50m, fechaInicio = inicio });
        // La primera de la semanal ya no se paga y la única tampoco: cada una con su propio próximo vencimiento.
        await JsonAsync(await dueno.PostAsync($"/api/v1/calendario/obligaciones/{mensual}/ocurrencias/{inicio:yyyy-MM-dd}/omitir", null, Ct));
        await JsonAsync(await dueno.PostAsync($"/api/v1/calendario/obligaciones/{unica}/ocurrencias/{inicio:yyyy-MM-dd}/omitir", null, Ct));

        var lista = await JsonAsync(await dueno.GetAsync("/api/v1/calendario/obligaciones", Ct));

        Assert.Equal(["Arriendo", "Letrero"], lista.EnumerateArray().Select(o => o.GetProperty("nombre").GetString()));
        foreach (var o in lista.EnumerateArray())
        {
            var detalle = await JsonAsync(await dueno.GetAsync($"/api/v1/calendario/obligaciones/{o.GetProperty("id").GetGuid()}", Ct));
            Assert.Equal(detalle.GetRawText(), o.GetRawText());
        }
        Assert.Equal(inicio.AddDays(7).ToString("yyyy-MM-dd", null), lista[0].GetProperty("proximoVencimiento").GetString());
        Assert.Equal(JsonValueKind.Null, lista[1].GetProperty("proximoVencimiento").ValueKind);
    }

    [Fact]
    public async Task Calendario_MuestraElPagoQueSeMovioMasDeUnAnioDespuesDeTerminarLaObligacion()
    {
        using var dueno = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var categoria = await CategoriaAsync(dueno);
        var terminada = await ObligacionAsync(dueno, new
        {
            nombre = "Cuotas del estante", categoriaGastoId = categoria, montoEstimado = 80m, frecuencia = "mensual",
            fechaInicio = "2027-01-10", fechaFin = "2027-02-20",
        });
        var unica = await ObligacionAsync(dueno, new { nombre = "Letrero", categoriaGastoId = categoria, montoEstimado = 50m, fechaInicio = "2027-01-15" });
        await JsonAsync(await dueno.PutAsJsonAsync($"/api/v1/calendario/obligaciones/{terminada}/ocurrencias/2027-02-10", new { fechaVencimiento = "2028-09-05" }, Ct));
        await JsonAsync(await dueno.PutAsJsonAsync($"/api/v1/calendario/obligaciones/{unica}/ocurrencias/2027-01-15", new { fechaVencimiento = "2028-09-08" }, Ct));

        Assert.Equal(["Cuotas del estante", "Letrero"], await VencenAsync(dueno, "2028-09"));
        Assert.Equal(["Cuotas del estante"], await VencenAsync(dueno, "2027-01"));
        Assert.Empty(await VencenAsync(dueno, "2027-02"));
        Assert.Empty(await VencenAsync(dueno, "2028-08"));
    }

    [Fact]
    public async Task Conteos_LaListaCuentaSinTraerLasLineasYSinMostrarDiferenciasAQuienCuenta()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var sesion = await fixture.LoginAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword, Ct);
        using var vendedor = fixture.CrearCliente(sesion.AccessToken);
        var productos = new[] { await ProductoAsync(dueno, "LS-1", 10m), await ProductoAsync(dueno, "LS-2", 5m), await ProductoAsync(dueno, "LS-3", 5m) };
        var conteo = (await JsonAsync(await dueno.PostAsJsonAsync("/api/v1/inventario/conteos",
            new { nombre = "Tres productos", alcance = "seleccion", productos, asignadoA = sesion.Usuario.Id }, Ct))).GetProperty("id").GetGuid();
        await JsonAsync(await vendedor.PutAsJsonAsync($"/api/v1/inventario/conteos/{conteo}/cantidades",
            new[] { new { productoId = productos[0], cantidad = 8m }, new { productoId = productos[1], cantidad = 5m } }, Ct));

        var delDueno = (await JsonAsync(await dueno.GetAsync("/api/v1/inventario/conteos", Ct)))[0];
        var delVendedor = (await JsonAsync(await vendedor.GetAsync("/api/v1/inventario/conteos", Ct)))[0];

        Assert.Equal((3, 2, 1), Totales(delDueno));
        Assert.Equal((3, 2, 0), Totales(delVendedor));
        Assert.Equal(0, delDueno.GetProperty("lineas").GetArrayLength());
        Assert.Equal(sesion.Usuario.Nombre, delDueno.GetProperty("asignadoNombre").GetString());
        Assert.False(string.IsNullOrEmpty(delDueno.GetProperty("sucursalNombre").GetString()));

        static (int, int, int) Totales(JsonElement c) =>
            (c.GetProperty("productos").GetInt32(), c.GetProperty("contados").GetInt32(), c.GetProperty("conDiferencia").GetInt32());
    }

    [Fact]
    public async Task Panel_ElDesgloseIncluyeAlVendedorQueSoloTuvoDevoluciones()
    {
        using var dueno = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var producto = await ProductoAsync(dueno, "LS-V", 10m);
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 50_000m }, Ct)).EnsureSuccessStatusCode();
        var venta = await JsonAsync(await dueno.PostAsJsonAsync("/api/v1/ventas", new
        {
            lineas = new[] { new { productoId = producto, cantidad = 2m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 20_000m } },
        }, Ct));
        var ventaId = venta.GetProperty("id").GetGuid();
        await using (var conexion = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conexion.OpenAsync(Ct);
            await using var comando = new NpgsqlCommand("UPDATE ventas SET fecha = fecha - interval '40 days' WHERE id = $1", conexion);
            comando.Parameters.AddWithValue(ventaId);
            Assert.Equal(1, await comando.ExecuteNonQueryAsync(Ct));
        }
        (await dueno.PostAsJsonAsync($"/api/v1/ventas/{ventaId}/devoluciones", new
        {
            motivo = "No le sirvió",
            lineas = new[] { new { lineaId = venta.GetProperty("lineas")[0].GetProperty("id").GetGuid(), cantidad = 1m } },
        }, Ct)).EnsureSuccessStatusCode();

        var panel = await JsonAsync(await dueno.GetAsync("/api/v1/finanzas/panel?periodo=dia", Ct));

        var vendedor = Assert.Single(panel.GetProperty("porVendedor").EnumerateArray());
        Assert.Equal(-10_000m, vendedor.GetProperty("totalVentas").GetDecimal());
        Assert.Equal(panel.GetProperty("actual").GetProperty("totalVentas").GetDecimal(), vendedor.GetProperty("totalVentas").GetDecimal());
    }

    [Fact]
    public async Task Faltantes_ElExcelLlevaLaFechaDeLaEmpresa()
    {
        using var dueno = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var excel = await dueno.PostAsJsonAsync("/api/v1/compras/faltantes/excel", new { }, Ct);
        Assert.Equal(HttpStatusCode.OK, excel.StatusCode);

        using var libro = new XLWorkbook(await excel.Content.ReadAsStreamAsync(Ct));

        Assert.Equal(("Faltantes al", HoyBogota.ToString("yyyy-MM-dd", null)),
            (libro.Worksheet(1).Cell(1, 1).GetString(), libro.Worksheet(1).Cell(1, 2).GetString()));
        Assert.Equal("Referencia", libro.Worksheet(1).Cell(3, 1).GetString());
    }

    [Theory]
    [InlineData("/api/v1/productos?estado=roto", "producto.estado", "inactivo")]
    [InlineData("/api/v1/ventas?facturacion=rota", "venta.facturacion", "por_facturar")]
    [InlineData("/api/v1/ventas/excel?tipo=fiado", "venta.tipo", "credito")]
    [InlineData("/api/v1/cartera/creditos/excel?estado=raro", "credito.estado", "al_dia")]
    public async Task FiltroInvalido_RespondeCualesValoresSirven(string ruta, string codigo, string valido)
    {
        using var dueno = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));

        var response = await dueno.GetAsync(ruta, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problema = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(codigo, problema.GetProperty("code").GetString());
        Assert.Contains(valido, problema.GetProperty("title").GetString(), StringComparison.Ordinal);
    }

    // ---------- Ayudas ----------

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba empresa) =>
        fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);

    private static async Task<Guid> CategoriaAsync(HttpClient client) =>
        (await JsonAsync(await client.GetAsync("/api/v1/gastos/categorias", Ct)))[0].GetProperty("id").GetGuid();

    private static async Task<Guid> ObligacionAsync(HttpClient client, object obligacion) =>
        (await JsonAsync(await client.PostAsJsonAsync("/api/v1/calendario/obligaciones", obligacion, Ct))).GetProperty("id").GetGuid();

    private static async Task<List<string?>> VencenAsync(HttpClient client, string mes) =>
        [.. (await JsonAsync(await client.GetAsync($"/api/v1/calendario?mes={mes}", Ct))).GetProperty("ocurrencias").EnumerateArray()
            .Select(o => o.GetProperty("nombre").GetString())];

    private static async Task<Guid> ProductoAsync(HttpClient client, string referencia, decimal stock)
    {
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia, nombre = $"Producto {referencia}", precioVenta = 10_000m, costo = 6_000m });
        (await client.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = stock, motivo = "Inicial" }, Ct))
            .EnsureSuccessStatusCode();
        return producto.Id;
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
