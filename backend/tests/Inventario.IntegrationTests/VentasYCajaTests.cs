using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-CAJ-01 a 03, RF-VEN-01 a 12, 14 y 17: caja por vendedor y ventas de contado.</summary>
public sealed class VentasYCajaTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task VentaDeContado_DescuentaStockEntraACajaYElCierreCuadra()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "VEN-1", precio: 100_000m, costo: 60_000m, stock: 10);
        var sesion = await AbrirCajaAsync(client, 50_000m);

        var venta = await VenderAsync(client, new
        {
            lineas = new[] { new { productoId = producto, cantidad = 2 } },
            pagos = new object[]
            {
                new { metodoPago = "efectivo", valor = 150_000m },
                new { metodoPago = "nequi", valor = 50_000m, referencia = "NQ-778" },
            },
        });

        Assert.Equal("V-000001", venta.Numero);
        Assert.Equal("contado", venta.Tipo);
        Assert.Equal(200_000m, venta.Total);
        Assert.Equal(120_000m, venta.CostoTotal); // costo congelado del momento (RN-05)
        Assert.Equal(80_000m, venta.Margen);
        Assert.Equal(sesion.Id, venta.SesionCajaId);
        Assert.Equal("por_facturar", venta.EstadoFacturacion);
        var linea = Assert.Single(venta.Lineas);
        Assert.Equal(("VEN-1", 100_000m, 200_000m), (linea.Referencia, linea.PrecioUnitario, linea.Subtotal));

        Assert.Equal(8m, await StockAsync(client, producto));
        var kardex = await client.GetFromJsonAsync<PaginaDto<MovimientoDto>>($"/api/v1/productos/{producto}/kardex?tipo=venta", Ct);
        var salida = Assert.Single(kardex!.Items);
        Assert.Equal((-2m, "venta", (Guid?)venta.Id, 60_000m), (salida.Cantidad, salida.DocumentoTipo, salida.DocumentoId, salida.CostoUnitario));

        // RN-08: a la caja entra lo pagado; el arqueo solo cuenta el efectivo.
        var caja = await CajaActualAsync(client);
        Assert.Equal(200_000m, caja.EfectivoEsperado);
        Assert.Equal(50_000m, caja.PorMetodo.Single(m => m.MetodoPago == "nequi").Neto);
        Assert.All(caja.Movimientos, m => Assert.Equal(venta.Id, m.DocumentoId));

        var retiro = await client.PostAsJsonAsync($"/api/v1/caja/sesiones/{sesion.Id}/movimientos",
            new { tipo = "retiro", valor = 100_000m, descripcion = "Consignación" }, Ct);
        Assert.Equal(HttpStatusCode.OK, retiro.StatusCode);

        var cierre = await CerrarAsync(client, sesion.Id, new { efectivoContado = 100_000m });
        Assert.Equal("cerrada", cierre.Estado);
        Assert.Equal((100_000m, 100_000m, 0m), (cierre.EfectivoEsperado, cierre.EfectivoContado!.Value, cierre.Diferencia!.Value));
        Assert.Equal(-100_000m, cierre.PorTipo.Single(t => t.Tipo == "retiro").Total);
    }

    [Fact]
    public async Task SinCajaAbierta_NoSeVende()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "VEN-SC", precio: 10_000m, costo: 5_000m, stock: 5);

        var response = await client.PostAsJsonAsync("/api/v1/ventas", VentaSimple(producto, 1, 10_000m), Ct);

        await AssertProblemaAsync(response, HttpStatusCode.Conflict, "caja.sin_sesion");
        Assert.Equal(5m, await StockAsync(client, producto));
    }

    [Fact]
    public async Task VentaQueFalla_NoDejaNadaNiConsumeElConsecutivo()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "VEN-F", precio: 10_000m, costo: 5_000m, stock: 1);
        await AbrirCajaAsync(client, 0m);

        // RN-06: los pagos deben sumar el total.
        var pagosMal = await client.PostAsJsonAsync("/api/v1/ventas", VentaSimple(producto, 1, 9_000m), Ct);
        // RF-INV-09: sin stock suficiente no se vende.
        var sinStock = await client.PostAsJsonAsync("/api/v1/ventas", VentaSimple(producto, 2, 20_000m), Ct);

        await AssertProblemaAsync(pagosMal, HttpStatusCode.BadRequest, "venta.datos");
        await AssertProblemaAsync(sinStock, HttpStatusCode.Conflict, "inventario.stock_insuficiente");
        Assert.Equal(1m, await StockAsync(client, producto));
        Assert.Empty((await CajaActualAsync(client)).Movimientos);

        // El número que se tomó en la venta fallida se devolvió: no hay saltos (RN-17).
        var buena = await VenderAsync(client, VentaSimple(producto, 1, 10_000m));
        Assert.Equal("V-000001", buena.Numero);
    }

    [Fact]
    public async Task ConStockNegativoPermitido_SeVendeSinExistencias()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "VEN-NEG", precio: 10_000m, costo: 5_000m, stock: 1);
        await AbrirCajaAsync(client, 0m);

        var config = await client.PutAsJsonAsync("/api/v1/empresa/configuracion", new { permitirStockNegativo = true }, Ct);
        Assert.Equal(HttpStatusCode.OK, config.StatusCode);
        await VenderAsync(client, VentaSimple(producto, 3, 30_000m));

        Assert.Equal(-2m, await StockAsync(client, producto));
        var leida = await client.SeccionAsync<JsonElement>("/api/v1/empresa/ajustes", "configuracion", Ct);
        Assert.True(leida.GetProperty("permitirStockNegativo").GetBoolean());
    }

    [Fact]
    public async Task ProductoSinPrecio_NoSeVende()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "VEN-SP", nombre = "Sin precio" });
        await AbrirCajaAsync(client, 0m);

        var response = await client.PostAsJsonAsync("/api/v1/ventas", VentaSimple(producto.Id, 1, 1_000m), Ct);

        await AssertProblemaAsync(response, HttpStatusCode.Conflict, "producto.sin_precio");
    }

    [Fact]
    public async Task Descuentos_RespetanElTopeDelVendedorYSeRepartenEntreLineas()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var a = await ProductoConStockAsync(dueno, "DES-A", precio: 30_000m, costo: 10_000m, stock: 10);
        var b = await ProductoConStockAsync(dueno, "DES-B", precio: 10_000m, costo: 5_000m, stock: 10);
        using var vendedor = await ClienteVendedorAsync(empresa, descuentoMaximoPct: 10);
        await AbrirCajaAsync(vendedor, 0m);

        // 15 % en una línea supera el 10 % del vendedor.
        var excedido = await vendedor.PostAsJsonAsync("/api/v1/ventas", new
        {
            lineas = new[] { new { productoId = a, cantidad = 1, descuento = 4_500m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 25_500m } },
        }, Ct);
        await AssertProblemaAsync(excedido, HttpStatusCode.Forbidden, "venta.descuento_excedido");

        // Descuento general de 4.000 (10 %) sobre 40.000: se reparte 3.000 / 1.000 según el valor de cada línea.
        var venta = await VenderAsync(vendedor, new
        {
            lineas = new[] { new { productoId = a, cantidad = 1 }, new { productoId = b, cantidad = 1 } },
            descuentoGeneral = 4_000m,
            pagos = new[] { new { metodoPago = "transferencia", valor = 36_000m } },
        });
        Assert.Equal((40_000m, 4_000m, 36_000m), (venta.Subtotal, venta.DescuentoTotal, venta.Total));
        Assert.Equal([3_000m, 1_000m], venta.Lineas.OrderBy(l => l.Referencia).Select(l => l.Descuento));
        Assert.Null(venta.CostoTotal); // el vendedor no ve costos

        // El Dueño descuenta sin tope.
        await AbrirCajaAsync(dueno, 0m);
        var libre = await VenderAsync(dueno, new
        {
            lineas = new[] { new { productoId = b, cantidad = 1, descuento = 5_000m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 5_000m } },
        });
        Assert.Equal(5_000m, libre.Total);
    }

    [Fact]
    public async Task Anular_DevuelveStockYDineroYConservaElNumero()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var producto = await ProductoConStockAsync(dueno, "ANU-1", precio: 20_000m, costo: 8_000m, stock: 5);
        var sesion = await AbrirCajaAsync(dueno, 10_000m);
        var venta = await VenderAsync(dueno, VentaSimple(producto, 2, 40_000m));

        using var vendedor = await ClienteVendedorAsync(empresa);
        var sinPermiso = await vendedor.PostAsJsonAsync($"/api/v1/ventas/{venta.Id}/anular", new { motivo = "x" }, Ct);
        var sinMotivo = await dueno.PostAsJsonAsync($"/api/v1/ventas/{venta.Id}/anular", new { }, Ct);
        var anulada = await AnularAsync(dueno, venta.Id, "Cliente desistió");
        var otraVez = await dueno.PostAsJsonAsync($"/api/v1/ventas/{venta.Id}/anular", new { motivo = "x" }, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.StatusCode);
        await AssertProblemaAsync(sinMotivo, HttpStatusCode.BadRequest, "venta.datos");
        await AssertProblemaAsync(otraVez, HttpStatusCode.Conflict, "venta.anulada");
        Assert.Equal(("anulada", "V-000001", "Cliente desistió"), (anulada.Estado, anulada.Numero, anulada.MotivoAnulacion));
        Assert.Equal(5m, await StockAsync(dueno, producto));

        var caja = await CajaActualAsync(dueno);
        Assert.Equal(sesion.Id, caja.Id);
        Assert.Equal(10_000m, caja.EfectivoEsperado);
        Assert.Equal(-40_000m, caja.PorTipo.Single(t => t.Tipo == "anulacion").Total);

        // La siguiente venta no reutiliza el número de la anulada.
        Assert.Equal("V-000002", (await VenderAsync(dueno, VentaSimple(producto, 1, 20_000m))).Numero);
    }

    [Fact]
    public async Task Anular_ConLaCajaOriginalCerrada_UsaLaCajaAbiertaDeQuienAnula()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "ANU-2", precio: 15_000m, costo: 5_000m, stock: 3);
        var primera = await AbrirCajaAsync(client, 0m);
        var venta = await VenderAsync(client, VentaSimple(producto, 1, 15_000m));
        await CerrarAsync(client, primera.Id, new { efectivoContado = 15_000m });

        var sinCaja = await client.PostAsJsonAsync($"/api/v1/ventas/{venta.Id}/anular", new { motivo = "Garantía" }, Ct);
        await AssertProblemaAsync(sinCaja, HttpStatusCode.Conflict, "caja.sin_sesion");

        var segunda = await AbrirCajaAsync(client, 20_000m);
        await AnularAsync(client, venta.Id, "Garantía");

        var caja = await CajaActualAsync(client);
        Assert.Equal(segunda.Id, caja.Id);
        Assert.Equal(5_000m, caja.EfectivoEsperado);
        Assert.Equal(3m, await StockAsync(client, producto));
    }

    [Fact]
    public async Task Facturacion_MarcaLasVentasDe5UvtYSaleDeLaBandejaPorFacturar()
    {
        await AsegurarUvtDelAnioAsync();
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "FAC-1", precio: 150_000m, costo: 90_000m, stock: 10);
        await AbrirCajaAsync(client, 0m);

        var grande = await VenderAsync(client, VentaSimple(producto, 2, 300_000m)); // ≥ 5 UVT ($261.870)
        var pequena = await VenderAsync(client, VentaSimple(producto, 1, 150_000m));
        Assert.True(grande.RequiereFacturaElectronica);
        Assert.False(pequena.RequiereFacturaElectronica);

        var sinNumero = await client.PutAsJsonAsync($"/api/v1/ventas/{grande.Id}/facturacion", new { }, Ct);
        await AssertProblemaAsync(sinNumero, HttpStatusCode.BadRequest, "venta.datos");

        var facturar = await client.PutAsJsonAsync($"/api/v1/ventas/{grande.Id}/facturacion", new { numeroFactura = "FE-1001" }, Ct);
        var facturada = (await facturar.Content.ReadFromJsonAsync<VentaDto>(Ct))!;
        Assert.Equal(("facturada", "FE-1001"), (facturada.EstadoFacturacion, facturada.NumeroFacturaExterna));

        var porFacturar = await client.GetFromJsonAsync<PaginaDto<VentaResumenDto>>("/api/v1/ventas?facturacion=por_facturar", Ct);
        var requieren = await client.GetFromJsonAsync<PaginaDto<VentaResumenDto>>("/api/v1/ventas?requiereFacturaElectronica=true", Ct);
        var filtroMalo = await client.GetAsync("/api/v1/ventas?facturacion=pagada", Ct);

        Assert.Equal([pequena.Id], porFacturar!.Items.Select(v => v.Id));
        Assert.Equal([grande.Id], requieren!.Items.Select(v => v.Id));
        await AssertProblemaAsync(filtroMalo, HttpStatusCode.BadRequest, "venta.facturacion");
    }

    [Fact]
    public async Task Caja_UnaAbiertaPorVendedorYDiferenciaConJustificacion()
    {
        using var client = await ClienteDuenoAsync();
        var sesion = await AbrirCajaAsync(client, 30_000m);

        var otra = await client.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0 }, Ct);
        var retiroExcesivo = await client.PostAsJsonAsync($"/api/v1/caja/sesiones/{sesion.Id}/movimientos",
            new { tipo = "retiro", valor = 40_000m, descripcion = "Pago" }, Ct);
        var tipoNoManual = await client.PostAsJsonAsync($"/api/v1/caja/sesiones/{sesion.Id}/movimientos",
            new { tipo = "venta", valor = 1_000m, descripcion = "x" }, Ct);
        var sinJustificar = await client.PostAsJsonAsync($"/api/v1/caja/sesiones/{sesion.Id}/cerrar",
            new { efectivoContado = 28_000m }, Ct);

        await AssertProblemaAsync(otra, HttpStatusCode.Conflict, "caja.sesion_abierta");
        await AssertProblemaAsync(retiroExcesivo, HttpStatusCode.Conflict, "caja.efectivo_insuficiente");
        await AssertProblemaAsync(tipoNoManual, HttpStatusCode.BadRequest, "caja.tipo");
        await AssertProblemaAsync(sinJustificar, HttpStatusCode.BadRequest, "caja.datos");

        var cerrada = await CerrarAsync(client, sesion.Id, new { efectivoContado = 28_000m, justificacion = "Faltante de vueltas" });
        Assert.Equal((-2_000m, "Faltante de vueltas"), (cerrada.Diferencia!.Value, cerrada.Justificacion));

        var otraVez = await client.PostAsJsonAsync($"/api/v1/caja/sesiones/{sesion.Id}/cerrar", new { efectivoContado = 0 }, Ct);
        await AssertProblemaAsync(otraVez, HttpStatusCode.Conflict, "caja.sesion_cerrada");
        await AssertProblemaAsync(await client.GetAsync("/api/v1/caja/sesiones/actual", Ct), HttpStatusCode.Conflict, "caja.sin_sesion");

        // Cerrada la anterior, se puede abrir de nuevo (la misma caja del vendedor).
        var nueva = await AbrirCajaAsync(client, 0m);
        Assert.Equal(sesion.CajaId, nueva.CajaId);
    }

    [Fact]
    public async Task Vendedor_SoloVeSusVentasYSuCaja_ElDuenoVeTodo()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var producto = await ProductoConStockAsync(dueno, "VIS-1", precio: 5_000m, costo: 1_000m, stock: 10);
        await AbrirCajaAsync(dueno, 0m);
        var ventaDueno = await VenderAsync(dueno, VentaSimple(producto, 1, 5_000m));

        using var vendedor = await ClienteVendedorAsync(empresa);
        var cajaVendedor = await AbrirCajaAsync(vendedor, 0m);
        var ventaVendedor = await VenderAsync(vendedor, VentaSimple(producto, 1, 5_000m));

        var deVendedor = await vendedor.GetFromJsonAsync<PaginaDto<VentaResumenDto>>("/api/v1/ventas", Ct);
        var deDueno = await dueno.GetFromJsonAsync<PaginaDto<VentaResumenDto>>("/api/v1/ventas", Ct);
        var ajena = await vendedor.GetAsync($"/api/v1/ventas/{ventaDueno.Id}", Ct);
        var cajasVendedor = await vendedor.GetFromJsonAsync<PaginaDto<JsonElement>>("/api/v1/caja/sesiones", Ct);
        var cajasDueno = await dueno.GetFromJsonAsync<PaginaDto<JsonElement>>("/api/v1/caja/sesiones", Ct);
        var cajaAjenaPorDueno = await dueno.GetAsync($"/api/v1/caja/sesiones/{cajaVendedor.Id}", Ct);

        Assert.Equal([ventaVendedor.Id], deVendedor!.Items.Select(v => v.Id));
        Assert.Equal(2, deDueno!.Total);
        Assert.Equal(HttpStatusCode.NotFound, ajena.StatusCode);
        Assert.Equal(1, cajasVendedor!.Total);
        Assert.Equal(2, cajasDueno!.Total);
        Assert.Equal(HttpStatusCode.OK, cajaAjenaPorDueno.StatusCode);
        Assert.Equal("V-000002", ventaVendedor.Numero); // consecutivo de la sucursal, no del vendedor
    }

    [Fact]
    public async Task Cliente_SeCreaEnLaVentaYSeReutilizaPorDocumento()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "CLI-1", precio: 8_000m, costo: 3_000m, stock: 10);
        await AbrirCajaAsync(client, 0m);
        var datos = new { tipoDocumento = "cc", numeroDocumento = "1.234.567", nombre = "Ana Pérez", telefono = "3001234567", autorizaDatos = true };

        var primera = await VenderAsync(client, new
        {
            cliente = datos,
            lineas = new[] { new { productoId = producto, cantidad = 1 } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 8_000m } },
        });
        var segunda = await VenderAsync(client, new
        {
            cliente = datos with { numeroDocumento = "1234567" },
            lineas = new[] { new { productoId = producto, cantidad = 1 } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 8_000m } },
        });

        Assert.NotNull(primera.Cliente);
        Assert.Equal(("1234567", "Ana Pérez"), (primera.Cliente!.NumeroDocumento, primera.Cliente.Nombre));
        Assert.Equal(primera.Cliente.Id, segunda.Cliente!.Id);

        var duplicado = await client.PostAsJsonAsync("/api/v1/clientes", datos, Ct);
        var buscados = await client.GetFromJsonAsync<PaginaDto<JsonElement>>("/api/v1/clientes?q=ana", Ct);
        var porCliente = await client.GetFromJsonAsync<PaginaDto<VentaResumenDto>>($"/api/v1/ventas?clienteId={primera.Cliente.Id}", Ct);

        await AssertProblemaAsync(duplicado, HttpStatusCode.Conflict, "cliente.documento_en_uso");
        Assert.Equal(1, buscados!.Total);
        Assert.Equal(2, porCliente!.Total);
    }

    [Fact]
    public async Task VentasSimultaneas_NoRepitenNumeroNiPierdenStock()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await ProductoConStockAsync(client, "CON-1", precio: 1_000m, costo: 500m, stock: 20);
        await AbrirCajaAsync(client, 0m);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            client.PostAsJsonAsync("/api/v1/ventas", VentaSimple(producto, 1, 1_000m), Ct)));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var numeros = await Task.WhenAll(respuestas.Select(async r => (await r.Content.ReadFromJsonAsync<VentaDto>(Ct))!.Numero));
        Assert.Equal(Enumerable.Range(1, 10).Select(n => $"V-{n:D6}"), numeros.Order());
        Assert.Equal(10m, await StockAsync(client, producto));
        Assert.Equal(10_000m, (await CajaActualAsync(client)).EfectivoEsperado);
    }

    [Fact]
    public async Task Rls_AislaVentasYCajaYNoDejaEditarElLibro()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        Guid ventaA = Guid.Empty;
        foreach (var empresa in new[] { a, b })
        {
            using var client = await ClienteDuenoAsync(empresa);
            var producto = await ProductoConStockAsync(client, "RLS-1", precio: 1_000m, costo: 100m, stock: 2);
            await AbrirCajaAsync(client, 0m);
            var venta = await VenderAsync(client, VentaSimple(producto, 1, 1_000m));
            if (empresa == a) ventaA = venta.Id;
        }

        using (var clienteB = await ClienteDuenoAsync(b))
        {
            var ajena = await clienteB.GetAsync($"/api/v1/ventas/{ventaA}", Ct);
            Assert.Equal(HttpStatusCode.NotFound, ajena.StatusCode);
        }

        await using var db = fixture.CrearVentasDbContextApp(new TenantContextSistema(a.TenantId));
        var ventas = await db.Ventas.IgnoreQueryFilters().ToListAsync(Ct);
        Assert.All(ventas, v => Assert.Equal(a.TenantId, v.TenantId));

        // El libro de caja y las líneas de la venta no se editan ni se borran.
        foreach (var sql in new[] { "UPDATE movimientos_caja SET valor = 1", "DELETE FROM ventas", "UPDATE venta_detalles SET cantidad = 9" })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, Ct));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
    }

    [Fact]
    public async Task Uvt_LaRegistraElSuperAdmin()
    {
        var sa = await fixture.LoginAsync(ApiFixture.SuperAdminEmail, ApiFixture.SuperAdminPassword, Ct);
        using var admin = fixture.CrearCliente(sa.AccessToken);
        using var dueno = await ClienteDuenoAsync();

        var invalida = await admin.PutAsJsonAsync("/api/v1/admin/uvt/2099", new { valor = 0 }, Ct);
        var deDueno = await dueno.GetAsync("/api/v1/admin/uvt", Ct);
        var valores = await admin.GetFromJsonAsync<List<JsonElement>>("/api/v1/admin/uvt", Ct);

        await AssertProblemaAsync(invalida, HttpStatusCode.BadRequest, "uvt.datos");
        Assert.Equal(HttpStatusCode.Forbidden, deDueno.StatusCode);
        var uvt2026 = valores!.Single(v => v.GetProperty("anio").GetInt32() == 2026);
        Assert.Equal(261_870m, uvt2026.GetProperty("topeFacturaElectronica").GetDecimal());
    }

    // ---------- Ayudas ----------

    private static object VentaSimple(Guid productoId, decimal cantidad, decimal pagoEfectivo) => new
    {
        lineas = new[] { new { productoId, cantidad } },
        pagos = new[] { new { metodoPago = "efectivo", valor = pagoEfectivo } },
    };

    /// <summary>La UVT del año en curso (las pruebas pueden correr en un año sin UVT cargada).</summary>
    private async Task AsegurarUvtDelAnioAsync()
    {
        var sa = await fixture.LoginAsync(ApiFixture.SuperAdminEmail, ApiFixture.SuperAdminPassword, Ct);
        using var admin = fixture.CrearCliente(sa.AccessToken);
        var response = await admin.PutAsJsonAsync($"/api/v1/admin/uvt/{DateTimeOffset.UtcNow.Year}", new { valor = 52_374m }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private async Task<HttpClient> ClienteVendedorAsync(EmpresaPrueba empresa, decimal descuentoMaximoPct = 0)
    {
        var email = await fixture.CrearVendedorAsync(empresa, Ct, descuentoMaximoPct);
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

    private static async Task<SesionCajaDto> CerrarAsync(HttpClient client, Guid sesionId, object cierre)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/caja/sesiones/{sesionId}/cerrar", cierre, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SesionCajaDto>(Ct))!;
    }

    private static async Task<VentaDto> VenderAsync(HttpClient client, object venta)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", venta, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<VentaDto>(Ct))!;
    }

    private static async Task<VentaDto> AnularAsync(HttpClient client, Guid ventaId, string motivo)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/ventas/{ventaId}/anular", new { motivo }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<VentaDto>(Ct))!;
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        Assert.Equal(estado, response.StatusCode);
        var problema = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(codigo, problema.GetProperty("code").GetString());
    }
}

