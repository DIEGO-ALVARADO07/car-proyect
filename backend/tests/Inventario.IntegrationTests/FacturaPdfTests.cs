using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Inventario.Compras.Application;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Inventario.IntegrationTests;

/// <summary>RF-COM-09: lectura genérica del texto de una factura (sin base de datos).</summary>
public sealed class InterpreteFacturaTests
{
    private static readonly Guid P1 = Guid.NewGuid(), P3 = Guid.NewGuid(), P9 = Guid.NewGuid();

    [Fact]
    public void FacturaColombiana_LeeEncabezadoYCruzaPorReferenciaDelProveedorYPropia()
    {
        var leida = Leer(
            ["Distribuidora Andes S.A.S. NIT 900.123.456-7 Tel 6012345678",
             "FACTURA ELECTRÓNICA DE VENTA No. FE-2045",
             "Fecha de emisión: 10/12/2026   Fecha de vencimiento: 08/02/2027",
             "Código Descripción Cant. Vr. Unitario Vr. Total",
             "a-1 Filtro aceite 10 1.250,00 12.500,00",
             "FAL-3 Pastillas freno 2 900 1.800",
             "XZ-900 Bujia iridium 4 $15.000 $60.000",
             "SUBTOTAL 74.300",
             "IVA 19% 14.117",
             "TOTAL A PAGAR 88.417"],
            proveedor: new() { ["A1"] = P1 }, propias: new() { ["FAL3"] = P3, ["A1"] = P9 });

        Assert.Equal(("FE-2045", new DateOnly(2026, 12, 10), (decimal?)74_300m, (decimal?)88_417m), (leida.Numero, leida.Fecha, leida.Subtotal, leida.Total));
        Assert.Empty(leida.Advertencias);
        Assert.Collection(leida.Lineas,
            l => Assert.Equal(((Guid?)P1, "a-1", (decimal?)10m, (decimal?)1_250m, "Filtro aceite"), (l.ProductoId, l.Referencia, l.Cantidad, l.CostoUnitario, l.Descripcion)),
            l => Assert.Equal(((Guid?)P3, (decimal?)2m, (decimal?)900m), (l.ProductoId, l.Cantidad, l.CostoUnitario)),
            l => Assert.Equal(((Guid?)null, "XZ-900", (decimal?)4m, (decimal?)15_000m, "Bujia iridium"), (l.ProductoId, l.Referencia, l.Cantidad, l.CostoUnitario, l.Descripcion)));
    }

    [Fact]
    public void FormatoInternacional_CantidadConDecimalesYDescuentoDeLinea()
    {
        var leida = Leer(
            ["Factura No: 7788", "2026-11-30",
             "1 FLT-22 Filtro aire 2.000 12,500.00 10% 22,500.00",
             "TOTAL 22,500.00"]);

        Assert.Equal(("7788", new DateOnly(2026, 11, 30), (decimal?)22_500m), (leida.Numero, leida.Fecha, leida.Total));
        var linea = Assert.Single(leida.Lineas);
        // "2.000" es una cantidad con 3 decimales (2), no dos mil; el costo queda neto del 10 % de descuento.
        Assert.Equal(("FLT-22", (decimal?)2m, (decimal?)11_250m, true), (linea.Referencia, linea.Cantidad, linea.CostoUnitario, linea.Cuadra));
    }

    [Fact]
    public void NumeroEnElRenglonSiguiente_ReferenciaPartidaYLineaQueNoCuadra()
    {
        var leida = Leer(
            ["Factura electrónica de venta", "No. SETT 4521",
             "Fecha de expedición: 5 de diciembre de 2026",
             "15400-PLM A02 Filtro original 3 20.000 60.000",
             "a-1 Filtro aceite 5 sin precio",
             "Total 60.000"],
            proveedor: new() { ["15400PLMA02"] = P3, ["A1"] = P1 });

        Assert.Equal(("SETT4521", new DateOnly(2026, 12, 5)), (leida.Numero, leida.Fecha));
        Assert.Equal(((Guid?)P3, "15400-PLM A02", (decimal?)3m, (decimal?)20_000m), (leida.Lineas[0].ProductoId, leida.Lineas[0].Referencia, leida.Lineas[0].Cantidad, leida.Lineas[0].CostoUnitario));
        Assert.Equal(((Guid?)P1, (decimal?)5m, (decimal?)null, false), (leida.Lineas[1].ProductoId, leida.Lineas[1].Cantidad, leida.Lineas[1].CostoUnitario, leida.Lineas[1].Cuadra));
        Assert.Contains(leida.Advertencias, a => a.Contains("Renglón 5", StringComparison.Ordinal));
    }

