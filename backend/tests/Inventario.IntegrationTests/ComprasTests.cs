using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-COM-01 a 06 y 10, RN-14, RN-27 a 30: faltantes, órdenes de compra y recepción de mercancía.</summary>
public sealed class ComprasTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Faltantes_SugierenCantidadFiltranPorAliasYAgrupanPorProveedor()
    {
        using var client = await ClienteDuenoAsync();
        var escenario = await EscenarioAsync(client);

        var faltantes = (await client.GetFromJsonAsync<List<FaltanteCompraDto>>("/api/v1/compras/faltantes", Ct))!;

        // P3 tiene stock de sobra y P4 no tiene mínimo: no son faltantes.
        Assert.Equal(["FAL-1", "FAL-2", "FAL-5"], faltantes.Select(f => f.Referencia));
        var p1 = faltantes[0];
        Assert.Equal((3m, 5m, 17m), (p1.StockActual, p1.StockMinimo, p1.CantidadSugerida)); // máximo 20 − 3
        Assert.Equal(("PRV-A", "A-1", (decimal?)1_000m), (p1.ProveedorCodigo, p1.ReferenciaProveedor, p1.CostoProveedor));
        Assert.Equal(4m, faltantes[1].CantidadSugerida); // sin máximo: mínimo 4 × 2 − 4
        Assert.Null(faltantes[2].ProveedorId);

        // RF-COM-02: por alias (sin importar mayúsculas) o por proveedor.
        var porAlias = await client.GetFromJsonAsync<List<FaltanteCompraDto>>("/api/v1/compras/faltantes?proveedor=prv-a", Ct);
        var porB = await client.GetFromJsonAsync<List<FaltanteCompraDto>>($"/api/v1/compras/faltantes?proveedorId={escenario.ProveedorB}", Ct);
        Assert.Equal("FAL-1", Assert.Single(porAlias!).Referencia);
        Assert.Equal("FAL-2", Assert.Single(porB!).Referencia);

        var grupos = (await client.GetFromJsonAsync<List<GrupoFaltantesCompraDto>>("/api/v1/compras/faltantes?agrupado=true", Ct))!;
        // Por nombre del proveedor ("Bodega" antes que "Distribuidora"); sin proveedor al final.
        Assert.Equal([escenario.ProveedorB, escenario.ProveedorA, null], grupos.Select(g => g.ProveedorId));
        Assert.Equal(17_000m, grupos[1].CostoEstimado);
        Assert.Equal("Sin proveedor", grupos[2].ProveedorNombre);

        // Criterio de aceptación 6: el Excel filtrado por alias trae solo productos de ese proveedor.
        var excel = await client.PostAsJsonAsync("/api/v1/compras/faltantes/excel", new { proveedor = "PRV-A" }, Ct);
        Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
        using var libro = new XLWorkbook(await excel.Content.ReadAsStreamAsync(Ct));
        var hoja = libro.Worksheet(1);
        var encabezado = hoja.RowsUsed().First(r => r.Cell(1).GetString() == "Referencia");
        var filas = hoja.RowsUsed().Where(r => r.RowNumber() > encabezado.RowNumber()).ToList();
        var fila = Assert.Single(filas);
        Assert.Equal(("FAL-1", "PRV-A", "A-1", 17d), (fila.Cell(1).GetString(), fila.Cell(11).GetString(), fila.Cell(12).GetString(), fila.Cell(9).GetDouble()));
    }

    [Fact]
    public async Task OrdenesDesdeFaltantes_UnaPorProveedorConLaCantidadSugerida()
    {
        using var client = await ClienteDuenoAsync();
        var e = await EscenarioAsync(client);

        var sinProveedor = await client.PostAsJsonAsync("/api/v1/compras/ordenes/desde-faltantes",
            new { productos = new object[] { new { productoId = e.P1 }, new { productoId = e.P5 } } }, Ct);
        await AssertProblemaAsync(sinProveedor, HttpStatusCode.BadRequest, "compras.sin_proveedor");

        var response = await client.PostAsJsonAsync("/api/v1/compras/ordenes/desde-faltantes", new
        {
            productos = new object[]
            {
                new { productoId = e.P1 },
                new { productoId = e.P2, cantidad = 10m },
                new { productoId = e.P5, proveedorId = e.ProveedorA },
            },
        }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var ordenes = (await response.Content.ReadFromJsonAsync<List<OrdenCompraCompraDto>>(Ct))!;

        Assert.Equal(2, ordenes.Count);
        Assert.Equal(["OC-000001", "OC-000002"], ordenes.Select(o => o.Numero).Order());
        var deA = ordenes.Single(o => o.ProveedorId == e.ProveedorA);
        Assert.Equal("borrador", deA.Estado);
        Assert.Equal(["FAL-1", "FAL-5"], deA.Lineas.Select(l => l.Referencia));
        Assert.Equal((17m, "A-1", (decimal?)1_000m), (deA.Lineas[0].CantidadPedida, deA.Lineas[0].ReferenciaProveedor, deA.Lineas[0].CostoUnitario));
        Assert.Equal(6m, deA.Lineas[1].CantidadPedida); // mínimo 3 × 2 − 0
        Assert.Equal(10m, ordenes.Single(o => o.ProveedorId == e.ProveedorB).Lineas.Single().CantidadPedida);

        // RF-COM-05: Excel para el proveedor, con su referencia.
        var excel = await client.GetAsync($"/api/v1/compras/ordenes/{deA.Id}/excel", Ct);
        using (var libro = new XLWorkbook(await excel.Content.ReadAsStreamAsync(Ct)))
        {
            var hoja = libro.Worksheet(1);
            Assert.Equal(deA.Numero, hoja.Cell(1, 2).GetString());
            Assert.Contains(hoja.RowsUsed(), r => r.Cell(1).GetString() == "A-1" && r.Cell(2).GetString() == "FAL-1");
        }

        // En borrador se edita; enviada ya no.
        var editada = await client.PutAsJsonAsync($"/api/v1/compras/ordenes/{deA.Id}",
            new { lineas = new[] { new { productoId = e.P1, cantidad = 12m, costoUnitario = 1_100m } } }, Ct);
        Assert.Equal(13_200m, (await editada.Content.ReadFromJsonAsync<OrdenCompraCompraDto>(Ct))!.TotalEstimado);
        var enviada = await client.PostAsync($"/api/v1/compras/ordenes/{deA.Id}/enviada", null, Ct);
        Assert.Equal("enviada", (await enviada.Content.ReadFromJsonAsync<OrdenCompraCompraDto>(Ct))!.Estado);
        var tarde = await client.PutAsJsonAsync($"/api/v1/compras/ordenes/{deA.Id}",
            new { lineas = new[] { new { productoId = e.P1, cantidad = 1m } } }, Ct);
        await AssertProblemaAsync(tarde, HttpStatusCode.BadRequest, "compras.datos");

        var cancelada = await client.PostAsync($"/api/v1/compras/ordenes/{deA.Id}/cancelar", null, Ct);
        Assert.Equal("cancelada", (await cancelada.Content.ReadFromJsonAsync<OrdenCompraCompraDto>(Ct))!.Estado);
    }

    [Fact]
    public async Task Recepcion_EnRevisionNoTocaNadaYAlConfirmarSumaStockCostoPromedioYPrecio()
    {
        using var client = await ClienteDuenoAsync();
        var e = await EscenarioAsync(client);
        var orden = await OrdenAsync(client, e.ProveedorA, e.P1, 17m);

        // Con orden y sin líneas: llega lo pendiente de la orden.
        var recepcion = await RecepcionAsync(client, new { proveedorId = e.ProveedorA, ordenCompraId = orden.Id });
        var linea = Assert.Single(recepcion.Lineas);
        Assert.Equal(("en_revision", 17m, 1_000m, (decimal?)2_000m), (recepcion.Estado, linea.Cantidad, linea.CostoUnitario, linea.PrecioVentaAnterior));

        // RF-COM-10: llegaron 10, a otro costo, y el empleado sube el precio de venta.
        var revision = await client.PutAsJsonAsync($"/api/v1/compras/recepciones/{recepcion.Id}", new
        {
            numeroFacturaProveedor = "fv-100",
            lineas = new[] { new { productoId = e.P1, cantidad = 10m, costoUnitario = 1_300m, precioVentaNuevo = 2_500m } },
        }, Ct);
        var revisada = (await revision.Content.ReadFromJsonAsync<RecepcionCompraDto>(Ct))!;
        Assert.Equal(("FV-100", 13_000m), (revisada.NumeroFacturaProveedor, revisada.Total));

        // RN-27: en revisión no cambia el stock ni el precio.
        Assert.Equal(3m, await StockAsync(client, e.P1));
        Assert.Equal(2_000m, (await ProductoAsync(client, e.P1)).PrecioVenta);

        var confirmada = await ConfirmarAsync(client, recepcion.Id);
        Assert.Equal("confirmada", confirmada.Estado);
        // RN-30: el proveedor no tiene días configurados: 60 por defecto desde el día de llegada.
        Assert.Equal((60, confirmada.Fecha.AddDays(60)), (confirmada.DiasCredito!.Value, confirmada.FechaVencimientoPago!.Value));

        Assert.Equal(13m, await StockAsync(client, e.P1));
        var producto = await ProductoAsync(client, e.P1);
        Assert.Equal((2_500m, 1_230.77m), (producto.PrecioVenta!.Value, producto.Costo!.Value)); // (3×1.000 + 10×1.300) / 13
        var historial = await client.SeccionAsync<List<HistorialPrecioDto>>($"/api/v1/productos/{e.P1}/ficha", "historialPrecios", Ct);
        Assert.Equal("recepcion", historial![0].Origen);
        var proveedores = await client.SeccionAsync<List<ProductoProveedorDto>>($"/api/v1/productos/{e.P1}/ficha", "proveedores", Ct);
        Assert.Equal(1_300m, proveedores!.Single(p => p.ProveedorId == e.ProveedorA).Costo);
        var kardex = await client.GetFromJsonAsync<PaginaDto<MovimientoDto>>($"/api/v1/productos/{e.P1}/kardex?tipo=compra", Ct);
        var entrada = Assert.Single(kardex!.Items);
        Assert.Equal((10m, (decimal?)1_300m, "recepcion", (Guid?)recepcion.Id), (entrada.Cantidad, entrada.CostoUnitario, entrada.DocumentoTipo, entrada.DocumentoId));

        var parcial = await client.GetFromJsonAsync<OrdenCompraCompraDto>($"/api/v1/compras/ordenes/{orden.Id}", Ct);
        Assert.Equal(("parcial", 10m, 7m), (parcial!.Estado, parcial.Lineas[0].CantidadRecibida, parcial.Lineas[0].Pendiente));

        // RN-29: la misma factura del mismo proveedor no se carga dos veces.
        var duplicada = await client.PostAsJsonAsync("/api/v1/compras/recepciones", new
        {
            proveedorId = e.ProveedorA, numeroFacturaProveedor = "FV-100",
            lineas = new[] { new { productoId = e.P1, cantidad = 1m, costoUnitario = 1_000m } },
        }, Ct);
        await AssertProblemaAsync(duplicada, HttpStatusCode.Conflict, "recepcion.factura_duplicada");
        var otraVez = await client.PostAsync($"/api/v1/compras/recepciones/{recepcion.Id}/confirmar", null, Ct);
        await AssertProblemaAsync(otraVez, HttpStatusCode.Conflict, "recepcion.estado");

        // Llega lo que faltaba: la orden queda recibida.
        var resto = await RecepcionAsync(client, new { proveedorId = e.ProveedorA, ordenCompraId = orden.Id, numeroFacturaProveedor = "FV-101" });
        Assert.Equal(7m, Assert.Single(resto.Lineas).Cantidad);
        await ConfirmarAsync(client, resto.Id);
        Assert.Equal("recibida", (await client.GetFromJsonAsync<OrdenCompraCompraDto>($"/api/v1/compras/ordenes/{orden.Id}", Ct))!.Estado);
        Assert.Equal(20m, await StockAsync(client, e.P1));
    }

    [Fact]
    public async Task RecepcionSinOrden_DescartarNoDejaEfectoYSoloEntraLoQueLlego()
    {
        using var client = await ClienteDuenoAsync();
        var e = await EscenarioAsync(client);
        var lineas = new object[]
        {
            new { productoId = e.P2, cantidad = 5m, costoUnitario = 500m },
            new { productoId = e.P3, cantidad = 2m, costoUnitario = 800m, incluida = false },
        };

        var descartada = await RecepcionAsync(client, new { proveedorId = e.ProveedorB, numeroFacturaProveedor = "B-77", lineas });
        var descarte = await client.PostAsync($"/api/v1/compras/recepciones/{descartada.Id}/descartar", null, Ct);
        Assert.Equal("descartada", (await descarte.Content.ReadFromJsonAsync<RecepcionCompraDto>(Ct))!.Estado);
        Assert.Equal(4m, await StockAsync(client, e.P2));

        // Una factura descartada no cuenta para RN-29: se puede volver a cargar.
        var buena = await RecepcionAsync(client, new { proveedorId = e.ProveedorB, numeroFacturaProveedor = "B-77", lineas });
        var confirmada = await ConfirmarAsync(client, buena.Id);
        Assert.Equal(2_500m, confirmada.Total); // la línea que no llegó no suma
        Assert.Equal((9m, 10m), (await StockAsync(client, e.P2), await StockAsync(client, e.P3)));

        // Recibir un producto de un proveedor nuevo lo deja asociado con su referencia y su costo (RF-COM-11).
        var deA = await RecepcionAsync(client, new
        {
            proveedorId = e.ProveedorA,
            lineas = new[] { new { productoId = e.P3, cantidad = 1m, costoUnitario = 900m, referenciaProveedor = "ra-9" } },
        });
        await ConfirmarAsync(client, deA.Id);
        var proveedores = await client.SeccionAsync<List<ProductoProveedorDto>>($"/api/v1/productos/{e.P3}/ficha", "proveedores", Ct);
        var nuevo = proveedores!.Single(p => p.ProveedorId == e.ProveedorA);
        Assert.Equal(("RA-9", (decimal?)900m), (nuevo.ReferenciaProveedor, nuevo.Costo));

        var futura = await client.PostAsJsonAsync("/api/v1/compras/recepciones", new
        {
            proveedorId = e.ProveedorB, fecha = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3),
            lineas = new[] { new { productoId = e.P2, cantidad = 1m, costoUnitario = 1m } },
        }, Ct);
        await AssertProblemaAsync(futura, HttpStatusCode.BadRequest, "compras.datos");
    }

    [Fact]
    public async Task Compras_ExigenPermisoYAislanEmpresas()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        using var duenoA = await ClienteDuenoAsync(a);
        var e = await EscenarioAsync(duenoA);
        var orden = await OrdenAsync(duenoA, e.ProveedorA, e.P1, 5m);
        var recepcion = await RecepcionAsync(duenoA, new { proveedorId = e.ProveedorA, ordenCompraId = orden.Id });

        var vendedorEmail = await fixture.CrearVendedorAsync(a, Ct);
        using var vendedor = fixture.CrearCliente((await fixture.LoginAsync(vendedorEmail, a.DuenoPassword, Ct)).AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/compras/faltantes", Ct)).StatusCode);

        using var duenoB = await ClienteDuenoAsync(b);
        Assert.Equal(HttpStatusCode.NotFound, (await duenoB.GetAsync($"/api/v1/compras/ordenes/{orden.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await duenoB.GetAsync($"/api/v1/compras/recepciones/{recepcion.Id}", Ct)).StatusCode);
        Assert.Empty((await duenoB.GetFromJsonAsync<List<FaltanteCompraDto>>("/api/v1/compras/faltantes", Ct))!);

        await using var db = fixture.CrearComprasDbContextApp(new TenantContextSistema(b.TenantId));
        Assert.Empty(await db.OrdenesCompra.IgnoreQueryFilters().ToListAsync(Ct));
        foreach (var sql in new[] { "DELETE FROM ordenes_compra", "DELETE FROM recepciones" })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, Ct));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
    }

    // ---------- Ayudas ----------

    private sealed record Escenario(Guid ProveedorA, Guid ProveedorB, Guid P1, Guid P2, Guid P3, Guid P5);

    /// <summary>
    /// P1: mínimo 5, máximo 20, stock 3, proveedor A (alias PRV-A, ref A-1, costo 1.000), precio 2.000.
    /// P2: mínimo 4, sin máximo, stock 4, proveedor B. P3: mínimo 2, stock 10, proveedor B.
    /// P4: sin mínimo y sin stock. P5: mínimo 3, sin stock y sin proveedor.
    /// </summary>
    private static async Task<Escenario> EscenarioAsync(HttpClient client)
    {
        var a = await CatalogoTests.CrearProveedorAsync(client, "Distribuidora Andes", "PRV-A");
        var b = await CatalogoTests.CrearProveedorAsync(client, "Bodega Central", "045");
        var p1 = await ProductoAsync(client, "FAL-1", 5m, 20m, 3m, 2_000m, 1_000m, new { proveedorId = a, referenciaProveedor = "a-1", costo = 1_000m });
        var p2 = await ProductoAsync(client, "FAL-2", 4m, null, 4m, 1_500m, 600m, new { proveedorId = b, referenciaProveedor = "b-2", costo = 600m });
        var p3 = await ProductoAsync(client, "FAL-3", 2m, null, 10m, 1_500m, 800m, new { proveedorId = b, referenciaProveedor = (string?)null, costo = 800m });
        await ProductoAsync(client, "FAL-4", 0m, null, 0m, 1_000m, 500m, null);
        var p5 = await ProductoAsync(client, "FAL-5", 3m, null, 0m, 1_000m, 500m, null);
        return new Escenario(a, b, p1, p2, p3, p5);
    }

    private static async Task<Guid> ProductoAsync(
        HttpClient client, string referencia, decimal minimo, decimal? maximo, decimal stock, decimal precio, decimal costo, object? proveedor)
    {
        var producto = await CatalogoTests.CrearProductoAsync(client, new
        {
            referencia, nombre = $"Producto {referencia}", precioVenta = precio, costo, stockMinimo = minimo, stockMaximo = maximo,
            proveedores = proveedor is null ? [] : new[] { proveedor },
        });
        if (stock > 0)
        {
            var ajuste = await client.PostAsJsonAsync("/api/v1/inventario/ajustes",
                new { productoId = producto.Id, cantidadFinal = stock, motivo = "Conteo inicial" }, Ct);
            Assert.Equal(HttpStatusCode.OK, ajuste.StatusCode);
        }
        return producto.Id;
    }

    private static async Task<ProductoDto> ProductoAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<ProductoDto>($"/api/v1/productos/{id}", Ct))!;

    private static async Task<decimal> StockAsync(HttpClient client, Guid productoId) =>
        (await client.SeccionAsync<ExistenciasProductoDto>($"/api/v1/productos/{productoId}/ficha", "existencias", Ct))!.Total;

    private static async Task<OrdenCompraCompraDto> OrdenAsync(HttpClient client, Guid proveedorId, Guid productoId, decimal cantidad)
    {
        var response = await client.PostAsJsonAsync("/api/v1/compras/ordenes",
            new { proveedorId, lineas = new[] { new { productoId, cantidad } } }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<OrdenCompraCompraDto>(Ct))!;
    }

    private static async Task<RecepcionCompraDto> RecepcionAsync(HttpClient client, object recepcion)
    {
        var response = await client.PostAsJsonAsync("/api/v1/compras/recepciones", recepcion, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<RecepcionCompraDto>(Ct))!;
    }

    private static async Task<RecepcionCompraDto> ConfirmarAsync(HttpClient client, Guid id)
    {
        var response = await client.PostAsync($"/api/v1/compras/recepciones/{id}/confirmar", null, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<RecepcionCompraDto>(Ct))!;
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == estado, $"{response.StatusCode}: {cuerpo}");
        Assert.Equal(codigo, JsonDocument.Parse(cuerpo).RootElement.GetProperty("code").GetString());
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record FaltanteCompraDto(
    Guid ProductoId, string Referencia, decimal StockActual, decimal StockMinimo, decimal CantidadSugerida, Guid? ProveedorId,
    string? ProveedorCodigo, string? ReferenciaProveedor, decimal? CostoProveedor);

public sealed record GrupoFaltantesCompraDto(Guid? ProveedorId, string ProveedorNombre, decimal CostoEstimado, List<FaltanteCompraDto> Productos);

public sealed record OrdenLineaCompraDto(
    Guid Id, Guid ProductoId, string Referencia, string? ReferenciaProveedor, decimal CantidadPedida, decimal CantidadRecibida,
    decimal Pendiente, decimal? CostoUnitario);

public sealed record OrdenCompraCompraDto(
    Guid Id, string Numero, string Estado, Guid ProveedorId, decimal TotalEstimado, List<OrdenLineaCompraDto> Lineas);

public sealed record RecepcionLineaCompraDto(Guid? ProductoId, decimal Cantidad, decimal CostoUnitario, decimal? PrecioVentaAnterior, bool Incluida);

public sealed record RecepcionCompraDto(
    Guid Id, string Estado, DateOnly Fecha, string? NumeroFacturaProveedor, decimal Total, int? DiasCredito,
    DateOnly? FechaVencimientoPago, List<RecepcionLineaCompraDto> Lineas);
