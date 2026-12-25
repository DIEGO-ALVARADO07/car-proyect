using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>
/// Ataques contra la API real (ver docs/seguridad/2026-12-24-revision-seguridad.md): datos de más en el
/// cuerpo, respuestas que cuentan de más, archivos disfrazados y conexión a la base con el administrador.
/// </summary>
public sealed class SeguridadTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- Datos de más en la petición ----------

    /// <summary>Valores que decide el servidor: si uno aparece en una petición, el cliente podría fijarlo.</summary>
    private static readonly HashSet<string> SoloServidor = new(StringComparer.OrdinalIgnoreCase)
    {
        "TenantId", "EmpresaId", "UsuarioId", "VendedorId", "CreadoPor", "RegistradoPor", "RecibidoPor", "SolicitadoPor", "ResueltoPor",
        "CreadoEn", "ActualizadoEn", "FechaAutorizacion", "Numero", "Total", "Subtotal", "Saldo", "SaldoResultante", "PrecioUnitario",
        "CostoTotal", "Margen", "CostoPromedio", "EsSuperAdmin", "EsSistema", "PasswordHash", "TokenHash", "Permisos", "EfectivoEsperado",
        "SesionCajaId", "ArchivoClave", "Sha256", "VerCostos", "PuedeVerCostos", "VerTodas",
    };

    [Fact]
    public void Peticiones_NingunaRecibeUnDatoQuePoneElServidor()
    {
        var cuerpos = fixture.Servicios.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(e => (Ruta: (e as RouteEndpoint)?.RoutePattern.RawText, Tipo: e.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType))
            .Where(x => x.Tipo is not null && x.Tipo != typeof(IFormFile)).ToList();
        Assert.True(cuerpos.Count > 40, $"Solo se encontraron {cuerpos.Count} peticiones con cuerpo.");

        var malas = cuerpos.SelectMany(x => Propiedades(x.Tipo!, []).Where(SoloServidor.Contains).Select(p => $"{x.Ruta}: {p}")).Distinct().ToList();

        Assert.True(malas.Count == 0, string.Join(Environment.NewLine, malas));
    }

    [Fact]
    public async Task DatosDeMas_NoCambianEmpresaPrecioVendedorNiCredito()
    {
        var (empresa, dueno, vendedor, vendedorId) = await EquipoAsync();
        var otra = await fixture.CrearEmpresaAsync("Otra", Ct);
        using var _ = dueno;
        using var __ = vendedor;
        var producto = await ProductoAsync(dueno, "SEG-1", 10_000m, 10);
        await AbrirCajaAsync(vendedor);

        var cliente = await vendedor.PostAsJsonAsync("/api/v1/clientes", new
        {
            tipoDocumento = "cc", numeroDocumento = "1020304050", nombre = "Ana", autorizaDatos = true, autorizaWhatsapp = false,
            tenantId = otra.TenantId, creditoHabilitado = true, cupoCredito = 99_000_000m, creditoHabilitadoEn = DateTimeOffset.UtcNow, id = Guid.Empty,
        }, Ct);
        var creado = await cliente.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(HttpStatusCode.Created, cliente.StatusCode);
        Assert.False(creado.GetProperty("creditoHabilitado").GetBoolean());
        Assert.Equal(0m, creado.GetProperty("cupoCredito").GetDecimal());
        Assert.NotEqual(Guid.Empty, creado.GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await dueno.GetAsync($"/api/v1/clientes/{creado.GetProperty("id").GetGuid()}", Ct)).StatusCode);

        var respuesta = await vendedor.PostAsJsonAsync("/api/v1/ventas", new
        {
            tenantId = otra.TenantId, sucursalId = otra.SucursalId, vendedorId = Guid.NewGuid(), total = 1m, numero = "V-1", descuentoLibre = true,
            lineas = new[] { new { productoId = producto, cantidad = 1m, precioUnitario = 1m, costoUnitario = 0m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 10_000m } },
        }, Ct);
        Assert.True(respuesta.StatusCode == HttpStatusCode.Created, await respuesta.Content.ReadAsStringAsync(Ct));
        var venta = await respuesta.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(10_000m, venta.GetProperty("total").GetDecimal());
        Assert.Equal(vendedorId, venta.GetProperty("vendedorId").GetGuid());
        Assert.Equal(empresa.SucursalId, venta.GetProperty("sucursalId").GetGuid());
    }

    [Fact]
    public async Task Usuarios_ElDuenoNoCreaUnSuperAdmin()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        foreach (var rol in new[] { "SuperAdmin", "SUPER_ADMIN" })
        {
            var response = await dueno.PostAsJsonAsync("/api/v1/usuarios",
                new { nombre = "X", email = $"x.{Guid.NewGuid():N}@pruebas.test", rol, esSuperAdmin = true }, Ct);
            await AssertProblemaAsync(response, HttpStatusCode.BadRequest, "usuarios.rol_invalido");
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await dueno.GetAsync("/api/v1/admin/empresas", Ct)).StatusCode);
    }

    // ---------- Respuestas que cuentan de más ----------

    [Fact]
    public async Task Respuestas_ElVendedorNoRecibeCostosNiMargenes()
    {
        var (_, dueno, vendedor, _) = await EquipoAsync();
        using var _d = dueno;
        using var _v = vendedor;
        var producto = await ProductoAsync(dueno, "SEG-2", 10_000m, 10);
        await AbrirCajaAsync(vendedor);
        var venta = await VenderAsync(vendedor, producto, 10_000m);

        foreach (var ruta in new[]
        {
            "/api/v1/productos", $"/api/v1/productos/{producto}", "/api/v1/productos/buscar?q=SEG-2", $"/api/v1/productos/{producto}/kardex",
            $"/api/v1/productos/{producto}/proveedores", "/api/v1/ventas", $"/api/v1/ventas/{venta}", "/api/v1/cartera/creditos", "/api/v1/caja/sesiones",
        })
        {
            var respuesta = await vendedor.GetAsync(ruta, Ct);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(Ct);
            Assert.True(respuesta.IsSuccessStatusCode, $"{ruta}: {cuerpo}");
            var filtrados = Valores(JsonDocument.Parse(cuerpo).RootElement)
                .Where(v => (v.Nombre.Contains("costo", StringComparison.OrdinalIgnoreCase) || v.Nombre.Contains("margen", StringComparison.OrdinalIgnoreCase))
                    && v.Valor.ValueKind != JsonValueKind.Null).ToList();
            Assert.True(filtrados.Count == 0, $"{ruta} entrega {string.Join(", ", filtrados)}");
        }
    }

    [Fact]
    public async Task Devoluciones_ElVendedorNoVeLasDeVentasAjenas()
    {
        var (_, dueno, vendedor, _) = await EquipoAsync();
        using var _d = dueno;
        using var _v = vendedor;
        var producto = await ProductoAsync(dueno, "SEG-3", 10_000m, 10);
        await AbrirCajaAsync(dueno);
        await AbrirCajaAsync(vendedor);
        var ajena = await VenderAsync(dueno, producto, 10_000m);
        var propia = await VenderAsync(vendedor, producto, 10_000m);

        await AssertProblemaAsync(await vendedor.GetAsync($"/api/v1/ventas/{ajena}/devoluciones", Ct), HttpStatusCode.NotFound, "venta.no_encontrada");
        Assert.Equal(HttpStatusCode.OK, (await vendedor.GetAsync($"/api/v1/ventas/{propia}/devoluciones", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await dueno.GetAsync($"/api/v1/ventas/{propia}/devoluciones", Ct)).StatusCode);
    }

    [Fact]
    public async Task Login_LaCuentaBloqueadaRespondeIgualQueUnCorreoQueNoExiste()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var client = fixture.CrearCliente();
        async Task<string> EntrarAsync(string email)
        {
            var r = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Errada12345" }, Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
            var json = await r.Content.ReadFromJsonAsync<JsonElement>(Ct);
            return $"{json.GetProperty("code").GetString()}|{json.GetProperty("title").GetString()}";
        }

        for (var i = 0; i < 6; i++) await EntrarAsync(empresa.DuenoEmail);

        Assert.Equal(await EntrarAsync($"nadie.{Guid.NewGuid():N}@pruebas.test"), await EntrarAsync(empresa.DuenoEmail));
    }

    [Fact]
    public async Task Respuestas_LlevanEncabezadosDeSeguridadYNoSeGuardanEnCache()
    {
        using var client = fixture.CrearCliente();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "nadie@pruebas.test", password = "x" }, Ct);

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Error_CuerpoMalFormadoNoMuestraDetallesInternos()
    {
        using var client = fixture.CrearCliente();
        using var malo = new StringContent("{\"email\": 5, ", Encoding.UTF8, "application/json");
        var response = await client.PostAsync("/api/v1/auth/login", malo, Ct);
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        foreach (var pista in new[] { "Exception", "   at ", "Inventario.", "System.", "Npgsql" })
            Assert.DoesNotContain(pista, cuerpo, StringComparison.Ordinal);
    }

    // ---------- Archivos ----------

    [Theory]
    [InlineData("archivo.php.xlsm")]
    [InlineData("archivo.php.xlsx")]
    [InlineData("archivo.xlsm")]
    [InlineData("archivo.exe.xlsx")]
    [InlineData("archivo.php\0.xlsx")]
    [InlineData("archivo\u202Ephp.xlsx")]
    [InlineData("../../archivo.aspx.xlsx")]
    public async Task Excel_NombreDisfrazadoSeRechazaEnImportacionYConteo(string nombre)
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var excel = Excel();

        await AssertProblemaAsync(await SubirAsync(dueno, "/api/v1/importaciones", excel, nombre), HttpStatusCode.BadRequest, "importacion.archivo");
        await AssertProblemaAsync(await SubirAsync(dueno, await RutaConteoAsync(dueno), excel, nombre), HttpStatusCode.BadRequest, "excel.archivo");
    }

    [Fact]
    public async Task Excel_ContenidoPeligrosoSeRechazaAunqueElNombreSeaBueno()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var conteo = await RutaConteoAsync(dueno);
        var casos = new Dictionary<string, byte[]>
        {
            ["php"] = "<?php system($_GET['c']); ?>"u8.ToArray(),
            ["ejecutable"] = [.. "MZ"u8.ToArray(), .. new byte[600]],
            ["zip cualquiera"] = Zip(("nota.txt", "hola"u8.ToArray())),
            ["con macros"] = ConPieza(Excel(), "xl/vbaProject.bin", [1, 2, 3]),
            ["con objeto incrustado"] = ConPieza(Excel(), "xl/embeddings/oleObject1.bin", [1, 2, 3]),
            ["con script"] = ConPieza(Excel(), "xl/shell.php", "<?php ?>"u8.ToArray()),
            ["con ruta"] = ConPieza(Excel(), "../../fuera.xml", "x"u8.ToArray()),
            ["bomba zip"] = ConPieza(Excel(), "xl/worksheets/sheet9.xml", new byte[150 * 1024 * 1024]),
        };

        foreach (var (caso, contenido) in casos)
        {
            var importacion = await SubirAsync(dueno, "/api/v1/importaciones", contenido, "inventario.xlsx");
            Assert.True(importacion.StatusCode == HttpStatusCode.BadRequest, $"importación, {caso}: {importacion.StatusCode}");
            await AssertProblemaAsync(importacion, HttpStatusCode.BadRequest, "importacion.archivo");
            var subida = await SubirAsync(dueno, conteo, contenido, "conteo.xlsx");
            Assert.True(subida.StatusCode == HttpStatusCode.BadRequest, $"conteo, {caso}: {subida.StatusCode}");
        }
    }

    [Fact]
    public async Task Excel_NormalConPuntosEnElNombreSiEntra()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        foreach (var nombre in new[] { "Inventario dic. 2026.xlsx", "lista v1.2.xlsx", "INVENTARIO.XLSX", "precios 24.12.2026 (1).xlsx" })
        {
            var response = await SubirAsync(dueno, "/api/v1/importaciones", Excel(), nombre);
            Assert.True(response.StatusCode == HttpStatusCode.Created, $"{nombre}: {await response.Content.ReadAsStringAsync(Ct)}");
        }
    }

    [Fact]
    public async Task Archivos_ElLimitePorMinutoFrenaLasCargasSeguidas()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var estados = new List<HttpStatusCode>();
        // El límite es de 20 por minuto y la ventana puede cambiar en medio: con 41 siempre hay un rechazo.
        for (var i = 0; i < 41; i++) estados.Add((await SubirAsync(dueno, "/api/v1/importaciones", [1], "a.xlsx")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, estados[0]);
        Assert.Contains(HttpStatusCode.TooManyRequests, estados);
        Assert.Equal(HttpStatusCode.OK, (await dueno.GetAsync("/api/v1/productos", Ct)).StatusCode);
    }

    [Theory]
    [InlineData("factura.php")]
    [InlineData("factura.php.pdf")]
    [InlineData("factura.pdf.exe")]
    public async Task Pdf_NombreDisfrazadoSeRechaza(string nombre)
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var proveedor = await CatalogoTests.CrearProveedorAsync(dueno, "Proveedor");
        var contenido = Encoding.ASCII.GetBytes($"%PDF-1.4\n{Guid.NewGuid()}");

        var response = await SubirAsync(dueno, "/api/v1/compras/recepciones/factura-pdf", contenido, nombre, ("proveedorId", proveedor.ToString()));

        await AssertProblemaAsync(response, HttpStatusCode.BadRequest, "recepcion.archivo");
        Assert.Contains("nombre", await response.Content.ReadAsStringAsync(Ct), StringComparison.OrdinalIgnoreCase);
    }

    // ---------- Base de datos ----------

    [Fact]
    public async Task BaseDeDatos_LaApiNoArrancaConElAdministrador()
    {
        await using var admin = NpgsqlDataSource.Create(fixture.AdminConnectionString);
        await using var app = NpgsqlDataSource.Create(fixture.AppConnectionString);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => GuardiaBaseDatos.VerificarAsync(admin, Ct));
        Assert.Contains("inventario_app", error.Message, StringComparison.Ordinal);
        await GuardiaBaseDatos.VerificarAsync(app, Ct);
    }

    [Theory]
    [InlineData("CREATE TABLE intruso (id int)")]
    [InlineData("CREATE ROLE intruso SUPERUSER")]
    [InlineData("ALTER TABLE usuarios DISABLE ROW LEVEL SECURITY")]
    [InlineData("SET ROLE postgres")]
    [InlineData("SELECT pg_read_file('/etc/passwd')")]
    [InlineData("COPY planes TO PROGRAM 'id'")]
    [InlineData("DELETE FROM auditoria")]
    [InlineData("UPDATE rol_permisos SET permiso_id = permiso_id")]
    [InlineData("INSERT INTO rol_permisos SELECT * FROM rol_permisos")]
    [InlineData("DELETE FROM usuarios")]
    [InlineData("DELETE FROM tenants")]
    public async Task BaseDeDatos_ElUsuarioDeLaApiNoTienePermisosDeMas(string sql)
    {
        await using var app = NpgsqlDataSource.Create(fixture.AppConnectionString);
        await using var comando = app.CreateCommand(sql);

        var error = await Assert.ThrowsAsync<PostgresException>(() => comando.ExecuteNonQueryAsync(Ct));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    // ---------- Ayudas ----------

    private static IEnumerable<string> Propiedades(Type tipo, HashSet<Type> vistos)
    {
        tipo = Nullable.GetUnderlyingType(tipo) ?? tipo;
        if (tipo.IsGenericType)
        {
            foreach (var argumento in tipo.GetGenericArguments())
                foreach (var p in Propiedades(argumento, vistos)) yield return p;
            yield break;
        }
        if (tipo.IsEnum || tipo.Namespace?.StartsWith("Inventario", StringComparison.Ordinal) != true || !vistos.Add(tipo)) yield break;
        foreach (var propiedad in tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            yield return propiedad.Name;
            foreach (var p in Propiedades(propiedad.PropertyType, vistos)) yield return p;
        }
    }

    private static IEnumerable<(string Nombre, JsonElement Valor)> Valores(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Array)
        {
            foreach (var v in e.EnumerateArray().SelectMany(Valores)) yield return v;
        }
        else if (e.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in e.EnumerateObject())
            {
                yield return (p.Name, p.Value);
                foreach (var v in Valores(p.Value)) yield return v;
            }
        }
    }

    private async Task<(EmpresaPrueba Empresa, HttpClient Dueno, HttpClient Vendedor, Guid VendedorId)> EquipoAsync()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var vendedor = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword);
        var id = (await vendedor.GetFromJsonAsync<JsonElement>("/api/v1/auth/yo", Ct)).GetProperty("id").GetGuid();
        return (empresa, dueno, vendedor, id);
    }

    private async Task<HttpClient> ClienteAsync(string email, string password) =>
        fixture.CrearCliente((await fixture.LoginAsync(email, password, Ct)).AccessToken);

    private static async Task<Guid> ProductoAsync(HttpClient client, string referencia, decimal precio, decimal stock)
    {
        var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Proveedor");
        var producto = await CatalogoTests.CrearProductoAsync(client, new
        {
            referencia, nombre = $"Producto {referencia}", precioVenta = precio, costo = precio * 0.6m,
            proveedores = new[] { new { proveedorId = proveedor, costo = precio * 0.6m, esPrincipal = true } },
        });
        (await client.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = stock, motivo = "Inicial" }, Ct))
            .EnsureSuccessStatusCode();
        return producto.Id;
    }

    private static async Task AbrirCajaAsync(HttpClient client) =>
        (await client.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();

    private static async Task<Guid> VenderAsync(HttpClient client, Guid producto, decimal valor)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", new
        {
            lineas = new[] { new { productoId = producto, cantidad = 1m } },
            pagos = new[] { new { metodoPago = "efectivo", valor } },
        }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static async Task<string> RutaConteoAsync(HttpClient dueno)
    {
        await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "SEG-C", nombre = "Contado" });
        var response = await dueno.PostAsJsonAsync("/api/v1/inventario/conteos", new { nombre = "Total", alcance = "total" }, Ct);
        response.EnsureSuccessStatusCode();
        return $"/api/v1/inventario/conteos/{(await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid()}/excel";
    }

    private static async Task<HttpResponseMessage> SubirAsync(
        HttpClient client, string ruta, byte[] contenido, string nombre, params (string Nombre, string Valor)[] campos)
    {
        // El encabezado se arma a mano: .NET no deja mandar nombres con caracteres de control, un atacante sí.
        using var form = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(contenido);
        archivo.Headers.TryAddWithoutValidation("Content-Disposition",
            $"form-data; name=\"archivo\"; filename=\"archivo\"; filename*=UTF-8''{Uri.EscapeDataString(nombre)}");
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(archivo);
        foreach (var (campo, valor) in campos) form.Add(new StringContent(valor), campo);
        return await client.PostAsync(ruta, form, Ct);
    }

    private static byte[] Excel()
    {
        using var libro = new XLWorkbook();
        var hoja = libro.AddWorksheet("Hoja1");
        (hoja.Cell(1, 1).Value, hoja.Cell(1, 2).Value, hoja.Cell(1, 3).Value) = ("Referencia", "Nombre", "Cantidad contada");
        (hoja.Cell(2, 1).Value, hoja.Cell(2, 2).Value, hoja.Cell(2, 3).Value) = ("SEG-C", "Contado", 1);
        using var memoria = new MemoryStream();
        libro.SaveAs(memoria);
        return memoria.ToArray();
    }

    private static byte[] Zip(params (string Nombre, byte[] Contenido)[] piezas)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (nombre, contenido) in piezas) Escribir(zip, nombre, contenido);
        return memoria.ToArray();
    }

    private static byte[] ConPieza(byte[] excel, string nombre, byte[] contenido)
    {
        using var memoria = new MemoryStream();
        memoria.Write(excel);
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Update, leaveOpen: true)) Escribir(zip, nombre, contenido);
        return memoria.ToArray();
    }

    private static void Escribir(ZipArchive zip, string nombre, byte[] contenido)
    {
        using var salida = zip.CreateEntry(nombre, CompressionLevel.Fastest).Open();
        salida.Write(contenido);
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == estado, $"{response.StatusCode}: {cuerpo}");
        Assert.Equal(codigo, JsonDocument.Parse(cuerpo).RootElement.GetProperty("code").GetString());
    }
}
