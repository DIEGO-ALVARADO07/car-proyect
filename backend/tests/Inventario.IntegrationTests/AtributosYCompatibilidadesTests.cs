using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-CAT-02 (atributos por plantilla), RF-CAT-03 (compatibilidades) y RF-CAT-04 (búsqueda).</summary>
public sealed class AtributosYCompatibilidadesTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Plantilla_DeRepuestosTraeSusAtributosYUsaCompatibilidad()
    {
        using var client = await ClienteDuenoAsync();

        var plantilla = await client.SeccionAsync<PlantillaDto>("/api/v1/catalogo/opciones", "plantilla", Ct);

        Assert.Equal("REPUESTOS_AUTO", plantilla!.Codigo);
        Assert.True(plantilla.UsaCompatibilidad);
        Assert.Equal(["referencia_oem", "referencias_alternas", "lado", "origen", "garantia_meses"],
            plantilla.Atributos.Select(a => a.Clave));
        var lado = plantilla.Atributos.Single(a => a.Clave == "lado");
        Assert.Equal("opcion", lado.Tipo);
        Assert.Contains("Izquierdo", lado.Opciones!);
    }

    [Fact]
    public async Task Atributos_SeNormalizanYAlEditarSinEnviarlosSeConservan()
    {
        using var client = await ClienteDuenoAsync();

        var producto = await CatalogoTests.CrearProductoAsync(client, new
        {
            referencia = "AT-1",
            atributos = new Dictionary<string, object>
            {
                ["referencia_oem"] = "  96549  ",
                ["lado"] = "izquierdo",
                ["garantia_meses"] = "6",
                ["referencias_alternas"] = "A1, B2, a1",
                ["origen"] = "",
            },
        });

        Assert.Equal("96549", producto.Atributos["referencia_oem"].GetString());
        Assert.Equal("Izquierdo", producto.Atributos["lado"].GetString()); // como está escrito en la plantilla
        Assert.Equal(6, producto.Atributos["garantia_meses"].GetDecimal());
        Assert.Equal(["A1", "B2"], producto.Atributos["referencias_alternas"].EnumerateArray().Select(e => e.GetString()));
        Assert.False(producto.Atributos.ContainsKey("origen")); // vacío = sin atributo

        var sinAtributos = await EditarAsync(client, producto.Id, new { referencia = "AT-1", nombre = "Filtro" });
        Assert.Equal(4, sinAtributos.Atributos.Count);

        var reemplazados = await EditarAsync(client, producto.Id,
            new { referencia = "AT-1", atributos = new { origen = "ORIGINAL" } });
        Assert.Equal(["origen"], reemplazados.Atributos.Keys);
        Assert.Equal("Original", reemplazados.Atributos["origen"].GetString());
    }

    [Theory]
    [InlineData("""{"color": "rojo"}""")]          // no existe en la plantilla
    [InlineData("""{"lado": "Arriba"}""")]         // no es una de las opciones
    [InlineData("""{"garantia_meses": "seis"}""")] // no es número
    [InlineData("""{"referencias_alternas": 5}""")] // no es lista
    public async Task Atributos_InvalidosSeRechazan(string atributos)
    {
        using var client = await ClienteDuenoAsync();

        var response = await client.PostAsJsonAsync("/api/v1/productos",
            new { referencia = "AT-X", atributos = JsonDocument.Parse(atributos).RootElement }, Ct);

        await AssertProblemaAsync(response, HttpStatusCode.BadRequest, "producto.datos");
    }

    [Fact]
    public async Task Compatibilidades_SeAgreganCorrigenYQuitan_SinRepetirVehiculo()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "PF-1" });
        var url = $"/api/v1/productos/{producto.Id}/compatibilidades";

        var spark = await AgregarAsync(client, producto.Id,
            new { marcaVehiculo = " Chevrolet ", lineaModelo = "Spark   GT", anioDesde = 2010, anioHasta = 2017, motor = "1.2" });
        await AgregarAsync(client, producto.Id, new { marcaVehiculo = "Chevrolet", lineaModelo = "Aveo" });

        var repetido = await client.PostAsJsonAsync(url,
            new { marcaVehiculo = "CHEVROLET", lineaModelo = "spark gt", anioDesde = 2010, anioHasta = 2017, motor = "1.2" }, Ct);
        var anios = await client.PostAsJsonAsync(url, new { marcaVehiculo = "Renault", anioDesde = 2018, anioHasta = 2012 }, Ct);
        var sinMarca = await client.PostAsJsonAsync(url, new { marcaVehiculo = " ", lineaModelo = "Logan" }, Ct);

        var corregida = await client.PutAsJsonAsync($"{url}/{spark.Id}",
            new { marcaVehiculo = "Chevrolet", lineaModelo = "Spark GT", anioDesde = 2011, anioHasta = 2018, nota = "Solo delanteras" }, Ct);
        var restantes = await (await client.DeleteAsync($"{url}/{spark.Id}", Ct)).Content
            .ReadFromJsonAsync<List<CompatibilidadDto>>(Ct);

        Assert.Equal("Chevrolet", spark.MarcaVehiculo);
        Assert.Equal("Spark GT", spark.LineaModelo);
        await AssertProblemaAsync(repetido, HttpStatusCode.BadRequest, "compatibilidad.datos");
        await AssertProblemaAsync(anios, HttpStatusCode.BadRequest, "compatibilidad.datos");
        await AssertProblemaAsync(sinMarca, HttpStatusCode.BadRequest, "compatibilidad.datos");
        Assert.Equal(HttpStatusCode.OK, corregida.StatusCode);
        Assert.Equal(2011, (await corregida.Content.ReadFromJsonAsync<CompatibilidadDto>(Ct))!.AnioDesde);
        Assert.Equal("Aveo", Assert.Single(restantes!).LineaModelo);
    }

    [Fact]
    public async Task PlantillaGenerica_NoTieneAtributosNiCompatibilidades()
    {
        var empresa = await fixture.CrearEmpresaAsync("Ferretería", Ct, plantillaCodigo: "GENERICO");
        using var client = await ClienteDuenoAsync(empresa);
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "MARTILLO" });

        var plantilla = await client.SeccionAsync<PlantillaDto>("/api/v1/catalogo/opciones", "plantilla", Ct);
        var compatibilidad = await client.PostAsJsonAsync($"/api/v1/productos/{producto.Id}/compatibilidades",
            new { marcaVehiculo = "Chevrolet" }, Ct);
        var atributo = await client.PostAsJsonAsync("/api/v1/productos",
            new { referencia = "CLAVO", atributos = new { referencia_oem = "123" } }, Ct);

        Assert.False(plantilla!.UsaCompatibilidad);
        Assert.Empty(plantilla.Atributos);
        await AssertProblemaAsync(compatibilidad, HttpStatusCode.BadRequest, "compatibilidad.no_aplica");
        await AssertProblemaAsync(atributo, HttpStatusCode.BadRequest, "producto.datos");
    }

    [Fact]
    public async Task Busqueda_ToleraErroresYTildesYEntiendeVehiculoYAnio()
    {
        using var client = await ClienteDuenoAsync();
        var bosch = await CatalogoTests.CrearMarcaAsync(client, "Bosch");
        var frenos = await CatalogoTests.CrearCategoriaAsync(client, "Frenos", null);

        var sparkViejo = await CatalogoTests.CrearProductoAsync(client, new
        {
            referencia = "PD-100", nombre = "Pastillas de freno delanteras", marcaId = bosch.Id, categoriaId = frenos.Id,
        });
        await AgregarAsync(client, sparkViejo.Id, new { marcaVehiculo = "Chevrolet", lineaModelo = "Spark", anioDesde = 2008, anioHasta = 2014 });

        var sparkNuevo = await CatalogoTests.CrearProductoAsync(client, new { referencia = "PD-200", nombre = "Pastillas de freno delanteras" });
        await AgregarAsync(client, sparkNuevo.Id, new { marcaVehiculo = "Chevrolet", lineaModelo = "Spark GT", anioDesde = 2015 });

        var bujia = await CatalogoTests.CrearProductoAsync(client, new
        {
            referencia = "BKR6E-11", nombre = "Bujía de encendido", atributos = new { referencia_oem = "96130723" },
        });
        var inactivo = await CatalogoTests.CrearProductoAsync(client, new { referencia = "PD-999", nombre = "Pastillas viejas" });
        await client.PostAsync($"/api/v1/productos/{inactivo.Id}/inactivar", null, Ct);

        Assert.Equal([sparkViejo.Id], await BuscarAsync(client, "pastilas spark 2012"));   // error de tipeo + año
        Assert.Equal([sparkNuevo.Id], await BuscarAsync(client, "pastillas spark 2020"));  // "desde 2015 en adelante"
        Assert.Equal([sparkViejo.Id], await BuscarAsync(client, "frenos bosch"));          // categoría y marca
        Assert.Equal([bujia.Id], await BuscarAsync(client, "bujia"));                      // sin tilde
        Assert.Equal([bujia.Id], await BuscarAsync(client, "bkr6e"));                      // parte de la referencia
        Assert.Equal([bujia.Id], await BuscarAsync(client, "96130723"));                   // referencia OEM (atributo)
        Assert.Equal(2, (await BuscarAsync(client, "pastillas")).Count);                   // el inactivo no sale
        Assert.Empty(await BuscarAsync(client, "amortiguador"));
        Assert.Equal(sparkNuevo.Id, (await BuscarAsync(client, "PD-200 pastillas"))[0]);  // referencia exacta primero

        var corta = await client.GetAsync("/api/v1/productos/buscar?q=x", Ct);
        await AssertProblemaAsync(corta, HttpStatusCode.BadRequest, "busqueda.texto");
    }

    /// <summary>El texto de búsqueda está guardado: todo cambio del catálogo se debe ver en la siguiente búsqueda.</summary>
    [Fact]
    public async Task Busqueda_SigueLosCambiosDelCatalogo()
    {
        using var client = await ClienteDuenoAsync();
        var marca = await CatalogoTests.CrearMarcaAsync(client, "Bosch");
        var padre = await CatalogoTests.CrearCategoriaAsync(client, "Frenos", null);
        var hija = await CatalogoTests.CrearCategoriaAsync(client, "Discos", padre.Id);
        var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Distribuidora Andina");
        var producto = await CatalogoTests.CrearProductoAsync(client, new
        {
            referencia = "MV-1", nombre = "Campana", marcaId = marca.Id, categoriaId = hija.Id,
            atributos = new { referencia_oem = "55667788" },
        });
        Guid[] esperado = [producto.Id];

        // Marca y categorías (también la principal) con otro nombre.
        (await client.PutAsJsonAsync($"/api/v1/marcas/{marca.Id}", new { nombre = "Valeo" }, Ct)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/v1/categorias/{hija.Id}", new { nombre = "Tambores", categoriaPadreId = padre.Id }, Ct))
            .EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/v1/categorias/{padre.Id}", new { nombre = "Rodamiento" }, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(esperado, await BuscarAsync(client, "valeo tambores rodamiento"));
        Assert.Empty(await BuscarAsync(client, "bosch"));
        Assert.Empty(await BuscarAsync(client, "discos"));
        Assert.Empty(await BuscarAsync(client, "frenos"));

        // Referencia del proveedor: se pone, se cambia y se quita.
        var urlProveedor = $"/api/v1/productos/{producto.Id}/proveedores/{proveedor}";
        (await client.PutAsJsonAsync(urlProveedor, new { referenciaProveedor = "QWX-901" }, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(esperado, await BuscarAsync(client, "qwx-901"));
        (await client.PutAsJsonAsync(urlProveedor, new { referenciaProveedor = "JKL-335" }, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(esperado, await BuscarAsync(client, "jkl-335"));
        Assert.Empty(await BuscarAsync(client, "qwx-901"));
        (await client.DeleteAsync(urlProveedor, Ct)).EnsureSuccessStatusCode();
        Assert.Empty(await BuscarAsync(client, "jkl-335"));

        // Vehículo: se agrega y se quita.
        var vehiculo = await AgregarAsync(client, producto.Id, new { marcaVehiculo = "Hyundai", lineaModelo = "Tucson", anioDesde = 2010, anioHasta = 2012 });
        Assert.Equal(esperado, await BuscarAsync(client, "tucson 2011"));
        Assert.Empty(await BuscarAsync(client, "tucson 2031"));
        (await client.DeleteAsync($"/api/v1/productos/{producto.Id}/compatibilidades/{vehiculo.Id}", Ct)).EnsureSuccessStatusCode();
        Assert.Empty(await BuscarAsync(client, "tucson"));

        // El producto mismo: referencia, nombre, marca y atributos.
        await EditarAsync(client, producto.Id, new { referencia = "ZT-9", nombre = "Mordaza", atributos = new { referencia_oem = "11223344" } });
        Assert.Equal(esperado, await BuscarAsync(client, "zt-9 mordaza 11223344"));
        Assert.Empty(await BuscarAsync(client, "campana"));
        Assert.Empty(await BuscarAsync(client, "valeo"));
        Assert.Empty(await BuscarAsync(client, "55667788"));
    }

    [Fact]
    public async Task Busqueda_PrimeroLoExactoYCompletaConLoParecido()
    {
        using var client = await ClienteDuenoAsync();
        var parecido = await CatalogoTests.CrearProductoAsync(client, new { referencia = "A-1", nombre = "Amortigador" });
        var exactoB = await CatalogoTests.CrearProductoAsync(client, new { referencia = "B-2", nombre = "Amortiguador trasero" });
        var exactoC = await CatalogoTests.CrearProductoAsync(client, new { referencia = "C-3", nombre = "Amortiguador delantero" });

        // Lo escrito tal cual va primero, por referencia; el nombre con el error de tipeo, al final.
        Assert.Equal([exactoB.Id, exactoC.Id, parecido.Id], await BuscarAsync(client, "amortiguador"));

        // Con la lista llena de coincidencias exactas no se agregan parecidos.
        var dos = await client.GetFromJsonAsync<List<ProductoDto>>("/api/v1/productos/buscar?q=amortiguador&limite=2", Ct);
        Assert.Equal([exactoB.Id, exactoC.Id], dos!.Select(p => p.Id));
    }

    [Fact]
    public async Task Vendedor_BuscaSinVerCostosYNoCambiaCompatibilidades()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var producto = await CatalogoTests.CrearProductoAsync(dueno,
            new { referencia = "VC-1", nombre = "Kit de embrague", precioVenta = 250000m, costo = 180000m });
        await AgregarAsync(dueno, producto.Id, new { marcaVehiculo = "Renault", lineaModelo = "Logan" });

        var tokens = await fixture.LoginAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword, Ct);
        using var vendedor = fixture.CrearCliente(tokens.AccessToken);

        var encontrados = await vendedor.GetFromJsonAsync<List<ProductoDto>>("/api/v1/productos/buscar?q=embrague logan", Ct);
        var compatibilidades = await vendedor.SeccionAsync<List<CompatibilidadDto>>(
            $"/api/v1/productos/{producto.Id}/ficha", "compatibilidades", Ct);
        var agregar = await vendedor.PostAsJsonAsync($"/api/v1/productos/{producto.Id}/compatibilidades",
            new { marcaVehiculo = "Renault", lineaModelo = "Sandero" }, Ct);

        var encontrado = Assert.Single(encontrados!);
        Assert.Equal(250000m, encontrado.PrecioVenta);
        Assert.Null(encontrado.Costo);
        Assert.Single(compatibilidades!);
        Assert.Equal(HttpStatusCode.Forbidden, agregar.StatusCode);
    }

    [Fact]
    public async Task Busqueda_YRls_NoMezclanEmpresas()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        Guid productoA = default;
        foreach (var empresa in new[] { a, b })
        {
            using var client = await ClienteDuenoAsync(empresa);
            var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "R-1", nombre = "Radiador" });
            await AgregarAsync(client, producto.Id, new { marcaVehiculo = "Mazda", lineaModelo = "3" });
            if (empresa == a) productoA = producto.Id;
        }

        using var clienteA = await ClienteDuenoAsync(a);
        Assert.Equal([productoA], await BuscarAsync(clienteA, "radiador mazda"));

        await using var db = fixture.CrearCatalogoDbContextApp(new TenantContextSistema(a.TenantId));
        var filas = await db.Compatibilidades.IgnoreQueryFilters().ToListAsync(Ct);

        Assert.NotEmpty(filas);
        Assert.All(filas, f => Assert.Equal(a.TenantId, f.TenantId));

        // La función de búsqueda corre con el dueño de las tablas (se salta RLS): solo mira la empresa
        // de la sesión, y la API no puede leer la tabla de textos por su cuenta.
        Assert.Equal([productoA], await FuncionAsync(db));
        await using (var sinEmpresa = fixture.CrearCatalogoDbContextApp(new TenantContextSistema()))
            Assert.Empty(await FuncionAsync(sinEmpresa));
        var prohibido = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM busqueda_productos").ToListAsync(Ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, prohibido.SqlState);
    }

    private static Task<List<Guid>> FuncionAsync(DbContext db) =>
        db.Database.SqlQuery<Guid>($"SELECT producto_id AS \"Value\" FROM app_buscar_productos(ARRAY['RADIADOR'], 50)").ToListAsync(Ct);

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private static async Task<ProductoDto> EditarAsync(HttpClient client, Guid id, object producto)
    {
        var response = await client.PutAsJsonAsync($"/api/v1/productos/{id}", producto, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProductoDto>(Ct))!;
    }

    private static async Task<CompatibilidadDto> AgregarAsync(HttpClient client, Guid productoId, object compatibilidad)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/productos/{productoId}/compatibilidades", compatibilidad, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompatibilidadDto>(Ct))!;
    }

    private static async Task<List<Guid>> BuscarAsync(HttpClient client, string texto)
    {
        var encontrados = await client.GetFromJsonAsync<List<ProductoDto>>(
            $"/api/v1/productos/buscar?q={Uri.EscapeDataString(texto)}", Ct);
        return encontrados!.Select(p => p.Id).ToList();
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        Assert.Equal(estado, response.StatusCode);
        var problema = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(codigo, problema.GetProperty("code").GetString());
    }
}

public sealed record DefinicionAtributoDto(string Clave, string Etiqueta, string Tipo, List<string>? Opciones);

public sealed record PlantillaDto(string Codigo, string Nombre, bool UsaCompatibilidad, List<DefinicionAtributoDto> Atributos);

public sealed record CompatibilidadDto(
    Guid Id, string MarcaVehiculo, string? LineaModelo, int? AnioDesde, int? AnioHasta, string? Motor, string? Nota);
