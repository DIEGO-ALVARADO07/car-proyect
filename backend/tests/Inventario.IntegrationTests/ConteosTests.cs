using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;

namespace Inventario.IntegrationTests;

/// <summary>RF-INV-06 a 08: conteo físico a ciegas, con Excel, diferencias y ajuste al kardex.</summary>
public sealed class ConteosTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Conteo_PorUbicacionAciegasConExcelYAjusteAlKardex()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var vendedorEmail = await fixture.CrearVendedorAsync(empresa, Ct);
        using var vendedor = await ClienteAsync(vendedorEmail, empresa.DuenoPassword);
        using var otro = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword);
        var vendedorId = (await vendedor.GetFromJsonAsync<JsonElement>("/api/v1/auth/yo", Ct)).GetProperty("id").GetGuid();

        var a = await ProductoAsync(dueno, "CT-A", "Estante 1", 10);
        var b = await ProductoAsync(dueno, "CT-B", "  estante 1 ", 5);
        await ProductoAsync(dueno, "CT-C", "Bodega", 7);

        // RF-INV-06: solo el Dueño crea; por ubicación (sin importar mayúsculas ni espacios).
        Assert.Equal(HttpStatusCode.Forbidden,
            (await vendedor.PostAsJsonAsync("/api/v1/inventario/conteos", new { nombre = "X", alcance = "total" }, Ct)).StatusCode);
        await AssertProblemaAsync(await dueno.PostAsJsonAsync("/api/v1/inventario/conteos",
            new { nombre = "Sin productos", alcance = "seleccion", productos = new[] { Guid.NewGuid() } }, Ct), HttpStatusCode.BadRequest, "conteo.datos");
        var creado = await dueno.PostAsJsonAsync("/api/v1/inventario/conteos",
            new { nombre = "Estante 1 de diciembre", alcance = "ubicacion", ubicacion = "ESTANTE 1", asignadoA = vendedorId }, Ct);
        Assert.Equal(HttpStatusCode.Created, creado.StatusCode);
        var conteo = (await creado.Content.ReadFromJsonAsync<ConteoPruebaDto>(Ct))!;
        Assert.StartsWith("C-", conteo.Numero, StringComparison.Ordinal);
        Assert.Equal(("abierto", 2), (conteo.Estado, conteo.Productos));
        Assert.Equal(10m, conteo.Lineas.Single(l => l.ProductoId == a).CantidadSistema);

        // A ciegas: el que cuenta no ve el stock del sistema; otro vendedor no lo ve.
        var paraContar = await vendedor.GetFromJsonAsync<ConteoPruebaDto>($"/api/v1/inventario/conteos/{conteo.Id}", Ct);
        Assert.All(paraContar!.Lineas, l => Assert.Null(l.CantidadSistema));
        await AssertProblemaAsync(await otro.GetAsync($"/api/v1/inventario/conteos/{conteo.Id}", Ct), HttpStatusCode.Forbidden, "conteo.no_asignado");

        // RF-INV-07: registra por referencia en la app y el resto con el Excel.
        var registro = await vendedor.PutAsJsonAsync($"/api/v1/inventario/conteos/{conteo.Id}/cantidades",
            new[] { new { referencia = "ct-a", cantidad = 8m } }, Ct);
        Assert.Equal(HttpStatusCode.OK, registro.StatusCode);
        var excel = await vendedor.GetAsync($"/api/v1/inventario/conteos/{conteo.Id}/excel", Ct);
        using (var libro = new XLWorkbook(await excel.Content.ReadAsStreamAsync(Ct)))
        {
            var hoja = libro.Worksheet("Conteo");
            Assert.DoesNotContain(hoja.Row(1).CellsUsed(), c => c.GetString().Contains("sistema", StringComparison.OrdinalIgnoreCase));
            var filaB = hoja.RowsUsed().Single(r => r.Cell(1).GetString() == "CT-B");
            filaB.Cell(5).Value = "6";
            hoja.Cell(hoja.LastRowUsed()!.RowNumber() + 1, 1).Value = "NO-EXISTE";
            hoja.Cell(hoja.LastRowUsed()!.RowNumber(), 5).Value = 1;
            using var salida = new MemoryStream();
            libro.SaveAs(salida);
            using var form = new MultipartFormDataContent { { new ByteArrayContent(salida.ToArray()), "archivo", "conteo.xlsx" } };
            var subida = await vendedor.PostAsync($"/api/v1/inventario/conteos/{conteo.Id}/excel", form, Ct);
            var resumen = (await subida.Content.ReadFromJsonAsync<ImportacionConteoPruebaDto>(Ct))!;
            Assert.Equal(2, resumen.Registradas);
            Assert.Contains(resumen.Errores, e => e.Contains("NO-EXISTE", StringComparison.Ordinal));
        }

        // Mientras se cuenta se vende uno de A: el ajuste respeta esa venta.
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        (await dueno.PostAsJsonAsync("/api/v1/ventas", new
        {
            lineas = new[] { new { productoId = a, cantidad = 1m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 10_000m } },
        }, Ct)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.OK, (await vendedor.PostAsync($"/api/v1/inventario/conteos/{conteo.Id}/terminar", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.PostAsync($"/api/v1/inventario/conteos/{conteo.Id}/aprobar", null, Ct)).StatusCode);

        // RF-INV-08: el Dueño ve las diferencias y aprueba.
        var revision = await dueno.GetFromJsonAsync<ConteoPruebaDto>($"/api/v1/inventario/conteos/{conteo.Id}", Ct);
        Assert.Equal(("en_revision", 2), (revision!.Estado, revision.ConDiferencia));
        Assert.Equal((-2m, 1m), (revision.Lineas.Single(l => l.ProductoId == a).Diferencia!.Value, revision.Lineas.Single(l => l.ProductoId == b).Diferencia!.Value));

        var aprobado = await dueno.PostAsync($"/api/v1/inventario/conteos/{conteo.Id}/aprobar", null, Ct);
        Assert.Equal("aprobado", (await aprobado.Content.ReadFromJsonAsync<ConteoPruebaDto>(Ct))!.Estado);
        Assert.Equal((7m, 6m), (await StockAsync(dueno, a), await StockAsync(dueno, b)));
        var kardex = await dueno.GetFromJsonAsync<JsonElement>($"/api/v1/productos/{a}/kardex?tipo=ajuste_conteo", Ct);
        Assert.Equal(-2m, kardex.GetProperty("items")[0].GetProperty("cantidad").GetDecimal());

        await AssertProblemaAsync(await vendedor.PutAsJsonAsync($"/api/v1/inventario/conteos/{conteo.Id}/cantidades",
            new[] { new { referencia = "CT-A", cantidad = 1m } }, Ct), HttpStatusCode.Conflict, "conteo.estado");
    }

    // ---------- Ayudas ----------

    private async Task<HttpClient> ClienteAsync(string email, string password) =>
        fixture.CrearCliente((await fixture.LoginAsync(email, password, Ct)).AccessToken);

    private static async Task<Guid> ProductoAsync(HttpClient client, string referencia, string ubicacion, decimal stock)
    {
        var producto = await CatalogoTests.CrearProductoAsync(client,
            new { referencia, nombre = $"Producto {referencia}", precioVenta = 10_000m, costo = 6_000m, ubicacion });
        (await client.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = stock, motivo = "Inicial" }, Ct))
            .EnsureSuccessStatusCode();
        return producto.Id;
    }

    private static async Task<decimal> StockAsync(HttpClient client, Guid productoId) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/v1/productos/{productoId}/existencias", Ct)).GetProperty("total").GetDecimal();

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == estado, $"{response.StatusCode}: {cuerpo}");
        Assert.Equal(codigo, JsonDocument.Parse(cuerpo).RootElement.GetProperty("code").GetString());
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record ConteoLineaPruebaDto(Guid ProductoId, string Referencia, decimal? CantidadSistema, decimal? CantidadContada, decimal? Diferencia);

public sealed record ConteoPruebaDto(Guid Id, string Numero, string Estado, int Productos, int Contados, int ConDiferencia, List<ConteoLineaPruebaDto> Lineas);

public sealed record ImportacionConteoPruebaDto(int Registradas, List<string> Errores);
