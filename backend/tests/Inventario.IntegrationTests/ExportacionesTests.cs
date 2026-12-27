using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;

namespace Inventario.IntegrationTests;

/// <summary>RF-REP-01 y RF-CAR-14: exportaciones a Excel con los mismos filtros de los listados.</summary>
public sealed class ExportacionesTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Excel_ProductosInventarioKardexVentasCarteraYGastos()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        using var vendedor = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword);
        await PoliticaSinAprobacionAsync(dueno);

        var filtro = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "FA-1", nombre = "Filtro de aire", precioVenta = 30_000m, costo = 18_000m });
        var bujia = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "BU-1", nombre = "Bujía", precioVenta = 12_000m, costo = 7_000m });
        await AjusteAsync(dueno, filtro.Id, 10);
        await AjusteAsync(dueno, bujia.Id, 4);
        await AbrirCajaAsync(dueno);
        await AbrirCajaAsync(vendedor);
        await VenderAsync(vendedor, new
        {
            lineas = new[] { new { productoId = filtro.Id, cantidad = 2m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 60_000m } },
        });
        await VenderAsync(dueno, new
        {
            tipo = "credito",
            cliente = new { tipoDocumento = "cc", numeroDocumento = "9876543", nombre = "Ana Pérez", telefono = "3001234567", autorizaDatos = true },
            lineas = new[] { new { productoId = bujia.Id, cantidad = 1m } },
            pagos = Array.Empty<object>(),
            credito = new { numeroCuotas = 2, frecuencia = "mensual", fechaPrimerVencimiento = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30) },
        });
        var categorias = await dueno.GetFromJsonAsync<List<CategoriaGastoCalendarioDto>>("/api/v1/gastos/categorias", Ct);
        (await dueno.PostAsJsonAsync("/api/v1/gastos", new
        {
            categoriaGastoId = categorias!.Single(c => c.Nombre == "Transporte").Id, descripcion = "Domicilio", valor = 15_000m, metodoPago = "transferencia",
        }, Ct)).EnsureSuccessStatusCode();

        // Productos: el Dueño ve costo y margen; el vendedor no. Respeta el filtro de búsqueda.
        using (var libro = await ExcelAsync(dueno, "/api/v1/productos/excel?buscar=filtro", "productos-"))
        {
            var hoja = libro.Worksheet("Productos");
            Assert.Equal("Costo promedio", Encabezado(hoja, "Costo promedio"));
            Assert.Equal(2, hoja.LastRowUsed()!.RowNumber());
            Assert.Equal("FA-1", hoja.Cell(2, 1).GetString());
        }
        using (var libro = await ExcelAsync(vendedor, "/api/v1/productos/excel", "productos-"))
        {
            Assert.Null(Encabezado(libro.Worksheet("Productos"), "Costo promedio"));
        }

        // Inventario valorizado: 8 filtros × 18.000 + 3 bujías × 7.000 = 165.000; solo con permiso de costos.
        using (var libro = await ExcelAsync(dueno, "/api/v1/inventario/valorizado/excel", "inventario-valorizado-"))
        {
            var hoja = libro.Worksheet("Inventario valorizado");
            var total = hoja.LastRowUsed()!;
            Assert.Equal(("TOTAL", 11m, 165_000m), (total.Cell(1).GetString(), total.Cell(5).GetValue<decimal>(), total.Cell(7).GetValue<decimal>()));
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/inventario/valorizado/excel", Ct)).StatusCode);

        // Kardex: ajuste inicial y venta.
        using (var libro = await ExcelAsync(dueno, $"/api/v1/productos/{filtro.Id}/kardex/excel", "kardex-"))
        {
            Assert.Equal(3, libro.Worksheet("Kardex").LastRowUsed()!.RowNumber());
        }

        // Ventas: el Dueño ve las dos; el vendedor, solo la suya. Filtro por tipo.
        using (var libro = await ExcelAsync(dueno, "/api/v1/ventas/excel", "ventas-"))
            Assert.Equal(3, libro.Worksheet("Ventas").LastRowUsed()!.RowNumber());
        using (var libro = await ExcelAsync(dueno, "/api/v1/ventas/excel?tipo=credito", "ventas-"))
            Assert.Equal("credito", libro.Worksheet("Ventas").Cell(2, 3).GetString());
        using (var libro = await ExcelAsync(vendedor, "/api/v1/ventas/excel", "ventas-"))
            Assert.Equal(2, libro.Worksheet("Ventas").LastRowUsed()!.RowNumber());

        // Cartera con la hoja por edades (RF-CAR-14).
        using (var libro = await ExcelAsync(dueno, "/api/v1/cartera/creditos/excel", "cartera-"))
        {
            Assert.Equal("Ana Pérez", libro.Worksheet("Créditos").Cell(2, 2).GetString());
            var edades = libro.Worksheet("Por edades");
            Assert.Equal(("Al día", 1, 12_000m), (edades.Cell(2, 1).GetString(), edades.Cell(2, 2).GetValue<int>(), edades.Cell(2, 3).GetValue<decimal>()));
            Assert.Equal(("TOTAL", 12_000m), (edades.Cell(7, 1).GetString(), edades.Cell(7, 3).GetValue<decimal>()));
        }

        // Gastos con el total; mal filtro → 400.
        using (var libro = await ExcelAsync(dueno, "/api/v1/gastos/excel", "gastos-"))
        {
            var total = libro.Worksheet("Gastos").LastRowUsed()!;
            Assert.Equal(("TOTAL", 15_000m), (total.Cell(1).GetString(), total.Cell(4).GetValue<decimal>()));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await dueno.GetAsync("/api/v1/gastos/excel?metodoPago=bitcoin", Ct)).StatusCode);
    }

    [Fact]
    public async Task InventarioQuieto_ProductosConStockSinVentasEnNDias()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        using var vendedor = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword);
        var reciente = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "Q-1", nombre = "Vendido hoy", precioVenta = 10_000m, costo = 5_000m });
        var viejo = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "Q-2", nombre = "Vendido hace 100 días", precioVenta = 10_000m, costo = 4_000m });
        var nunca = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "Q-3", nombre = "Nunca vendido", precioVenta = 10_000m, costo = 2_000m });
        var agotado = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "Q-4", nombre = "Sin stock", precioVenta = 10_000m, costo = 1_000m });
        foreach (var (id, stock) in new[] { (reciente.Id, 5m), (viejo.Id, 4m), (nunca.Id, 3m) }) await AjusteAsync(dueno, id, stock);
        await AbrirCajaAsync(dueno);
        foreach (var id in new[] { reciente.Id, viejo.Id })
            await VenderAsync(dueno, new { lineas = new[] { new { productoId = id, cantidad = 1m } }, pagos = new[] { new { metodoPago = "efectivo", valor = 10_000m } } });

        // La venta del segundo fue hace 100 días.
        await using (var conn = new Npgsql.NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync(Ct);
            await using var cmd = new Npgsql.NpgsqlCommand("UPDATE movimientos_inventario SET fecha = now() - interval '100 days' WHERE producto_id = @p AND tipo = 'venta'", conn);
            cmd.Parameters.AddWithValue("p", viejo.Id);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
        }

        var quieto = await dueno.GetFromJsonAsync<InventarioQuietoPruebaDto>("/api/v1/inventario/sin-movimiento?dias=90", Ct);
        Assert.Equal([nunca.Id, viejo.Id], quieto!.Items.Select(i => i.ProductoId));
        Assert.Null(quieto.Items[0].DiasSinVender);
        Assert.InRange(quieto.Items[1].DiasSinVender!.Value, 99, 101);
        Assert.Equal((2, 6m, 18_000m), (quieto.Productos, quieto.Unidades, quieto.ValorInmovilizado!.Value));
        Assert.DoesNotContain(quieto.Items, i => i.ProductoId == agotado.Id || i.ProductoId == reciente.Id);
        // Cada página trae los totales de todos; el Excel lleva la lista completa.
        var segunda = await dueno.GetFromJsonAsync<InventarioQuietoPruebaDto>("/api/v1/inventario/sin-movimiento?dias=90&tamano=1&pagina=2", Ct);
        Assert.Equal(viejo.Id, Assert.Single(segunda!.Items).ProductoId);
        Assert.Equal((2, 6m, 18_000m), (segunda.Productos, segunda.Unidades, segunda.ValorInmovilizado!.Value));
        var largo = await dueno.GetFromJsonAsync<InventarioQuietoPruebaDto>("/api/v1/inventario/sin-movimiento?dias=120", Ct);
        Assert.Equal([nunca.Id], largo!.Items.Select(i => i.ProductoId));

        using (var libro = await ExcelAsync(dueno, "/api/v1/inventario/sin-movimiento/excel", "inventario-quieto-"))
        {
            Assert.Equal("Nunca", libro.Worksheet(1).Cell(2, 7).GetString());
            Assert.Equal(("Q-3", "Q-2"), (libro.Worksheet(1).Cell(2, 1).GetString(), libro.Worksheet(1).Cell(3, 1).GetString()));
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/inventario/sin-movimiento", Ct)).StatusCode);
    }

    // ---------- Ayudas ----------

    private async Task<HttpClient> ClienteAsync(string email, string password) =>
        fixture.CrearCliente((await fixture.LoginAsync(email, password, Ct)).AccessToken);

    private static async Task<XLWorkbook> ExcelAsync(HttpClient client, string url, string prefijoArchivo)
    {
        var response = await client.GetAsync(url, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith(prefijoArchivo, response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition.FileName,
            StringComparison.Ordinal);
        return new XLWorkbook(await response.Content.ReadAsStreamAsync(Ct));
    }

    private static string? Encabezado(IXLWorksheet hoja, string texto) =>
        hoja.Row(1).CellsUsed().Select(c => c.GetString()).FirstOrDefault(t => t == texto);

    private static async Task AjusteAsync(HttpClient client, Guid productoId, decimal cantidad) =>
        (await client.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId, cantidadFinal = cantidad, motivo = "Conteo" }, Ct))
            .EnsureSuccessStatusCode();

    private static async Task AbrirCajaAsync(HttpClient client) =>
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).StatusCode);

    private static async Task VenderAsync(HttpClient client, object venta)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", venta, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task PoliticaSinAprobacionAsync(HttpClient dueno)
    {
        var politica = await dueno.PutAsJsonAsync("/api/v1/cartera/politica", new
        {
            requiereAprobacionPrimerCredito = false, bloquearSiMora = false, horasValidezSolicitud = 24,
            tipoInteres = "ninguno", tasaInteresMensualPct = 0m, recargoMoraTipo = "ninguno", recargoMoraValor = 0m,
            recargoMoraPeriodicidad = "unico", diasGracia = 0,
            recordatorioWhatsappActivo = false, diasRecordatorioPrevio = 2, recordarDiaVencimiento = true, recordarMoraCadaDias = 7,
        }, Ct);
        Assert.True(politica.StatusCode == HttpStatusCode.OK, await politica.Content.ReadAsStringAsync(Ct));
    }
}

public sealed record SinMovimientoPruebaDto(Guid ProductoId, string Referencia, decimal Stock, decimal? ValorInmovilizado, int? DiasSinVender);

public sealed record InventarioQuietoPruebaDto(int Dias, int Productos, decimal Unidades, decimal? ValorInmovilizado, List<SinMovimientoPruebaDto> Items);
