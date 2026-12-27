using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Archivos;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Inventario.IntegrationTests;

/// <summary>RF-VEN-10 y RNF-LEG-04: el detalle de la venta en PDF.</summary>
public sealed class DetalleVentaPdfTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pdf_TraeLoNecesarioParaFacturarYNoLosCostos()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos Ñandú", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa);
        using var vendedor = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa);
        var producto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "PDF-1", nombre = "Bujía de encendido año 2015", precioVenta = 45_500m, costo = 31_777m });
        (await dueno.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = 10m, motivo = "Inicial" }, Ct)).EnsureSuccessStatusCode();
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        var venta = await dueno.PostAsJsonAsync("/api/v1/ventas", new
        {
            cliente = new { tipoDocumento = "cc", numeroDocumento = "1020304050", nombre = "José Peña", telefono = "3001234567", autorizaDatos = true },
            lineas = new[] { new { productoId = producto.Id, cantidad = 1.5m } },
            pagos = new[] { new { metodoPago = "nequi", valor = 68_250m, referencia = "NQ-9" } },
        }, Ct);
        Assert.True(venta.StatusCode == HttpStatusCode.Created, await venta.Content.ReadAsStringAsync(Ct));
        var datos = await venta.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var url = $"/api/v1/ventas/{datos.GetProperty("id").GetGuid()}";

        var respuesta = await dueno.GetAsync($"{url}/pdf", Ct);
        var texto = Texto(await respuesta.Content.ReadAsByteArrayAsync(Ct));

        Assert.Equal("application/pdf", respuesta.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"venta-{datos.GetProperty("numero").GetString()}.pdf", respuesta.Content.Headers.ContentDisposition!.FileName);
        foreach (var esperado in new[] { "Repuestos Ñandú", datos.GetProperty("numero").GetString()!, "José Peña", "CC 1020304050", "PDF-1", "Bujía de",
            "1,5", "$45.500", "$68.250", "nequi", "no es una factura electrónica" }) Assert.Contains(esperado, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("31.777", texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await vendedor.GetAsync($"{url}/pdf", Ct)).StatusCode); // la venta es de otro

        (await dueno.PostAsJsonAsync($"{url}/anular", new { motivo = "Se equivocó de producto" }, Ct)).EnsureSuccessStatusCode();
        Assert.Contains("VENTA ANULADA. Motivo: Se equivocó", Texto(await dueno.GetByteArrayAsync($"{url}/pdf", Ct)), StringComparison.Ordinal);
    }

    [Fact]
    public void Pdf_ConMuchasLineasSigueEnOtraPaginaSinPerderNinguna()
    {
        var filas = Enumerable.Range(1, 120).Select(i => (IReadOnlyList<string>)[$"REF-{i:000}", "Descripción larga que ocupa más de un renglón de la columna 😀", "1"]).ToList();
        var pdf = new GeneradorPdf().Documento(new DocumentoPdf(["Negocio"], "Título", [("Dato", "Valor")], [],
            [new("Referencia", 1), new("Descripción", 1), new("Cant.", 1, true)], filas, [("Total", "$1")], ["Nota final"]));

        using var documento = PdfDocument.Open(pdf);
        var paginas = documento.GetPages().ToList();
        Assert.True(paginas.Count > 1);
        Assert.All(paginas, p => Assert.All(p.Letters, l => Assert.InRange(l.Location.Y, 40, p.Height)));
        Assert.All(paginas, p => Assert.Contains("Referencia", Palabras(p), StringComparison.Ordinal)); // repite los títulos
        var texto = string.Join(' ', paginas.Select(Palabras));
        Assert.All(filas, f => Assert.Contains(f[0], texto, StringComparison.Ordinal));
        Assert.Contains("Nota final", texto, StringComparison.Ordinal);
    }

    private static string Texto(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return string.Join(' ', documento.GetPages().Select(Palabras));
    }

    private static string Palabras(Page pagina) => string.Join(' ', pagina.GetWords().Select(w => w.Text));

    private async Task<HttpClient> ClienteAsync(string email, EmpresaPrueba empresa) =>
        fixture.CrearCliente((await fixture.LoginAsync(email, empresa.DuenoPassword, Ct)).AccessToken);
}
