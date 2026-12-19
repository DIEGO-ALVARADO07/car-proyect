using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.IntegrationTests;

/// <summary>RF-IMP-01 a 13: plantilla, vista previa, duplicadas, confirmación, reporte y bandeja de pendientes.</summary>
public sealed class ImportacionTests(ApiFixture fixture)
{
    private static readonly int[] FilaSeis = [6];
    private static readonly int[] FilaSiete = [7];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Plantilla_TraeColumnasDeLaIndustriaInstruccionesYEjemplos()
    {
        using var client = await ClienteDuenoAsync();

        var response = await client.GetAsync("/api/v1/importaciones/plantilla", Ct);
        using var libro = new XLWorkbook(await response.Content.ReadAsStreamAsync(Ct));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["Productos", "Instrucciones", "Ejemplos"], libro.Worksheets.Select(h => h.Name));
        var encabezados = libro.Worksheet("Productos").Row(1).CellsUsed().Select(c => c.GetString()).ToList();
        Assert.Contains("Referencia", encabezados);
        Assert.Contains("Precio venta", encabezados);
        Assert.Contains("Referencia OEM", encabezados); // atributo de la plantilla de repuestos
        Assert.Contains("Lado", encabezados);
        Assert.False(libro.Worksheet("Productos").Row(2).CellsUsed().Any()); // la hoja de datos va vacía
    }

    [Fact]
    public async Task FlujoCompleto_VistaPreviaDuplicadasConfirmacionYReporte()
    {
        using var client = await ClienteDuenoAsync();
        await CrearProveedorConCodigoAsync(client, "Autopartes XY", "045");
        var existente = await CatalogoTests.CrearProductoAsync(client, new { referencia = "EXIST-1", nombre = "Viejo", precioVenta = 5000m });
        await client.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = existente.Id, cantidadFinal = 5, motivo = "Conteo" }, Ct);

        // Excel propio del cliente: encabezados distintos a la plantilla.
        var archivo = Excel(["Código", "Producto", "Categoria", "Marca", "Costo", "Precio", "Stock", "Proveedor", "Lado"],
            ["A-1", "Pastillas delanteras", "Frenos", "Bosch", "75.000", "$ 120.000", 8, "045", "izquierdo"], // fila 2: ok
            ["A-2", "Filtro de aceite", null, null, null, null, 3, "Desconocido", null],                       // 3: pendiente
            [null, "Correa de repartición", "Motor", null, 30000, 52000, 2, "autopartes xy", null],            // 4: sin referencia, completa (ok)
            [null, null, null, null, null, null, 5, null, null],                                              // 5: error
            ["exist-1", "Nombre nuevo", null, null, null, null, 12, null, null],                              // 6: ya existe
            ["A-1", "Pastillas otra vez", null, null, null, null, 1, null, null],                             // 7: repetida en el archivo
            ["A-3", "Bujía", null, null, null, null, "abc", null, "Arriba"]);                                 // 8: cantidad y lado malos

        var vista = await SubirAsync(client, archivo, "inventario.xlsx");

        Assert.Equal("vista_previa", vista.Estado);
        Assert.Equal((7, 2, 2, 2, 1), (vista.TotalFilas, vista.FilasOk, vista.FilasPendientes, vista.FilasDuplicadas, vista.FilasError));
        Assert.Equal(["Desconocido"], vista.ProveedoresNoEncontrados);
        Assert.Contains("atributo:lado", vista.ColumnasReconocidas);

        var filas = await FilasAsync(client, vista.Id, "");
        var a1 = filas.Single(f => f.NumeroFila == 2);
        Assert.Equal(120000m, a1.Datos.GetProperty("precioVenta").GetDecimal());
        Assert.Equal(75000m, a1.Datos.GetProperty("costo").GetDecimal());
        Assert.Equal("Izquierdo", a1.Datos.GetProperty("atributos").GetProperty("lado").GetString());
        Assert.StartsWith("SINREF-", filas.Single(f => f.NumeroFila == 4).Datos.GetProperty("referencia").GetString());
        Assert.Equal("omitir", filas.Single(f => f.NumeroFila == 6).AccionDuplicado);
        Assert.Contains(filas.Single(f => f.NumeroFila == 7).Observaciones, o => o.Contains("fila 2", StringComparison.Ordinal));
        Assert.Contains(filas.Single(f => f.NumeroFila == 8).Observaciones, o => o.Contains("no se cargará stock", StringComparison.Ordinal));

        // RF-IMP-07: se crea el proveedor que faltaba y se revalida.
        await CatalogoTests.CrearProveedorAsync(client, "Desconocido");
        var revalidada = await PostAsync<ImportacionDto>(client, $"/api/v1/importaciones/{vista.Id}/revalidar");
        Assert.Empty(revalidada.ProveedoresNoEncontrados);

        await PutAsync(client, $"/api/v1/importaciones/{vista.Id}/duplicados", new { accion = "actualizar", filas = FilaSeis });
        await PutAsync(client, $"/api/v1/importaciones/{vista.Id}/duplicados", new { accion = "crear_nuevo", filas = FilaSiete });

        var final = await PostAsync<ImportacionDto>(client, $"/api/v1/importaciones/{vista.Id}/confirmar");

        Assert.Equal("procesada", final.Estado);
        Assert.Equal(5, final.ProductosCreados);   // A-1, A-2, SINREF, A-3 y A-1-2
        Assert.Equal(1, final.ProductosActualizados); // EXIST-1
        Assert.Equal(0, final.FilasFallidas);

        var productoA1 = await ProductoAsync(client, "A-1");
        Assert.Equal("activo", productoA1.Estado);
        Assert.Equal(8m, productoA1.Stock);
        Assert.Equal("Frenos", productoA1.CategoriaNombre);
        Assert.Equal("Bosch", productoA1.MarcaNombre);
        Assert.Equal("Autopartes XY", productoA1.ProveedorPrincipalNombre);
        Assert.Equal("Izquierdo", productoA1.Atributos["lado"].GetString());

        var actualizado = await ProductoAsync(client, "EXIST-1");
        Assert.Equal("Nombre nuevo", actualizado.Nombre);
        Assert.Equal(5000m, actualizado.PrecioVenta); // la celda vacía no borra el precio
        Assert.Equal(12m, actualizado.Stock);         // el stock queda igual a la cantidad del archivo

        Assert.Equal("pendiente", (await ProductoAsync(client, "A-2")).Estado);
        Assert.Equal(0m, (await ProductoAsync(client, "A-3")).Stock);
        Assert.Equal(1m, (await ProductoAsync(client, "A-1-2")).Stock);

        var kardexA1 = await client.GetFromJsonAsync<PaginaDto<MovimientoDto>>($"/api/v1/productos/{productoA1.Id}/kardex", Ct);
        var carga = Assert.Single(kardexA1!.Items);
        Assert.Equal("carga_inicial", carga.Tipo);
        Assert.Equal("importacion", carga.DocumentoTipo);
        Assert.Equal(vista.Id, carga.DocumentoId);

        // RF-IMP-09: el reporte trae las filas que no estaban ok (3, 5, 6, 7 y 8).
        var reporte = await client.GetAsync($"/api/v1/importaciones/{vista.Id}/reporte", Ct);
        using var libro = new XLWorkbook(await reporte.Content.ReadAsStreamAsync(Ct));
        var hoja = libro.Worksheet(1);
        Assert.Equal([3, 5, 6, 7, 8], Enumerable.Range(2, 5).Select(f => (int)hoja.Cell(f, 1).GetDouble()));
        Assert.True(hoja.Cell(7, 1).IsEmpty());

        // No se puede confirmar dos veces.
        var otraVez = await client.PostAsync($"/api/v1/importaciones/{vista.Id}/confirmar", null, Ct);
        await AssertProblemaAsync(otraVez, HttpStatusCode.Conflict, "importacion.estado");
    }

    [Fact]
    public async Task Cancelada_NoGuardaNada()
    {
        using var client = await ClienteDuenoAsync();
        var vista = await SubirAsync(client, Excel(["Referencia", "Nombre"], ["CAN-1", "Producto"]), "a.xlsx");

        await PostAsync<ImportacionDto>(client, $"/api/v1/importaciones/{vista.Id}/cancelar");
        var confirmar = await client.PostAsync($"/api/v1/importaciones/{vista.Id}/confirmar", null, Ct);

        await AssertProblemaAsync(confirmar, HttpStatusCode.Conflict, "importacion.estado");
        var buscados = await client.GetFromJsonAsync<PaginaDto<ProductoDto>>("/api/v1/productos?buscar=CAN-1", Ct);
        Assert.Equal(0, buscados!.Total);
    }

    [Theory]
    [InlineData("inventario.csv", "importacion.archivo")]  // no es .xlsx
    [InlineData("dañado.xlsx", "importacion.archivo")]     // no se puede leer
    public async Task ArchivoInvalido_SeRechaza(string nombre, string codigo)
    {
        using var client = await ClienteDuenoAsync();
        using var contenido = MultipartArchivo("referencia;nombre\nX;Y"u8.ToArray(), nombre);

        var response = await client.PostAsync("/api/v1/importaciones", contenido, Ct);

        await AssertProblemaAsync(response, HttpStatusCode.BadRequest, codigo);
    }

    [Fact]
    public async Task SinColumnasConocidas_OSinFilas_SeRechaza()
    {
        using var client = await ClienteDuenoAsync();

        var desconocidas = await client.PostAsync("/api/v1/importaciones",
            MultipartArchivo(Excel(["Color", "Tamaño"], ["Rojo", "Grande"]), "x.xlsx"), Ct);
        var vacio = await client.PostAsync("/api/v1/importaciones",
            MultipartArchivo(Excel(["Referencia", "Nombre"]), "x.xlsx"), Ct);

        await AssertProblemaAsync(desconocidas, HttpStatusCode.BadRequest, "importacion.columnas");
        await AssertProblemaAsync(vacio, HttpStatusCode.BadRequest, "importacion.vacia");
    }

    [Fact]
    public async Task Vendedor_NoImporta()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword, Ct);
        using var vendedor = fixture.CrearCliente(tokens.AccessToken);

        var plantilla = await vendedor.GetAsync("/api/v1/importaciones/plantilla", Ct);
        var subir = await vendedor.PostAsync("/api/v1/importaciones",
            MultipartArchivo(Excel(["Referencia"], ["V-1"]), "v.xlsx"), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, plantilla.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, subir.StatusCode);
    }

    [Fact]
    public async Task BandejaPendientes_CompletarEnLoteLosActivaYBajaElContador()
    {
        using var client = await ClienteDuenoAsync();
        var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Proveedor");
        var frenos = await CatalogoTests.CrearCategoriaAsync(client, "Frenos", null);
        var p1 = await CatalogoTests.CrearProductoAsync(client, new { referencia = "PEN-1", nombre = "Uno" });
        var p2 = await CatalogoTests.CrearProductoAsync(client, new { referencia = "PEN-2", nombre = "Dos" });

        var antes = await client.GetFromJsonAsync<ResumenPendientesDto>("/api/v1/productos/pendientes/resumen", Ct);
        var lote = await client.PatchAsJsonAsync("/api/v1/productos/lote", new
        {
            productoIds = new[] { p1.Id, p2.Id }, categoriaId = frenos.Id, proveedorId = proveedor, precioVenta = 1000m, costo = 600m,
        }, Ct);
        var completos = await lote.Content.ReadFromJsonAsync<List<ProductoDto>>(Ct);
        var despues = await client.GetFromJsonAsync<ResumenPendientesDto>("/api/v1/productos/pendientes/resumen", Ct);
        var nombreEnLote = await client.PatchAsJsonAsync("/api/v1/productos/lote",
            new { productoIds = new[] { p1.Id, p2.Id }, nombre = "Igual" }, Ct);

        Assert.Equal(2, antes!.Total);
        Assert.Equal(2, antes.PorCampo["precio_venta"]);
        Assert.All(completos!, p => Assert.Equal("activo", p.Estado));
        Assert.Equal(0, despues!.Total);
        await AssertProblemaAsync(nombreEnLote, HttpStatusCode.BadRequest, "producto.lote");
    }

    [Fact]
    public async Task Rls_AislaLasImportaciones()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        foreach (var empresa in new[] { a, b })
        {
            using var client = await ClienteDuenoAsync(empresa);
            await SubirAsync(client, Excel(["Referencia", "Nombre"], ["R-1", "Producto"]), "r.xlsx");
        }

        await using var db = fixture.CrearImportacionDbContextApp(new TenantContextSistema(a.TenantId));
        var importaciones = await db.Importaciones.IgnoreQueryFilters().ToListAsync(Ct);
        var filas = await db.Filas.IgnoreQueryFilters().ToListAsync(Ct);

        Assert.NotEmpty(importaciones);
        Assert.All(importaciones, i => Assert.Equal(a.TenantId, i.TenantId));
        Assert.All(filas, f => Assert.Equal(a.TenantId, f.TenantId));
    }

    // ---------- Ayudantes ----------

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private static async Task CrearProveedorConCodigoAsync(HttpClient client, string nombre, string codigo) =>
        (await client.PostAsJsonAsync("/api/v1/proveedores", new { nombre, codigo }, Ct)).EnsureSuccessStatusCode();

    /// <summary>Excel en memoria: números como celdas numéricas y textos como texto.</summary>
    private static byte[] Excel(string[] encabezados, params object?[][] filas)
    {
        using var libro = new XLWorkbook();
        var hoja = libro.AddWorksheet("Hoja1");
        for (var c = 0; c < encabezados.Length; c++) hoja.Cell(1, c + 1).Value = encabezados[c];
        for (var f = 0; f < filas.Length; f++)
        {
            for (var c = 0; c < filas[f].Length; c++)
            {
                var celda = hoja.Cell(f + 2, c + 1);
                switch (filas[f][c])
                {
                    case null: break;
                    case int n: celda.Value = n; break;
                    case decimal d: celda.Value = d; break;
                    default: celda.Value = filas[f][c]!.ToString(); break;
                }
            }
        }
        using var memoria = new MemoryStream();
        libro.SaveAs(memoria);
        return memoria.ToArray();
    }

    private static MultipartFormDataContent MultipartArchivo(byte[] contenido, string nombre)
    {
        var archivo = new ByteArrayContent(contenido);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { archivo, "archivo", nombre } };
    }

    private static async Task<ImportacionDto> SubirAsync(HttpClient client, byte[] contenido, string nombre)
    {
        using var multipart = MultipartArchivo(contenido, nombre);
        var response = await client.PostAsync("/api/v1/importaciones", multipart, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportacionDto>(Ct))!;
    }

    private static async Task<List<FilaDto>> FilasAsync(HttpClient client, Guid id, string filtros) =>
        (await client.GetFromJsonAsync<PaginaDto<FilaDto>>($"/api/v1/importaciones/{id}/filas?tamano=100{filtros}", Ct))!.Items;

    private static async Task<T> PostAsync<T>(HttpClient client, string url)
    {
        var response = await client.PostAsync(url, null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task PutAsync(HttpClient client, string url, object cuerpo) =>
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(url, cuerpo, Ct)).StatusCode);

    private static async Task<ProductoDto> ProductoAsync(HttpClient client, string referencia)
    {
        var pagina = await client.GetFromJsonAsync<PaginaDto<ProductoDto>>(
            $"/api/v1/productos?buscar={Uri.EscapeDataString(referencia)}&tamano=50", Ct);
        return pagina!.Items.Single(p => p.Referencia == referencia);
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        Assert.Equal(estado, response.StatusCode);
        var problema = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(codigo, problema.GetProperty("code").GetString());
    }
}

public sealed record ImportacionDto(
    Guid Id, string NombreArchivo, string Estado, Guid SucursalId, int TotalFilas, int FilasOk, int FilasPendientes,
    int FilasDuplicadas, int FilasError, int ProductosCreados, int ProductosActualizados, int FilasOmitidas,
    int FilasFallidas, List<string> ColumnasReconocidas, List<string> ProveedoresNoEncontrados,
    DateTimeOffset CreadoEn, DateTimeOffset? ProcesadaEn);

public sealed record FilaDto(
    Guid Id, int NumeroFila, string Resultado, string? AccionDuplicado, Guid? ProductoExistenteId, JsonElement Datos,
    List<string> Observaciones, bool Procesada, Guid? ProductoId, string? EstadoProducto, string? ErrorProceso);

public sealed record ResumenPendientesDto(int Total, Dictionary<string, int> PorCampo);