public sealed record TotalMetodoDto(string MetodoPago, decimal Entradas, decimal Salidas, decimal Neto);

public sealed record TotalTipoDto(string Tipo, decimal Total);

public sealed record MovimientoCajaDto(
    Guid Id, string Tipo, string MetodoPago, decimal Valor, string? DocumentoTipo, Guid? DocumentoId, string? Descripcion,
    Guid UsuarioId, DateTimeOffset Fecha);

public sealed record SesionCajaDto(
    Guid Id, Guid CajaId, string CajaNombre, Guid SucursalId, Guid UsuarioId, string UsuarioNombre, string Estado,
    DateTimeOffset AbiertaEn, decimal MontoApertura, decimal EfectivoEsperado, DateTimeOffset? CerradaEn,
    decimal? EfectivoContado, decimal? Diferencia, string? Justificacion,
    List<TotalMetodoDto> PorMetodo, List<TotalTipoDto> PorTipo, List<MovimientoCajaDto> Movimientos);

public sealed record ClienteResumenDto(Guid Id, string TipoDocumento, string NumeroDocumento, string Nombre, string? Telefono);

public sealed record VentaLineaDto(
    Guid Id, Guid ProductoId, string Referencia, string Descripcion, decimal Cantidad, decimal PrecioUnitario,
    decimal Descuento, decimal Subtotal, decimal? CostoUnitario);

public sealed record VentaPagoDto(string MetodoPago, decimal Valor, string? Referencia);

public sealed record VentaDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string Tipo, string Estado, Guid SucursalId, string SucursalNombre,
    Guid VendedorId, string VendedorNombre, Guid SesionCajaId, ClienteResumenDto? Cliente, decimal Subtotal,
    decimal DescuentoTotal, decimal Total, decimal? CostoTotal, decimal? Margen, bool RequiereFacturaElectronica,
    string EstadoFacturacion, string? NumeroFacturaExterna, DateTimeOffset? FacturadaEn, string? MotivoAnulacion,
    DateTimeOffset? AnuladaEn, string? Notas, List<VentaLineaDto> Lineas, List<VentaPagoDto> Pagos, Guid? CreditoId = null);

public sealed record VentaResumenDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string Tipo, string Estado, Guid VendedorId, string VendedorNombre,
    Guid? ClienteId, string? ClienteNombre, decimal Total, bool RequiereFacturaElectronica, string EstadoFacturacion,
    string? NumeroFacturaExterna);