    [Fact]
    public void SinTexto_AvisaQueParecescaneado()
    {
        var leida = InterpreteFactura.Interpretar(new TextoPdf(1, []), new Dictionary<string, Guid>(), new Dictionary<string, Guid>());
        Assert.Empty(leida.Lineas);
        Assert.Contains("escaneado", Assert.Single(leida.Advertencias), StringComparison.Ordinal);
    }

    private static FacturaLeida Leer(string[] renglones, Dictionary<string, Guid>? proveedor = null, Dictionary<string, Guid>? propias = null) =>
        InterpreteFactura.Interpretar(new TextoPdf(1, renglones), proveedor ?? [], propias ?? []);
}

/// <summary>RF-COM-08 a 12, RN-27, RN-29, RN-30: recepción cargando la factura PDF del proveedor.</summary>
public sealed class FacturaPdfTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FacturaPdf_LeeCruzaQuedaEnRevisionYAlGuardarRecuerdaLaReferencia()
    {
        using var client = await ClienteDuenoAsync();
        var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Distribuidora Andes", "PRV-A");
        var p1 = await ProductoAsync(client, "FAC-1", 2_000m, 1_000m, new { proveedorId = proveedor, referenciaProveedor = "a-1", costo = 1_000m });
        var p3 = await ProductoAsync(client, "FAC-3", 1_500m, 800m, null);
        var p5 = await ProductoAsync(client, "FAC-5", 30_000m, 14_000m, null);
        var pdf = FacturaAndes("FE-2045", ("a-1", "Filtro aceite", "10", "1.250,00", "12.500,00"),
            ("FAC-3", "Pastillas freno", "2", "900", "1.800"), ("XZ-900", "Bujia iridium", "4", "15.000", "60.000"));

        var recepcion = await CargarAsync(client, proveedor, pdf, "factura-andes.pdf");

        Assert.Equal(("en_revision", "factura_pdf", "FE-2045", (DateOnly?)new DateOnly(2026, 12, 10), (decimal?)88_417m, "factura-andes.pdf"),
            (recepcion.Estado, recepcion.Origen, recepcion.NumeroFacturaProveedor, recepcion.FechaFactura, recepcion.TotalFactura, recepcion.ArchivoNombre));
        Assert.Empty(recepcion.AdvertenciasLectura);
        Assert.Collection(recepcion.Lineas,
            l => Assert.Equal(((Guid?)p1, 10m, 1_250m, (decimal?)2_000m), (l.ProductoId, l.Cantidad, l.CostoUnitario, l.PrecioVentaAnterior)),
            l => Assert.Equal(((Guid?)p3, 2m, 900m), (l.ProductoId, l.Cantidad, l.CostoUnitario)),
            l => Assert.Equal(((Guid?)null, "XZ-900", "Bujia iridium", 4m, 15_000m), (l.ProductoId, l.ReferenciaProveedor, l.DescripcionFactura, l.Cantidad, l.CostoUnitario)));

        // RN-27: en revisión no cambia el stock; con una línea sin producto no se puede guardar.
        Assert.Equal(0m, await StockAsync(client, p1));
        await AssertProblemaAsync(await client.PostAsync($"/api/v1/compras/recepciones/{recepcion.Id}/confirmar", null, Ct),
            HttpStatusCode.Conflict, "recepcion.estado");

        // RF-COM-11: el empleado asocia la bujía a FAC-5 y valida su precio de venta.
        var revision = await client.PutAsJsonAsync($"/api/v1/compras/recepciones/{recepcion.Id}", new
        {
            numeroFacturaProveedor = recepcion.NumeroFacturaProveedor, fechaFactura = recepcion.FechaFactura, totalFactura = recepcion.TotalFactura,
            lineas = new object[]
            {
                new { productoId = p1, cantidad = 10m, costoUnitario = 1_250m, referenciaProveedor = "a-1" },
                new { productoId = p3, cantidad = 2m, costoUnitario = 900m, referenciaProveedor = "FAC-3" },
                new { productoId = p5, cantidad = 4m, costoUnitario = 15_000m, referenciaProveedor = "XZ-900", precioVentaNuevo = 32_000m,
                      descripcionFactura = "Bujia iridium" },
            },
        }, Ct);
        Assert.True(revision.StatusCode == HttpStatusCode.OK, await revision.Content.ReadAsStringAsync(Ct));

        var confirmada = await client.PostAsync($"/api/v1/compras/recepciones/{recepcion.Id}/confirmar", null, Ct);
        Assert.True(confirmada.StatusCode == HttpStatusCode.OK, await confirmada.Content.ReadAsStringAsync(Ct));
        Assert.Equal((10m, 4m), (await StockAsync(client, p1), await StockAsync(client, p5)));

        // RF-COM-07: el pago agendado es el total de la factura (con IVA), no la suma de costos.
        var obligaciones = await client.GetFromJsonAsync<List<ObligacionCalendarioDto>>($"/api/v1/calendario/obligaciones?proveedorId={proveedor}", Ct);
        Assert.Equal(88_417m, Assert.Single(obligaciones!).MontoEstimado);

        // RF-COM-12: el PDF original queda guardado.
        var descarga = await client.GetAsync($"/api/v1/compras/recepciones/{recepcion.Id}/factura-pdf", Ct);
        Assert.Equal("application/pdf", descarga.Content.Headers.ContentType?.MediaType);
        Assert.Equal(pdf, await descarga.Content.ReadAsByteArrayAsync(Ct));

        // RN-29: ni el mismo archivo ni otra copia con el mismo número se cargan dos veces.
        await AssertProblemaAsync(await SubirAsync(client, proveedor, pdf, "otra-vez.pdf"), HttpStatusCode.Conflict, "recepcion.archivo_duplicado");
        var copia = FacturaAndes("FE-2045", ("a-1", "Filtro aceite", "1", "1.250,00", "1.250,00"));
        await AssertProblemaAsync(await SubirAsync(client, proveedor, copia, "copia.pdf"), HttpStatusCode.Conflict, "recepcion.factura_duplicada");

        // RF-COM-11: en la próxima factura la bujía se reconoce sola por la referencia del proveedor.
        var siguiente = await CargarAsync(client, proveedor, FacturaAndes("FE-2046", ("XZ-900", "Bujia iridium", "2", "15.000", "30.000")), "fe-2046.pdf");
        var linea = Assert.Single(siguiente.Lineas);
        Assert.Equal(((Guid?)p5, (decimal?)32_000m), (linea.ProductoId, linea.PrecioVentaAnterior));
    }

    [Fact]
    public async Task FacturaPdf_EscaneadaQuedaSinLineasYNoAceptaOtrosArchivos()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var client = await ClienteDuenoAsync(empresa);
        var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Bodega Central", "045");
        var producto = await ProductoAsync(client, "ESC-1", 5_000m, 2_000m, null);

        await AssertProblemaAsync(await SubirAsync(client, proveedor, Encoding.UTF8.GetBytes("no soy un pdf"), "factura.pdf"),
            HttpStatusCode.BadRequest, "recepcion.archivo");
        await AssertProblemaAsync(await SubirAsync(client, Guid.NewGuid(), PdfSinTexto(), "escaneada.pdf"),
            HttpStatusCode.NotFound, "proveedor.no_encontrado");

        // Una foto o un escaneo no traen texto: la recepción queda con el PDF y sin líneas, para escribirlas a mano.
        var escaneada = await CargarAsync(client, proveedor, PdfSinTexto(), "escaneada.pdf");
        Assert.Empty(escaneada.Lineas);
        Assert.Contains(escaneada.AdvertenciasLectura, a => a.Contains("escaneado", StringComparison.Ordinal));
        var revision = await client.PutAsJsonAsync($"/api/v1/compras/recepciones/{escaneada.Id}", new
        {
            numeroFacturaProveedor = "B-1", totalFactura = 11_900m,
            lineas = new[] { new { productoId = producto, cantidad = 5m, costoUnitario = 2_000m } },
        }, Ct);
        var revisada = (await revision.Content.ReadFromJsonAsync<RecepcionPdfDto>(Ct))!;
        Assert.Equal(("B-1", 10_000m, (decimal?)11_900m, "factura_pdf"), (revisada.NumeroFacturaProveedor, revisada.Total, revisada.TotalFactura, revisada.Origen));

        // Otra empresa no ve la recepción ni su PDF.
        var otra = await fixture.CrearEmpresaAsync("Otra", Ct);
        using var clienteOtra = await ClienteDuenoAsync(otra);
        Assert.Equal(HttpStatusCode.NotFound, (await clienteOtra.GetAsync($"/api/v1/compras/recepciones/{escaneada.Id}/factura-pdf", Ct)).StatusCode);
    }

    // ---------- Ayudas ----------

    /// <summary>
    /// Factura como la arma un programa contable: encabezado, tabla en columnas y totales. Sin tildes:
    /// la fuente básica del PDF de prueba no las trae (las tildes se prueban en InterpreteFacturaTests).
    /// </summary>
    private static byte[] FacturaAndes(string numero, params (string Ref, string Descripcion, string Cant, string Unitario, string Total)[] lineas)
    {
        var renglones = new List<(double X, string Texto)[]>
        {
            new[] { (50d, "Distribuidora Andes S.A.S."), (350d, "NIT 900.123.456-7") },
            new[] { (50d, $"FACTURA ELECTRONICA DE VENTA No. {numero}") },
            new[] { (50d, "Fecha de emision: 10/12/2026"), (300d, "Fecha de vencimiento: 08/02/2027") },
            new[] { (50d, "Codigo"), (120d, "Descripcion"), (300d, "Cant."), (360d, "Vr. Unitario"), (460d, "Vr. Total") },
        };
        renglones.AddRange(lineas.Select(l => new[] { (50d, l.Ref), (120d, l.Descripcion), (300d, l.Cant), (360d, l.Unitario), (460d, l.Total) }));
        var subtotal = lineas.Sum(l => decimal.Parse(l.Total.Replace(".", "", StringComparison.Ordinal).Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture));
        var iva = decimal.Round(subtotal * 0.19m, 0);
        renglones.Add([(360d, "SUBTOTAL"), (460d, Pesos(subtotal))]);
        renglones.Add([(360d, "IVA 19%"), (460d, Pesos(iva))]);
        renglones.Add([(360d, "TOTAL A PAGAR"), (460d, Pesos(subtotal + iva))]);
        return Pdf(renglones);
    }

    private static string Pesos(decimal valor) =>
        valor.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', '.');

    private static byte[] Pdf(IEnumerable<(double X, string Texto)[]> renglones)
    {
        var builder = new PdfDocumentBuilder();
        var pagina = builder.AddPage(PageSize.Letter);
        var fuente = builder.AddStandard14Font(Standard14Font.Helvetica);
        var y = 740d;
        foreach (var renglon in renglones)
        {
            foreach (var (x, texto) in renglon) pagina.AddText(texto, 10, new PdfPoint(x, y), fuente);
            y -= 18;
        }
        return builder.Build();
    }

    /// <summary>Como un escaneo: la página tiene dibujo pero no texto.</summary>
    private static byte[] PdfSinTexto()
    {
        var builder = new PdfDocumentBuilder();
        builder.AddPage(PageSize.Letter).DrawRectangle(new PdfPoint(50, 50), 300, 400);
        return builder.Build();
    }

    private static async Task<HttpResponseMessage> SubirAsync(HttpClient client, Guid proveedorId, byte[] pdf, string nombre)
    {
        using var form = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(pdf);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(archivo, "archivo", nombre);
        form.Add(new StringContent(proveedorId.ToString()), "proveedorId");
        return await client.PostAsync("/api/v1/compras/recepciones/factura-pdf", form, Ct);
    }

    private static async Task<RecepcionPdfDto> CargarAsync(HttpClient client, Guid proveedorId, byte[] pdf, string nombre)
    {
        var response = await SubirAsync(client, proveedorId, pdf, nombre);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<RecepcionPdfDto>(Ct))!;
    }

    private static async Task<Guid> ProductoAsync(HttpClient client, string referencia, decimal precio, decimal costo, object? proveedor) =>
        (await CatalogoTests.CrearProductoAsync(client, new
        {
            referencia, nombre = $"Producto {referencia}", precioVenta = precio, costo,
            proveedores = proveedor is null ? [] : new[] { proveedor },
        })).Id;

    private static async Task<decimal> StockAsync(HttpClient client, Guid productoId) =>
        (await client.SeccionAsync<ExistenciasProductoDto>($"/api/v1/productos/{productoId}/ficha", "existencias", Ct))!.Total;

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

public sealed record RecepcionPdfLineaDto(
    Guid? ProductoId, string? ReferenciaProveedor, string? DescripcionFactura, decimal Cantidad, decimal CostoUnitario, decimal? PrecioVentaAnterior);

public sealed record RecepcionPdfDto(
    Guid Id, string Estado, string Origen, string? NumeroFacturaProveedor, DateOnly? FechaFactura, decimal Total, decimal? TotalFactura,
    string? ArchivoNombre, List<string> AdvertenciasLectura, List<RecepcionPdfLineaDto> Lineas);
