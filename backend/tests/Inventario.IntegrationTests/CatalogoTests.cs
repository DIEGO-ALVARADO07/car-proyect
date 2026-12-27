using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-CAT-01/05/07/09, RN-02 y RN-03: categorías, marcas, productos, historial y costos ocultos.</summary>
public sealed class CatalogoTests(ApiFixture fixture)
{
    internal static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- Categorías y marcas ----------

    [Fact]
    public async Task Categorias_UnNivelDeSubcategoriasYNombresUnicosPorNivel()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));

        var frenos = await CrearCategoriaAsync(client, "Frenos", null);
        var motor = await CrearCategoriaAsync(client, "Motor", null);
        var pastillas = await CrearCategoriaAsync(client, "Pastillas", frenos.Id);

        var nieta = await client.PostAsJsonAsync("/api/v1/categorias", new { nombre = "Delanteras", categoriaPadreId = pastillas.Id }, Ct);
        var repetida = await client.PostAsJsonAsync("/api/v1/categorias", new { nombre = "FRENOS" }, Ct);
        var repetidaHija = await client.PostAsJsonAsync("/api/v1/categorias", new { nombre = "pastillas", categoriaPadreId = frenos.Id }, Ct);
        var mismoNombreOtroPadre = await client.PostAsJsonAsync("/api/v1/categorias", new { nombre = "Pastillas", categoriaPadreId = motor.Id }, Ct);
        var padreConHijas = await client.PutAsJsonAsync($"/api/v1/categorias/{frenos.Id}", new { nombre = "Frenos", categoriaPadreId = motor.Id }, Ct);

        Assert.Equal(frenos.Id, pastillas.CategoriaPadreId);
        Assert.Equal(HttpStatusCode.BadRequest, nieta.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, repetidaHija.StatusCode);
        Assert.Equal(HttpStatusCode.Created, mismoNombreOtroPadre.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, padreConHijas.StatusCode);
    }

    [Fact]
    public async Task Marcas_NoSeRepitenSinImportarMayusculasYSeBuscan()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        await CrearMarcaAsync(client, "Bosch");
        await CrearMarcaAsync(client, "NGK");

        var repetida = await client.PostAsJsonAsync("/api/v1/marcas", new { nombre = " bosch " }, Ct);
        var buscadas = await client.GetFromJsonAsync<List<MarcaDto>>("/api/v1/marcas?buscar=ng", Ct);

        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
        Assert.Equal(["NGK"], buscadas!.Select(m => m.Nombre));
    }

    // ---------- Productos ----------

    [Fact]
    public async Task ProductoCompleto_QuedaActivoConMargenEHistorialInicial()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var frenos = await CrearCategoriaAsync(client, "Frenos", null);
        var bosch = await CrearMarcaAsync(client, "Bosch");
        var proveedor = await CrearProveedorAsync(client, "Distribuidora Bosch");

        var producto = await CrearProductoAsync(client, new
        {
            referencia = " 0986ab1234 ",
            nombre = "Pastillas delanteras",
            categoriaId = frenos.Id,
            marcaId = bosch.Id,
            precioVenta = 100000m,
            costo = 60000m,
            stockMinimo = 2m,
            proveedores = new[] { new { proveedorId = proveedor, referenciaProveedor = "bo-1234", costo = 58000m } },
        });

        Assert.Equal("0986AB1234", producto.Referencia);
        Assert.Equal("activo", producto.Estado);
        Assert.Empty(producto.CamposFaltantes);
        Assert.Equal("Frenos", producto.CategoriaNombre);
        Assert.Equal("Bosch", producto.MarcaNombre);
        Assert.Equal("UND", producto.UnidadMedida);
        Assert.Equal(60000m, producto.Costo);
        Assert.Equal(40m, producto.MargenPct);
        Assert.Equal(proveedor, producto.ProveedorPrincipalId);
        Assert.Equal("Distribuidora Bosch", producto.ProveedorPrincipalNombre);

        var historial = await client.SeccionAsync<List<HistorialPrecioDto>>(
            $"/api/v1/productos/{producto.Id}/ficha", "historialPrecios", Ct);
        var inicial = Assert.Single(historial!);
        Assert.Null(inicial.PrecioAnterior);
        Assert.Equal(100000m, inicial.PrecioNuevo);
        Assert.Equal(60000m, inicial.CostoNuevo);
        Assert.Equal("manual", inicial.Origen);
        Assert.NotNull(inicial.UsuarioId);
    }

    [Fact]
    public async Task ProductoIncompleto_QuedaPendienteYAlCompletarseSeActiva()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var filtros = await CrearCategoriaAsync(client, "Filtros", null);

        var pendiente = await CrearProductoAsync(client, new { referencia = "FA-100", precioVenta = 25000m });

        Assert.Equal("pendiente", pendiente.Estado);
        Assert.Equal(["nombre", "costo", "categoria", "proveedor"], pendiente.CamposFaltantes);

        var proveedor = await CrearProveedorAsync(client, "Filtros SA");
        (await client.PutAsJsonAsync($"/api/v1/productos/{pendiente.Id}/proveedores/{proveedor}", new { }, Ct)).EnsureSuccessStatusCode();

        var completar = await EditarProductoAsync(client, pendiente.Id, new
        {
            referencia = "FA-100", nombre = "Filtro de aire", categoriaId = filtros.Id, precioVenta = 27000m, costo = 15000m,
        });
        var completo = (await completar.Content.ReadFromJsonAsync<ProductoDto>(Ct))!;
        var historial = await client.SeccionAsync<List<HistorialPrecioDto>>(
            $"/api/v1/productos/{pendiente.Id}/ficha", "historialPrecios", Ct);

        Assert.Equal(HttpStatusCode.OK, completar.StatusCode);
        Assert.Equal("activo", completo.Estado);
        Assert.Empty(completo.CamposFaltantes);
        Assert.Equal(2, historial!.Count);
        Assert.Equal(25000m, historial[0].PrecioAnterior); // el más reciente primero
        Assert.Equal(27000m, historial[0].PrecioNuevo);
    }

    [Fact]
    public async Task EditarSinCambiarPrecios_NoAgregaHistorial()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var p = await CrearProductoAsync(client, new { referencia = "R-1", nombre = "Uno", precioVenta = 1000m, costo = 500m });

        (await EditarProductoAsync(client, p.Id,
            new { referencia = "R-1", nombre = "Uno editado", precioVenta = 1000m, costo = 500m, ubicacion = "Estante 3" })).EnsureSuccessStatusCode();
        var historial = await client.SeccionAsync<List<HistorialPrecioDto>>($"/api/v1/productos/{p.Id}/ficha", "historialPrecios", Ct);

        Assert.Single(historial!);
    }

    /// <summary>El formulario guarda todos los campos: con datos viejos pisaría lo que cambió otra persona.</summary>
    [Fact]
    public async Task EditarConUnaVersionVieja_NoPisaLoQueCambioOtraPersona()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var abierto = await CrearProductoAsync(client, new { referencia = "V-1", nombre = "Uno", precioVenta = 1000m, costo = 500m });
        var url = $"/api/v1/productos/{abierto.Id}";

        // Mientras una persona lo edita, otra le cambia el precio desde la bandeja de pendientes.
        (await client.PatchAsJsonAsync("/api/v1/productos/lote", new { productoIds = new[] { abierto.Id }, precioVenta = 1500m }, Ct))
            .EnsureSuccessStatusCode();
        var cambios = new { referencia = "V-1", nombre = "Uno corregido", precioVenta = 1000m, costo = 500m };
        var vieja = await EditarProductoAsync(client, abierto.Id, cambios, abierto.Version);
        var sinVersion = await client.PutAsJsonAsync(url, cambios, Ct);

        Assert.Equal(HttpStatusCode.Conflict, vieja.StatusCode);
        Assert.Equal("producto.cambiado", (await vieja.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, sinVersion.StatusCode);
        Assert.Equal("producto.version", (await sinVersion.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        var actual = (await client.GetFromJsonAsync<ProductoDto>(url, Ct))!;
        Assert.Equal(("Uno", 1500m), (actual.Nombre, actual.PrecioVenta));

        // La tabla de pendientes también la envía: completa un producto a la vez.
        var completarVieja = await client.PatchAsJsonAsync("/api/v1/productos/lote", new { productoIds = new[] { abierto.Id }, precioVenta = 9000m, version = abierto.Version }, Ct);
        Assert.Equal("producto.cambiado", (await completarVieja.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        var completar = await client.PatchAsJsonAsync("/api/v1/productos/lote", new { productoIds = new[] { abierto.Id }, precioVenta = 1500m, version = actual.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, completar.StatusCode);
        actual = (await client.GetFromJsonAsync<ProductoDto>(url, Ct))!;

        // Con la versión que devolvió la consulta se guarda, y la respuesta trae la siguiente.
        var guardado = await EditarProductoAsync(client, abierto.Id, cambios, actual.Version);
        guardado.EnsureSuccessStatusCode();
        var siguiente = (await guardado.Content.ReadFromJsonAsync<ProductoDto>(Ct))!;
        Assert.Equal(("Uno corregido", 1000m), (siguiente.Nombre, siguiente.PrecioVenta));
        Assert.NotEqual(actual.Version, siguiente.Version);
        (await EditarProductoAsync(client, abierto.Id, cambios, siguiente.Version)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Referencia_UnicaPorEmpresaSinImportarMayusculas()
    {
        using var clienteA = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa A", Ct));
        using var clienteB = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa B", Ct));
        await CrearProductoAsync(clienteA, new { referencia = "ABC-1" });

        var repetida = await clienteA.PostAsJsonAsync("/api/v1/productos", new { referencia = "abc-1" }, Ct);
        var otraEmpresa = await clienteB.PostAsJsonAsync("/api/v1/productos", new { referencia = "ABC-1" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
        Assert.Equal(HttpStatusCode.Created, otraEmpresa.StatusCode);
    }

    [Theory]
    [InlineData(0.0, null, 0.0)]        // precio en cero
    [InlineData(null, -1.0, 0.0)]       // costo negativo
    [InlineData(1000.555, null, 0.0)]   // más de 2 decimales
    [InlineData(null, null, -1.0)]      // stock mínimo negativo
    public async Task DatosInvalidos_Responde400(double? precio, double? costo, double stockMinimo)
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));

        var response = await client.PostAsJsonAsync("/api/v1/productos", new
        {
            referencia = "X-1", precioVenta = (decimal?)precio, costo = (decimal?)costo, stockMinimo = (decimal)stockMinimo,
        }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Buscar_PorTextoCategoriaConSubcategoriasYEstado()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var frenos = await CrearCategoriaAsync(client, "Frenos", null);
        var pastillas = await CrearCategoriaAsync(client, "Pastillas", frenos.Id);
        var motor = await CrearCategoriaAsync(client, "Motor", null);
        var proveedor = await CrearProveedorAsync(client, "Autopartes");

        var disco = await CrearProductoAsync(client, Completo("DF-1", "Disco de freno", frenos.Id, proveedor));
        var pastilla = await CrearProductoAsync(client, Completo("PF-1", "Pastilla cerámica", pastillas.Id, proveedor));
        await CrearProductoAsync(client, Completo("BJ-1", "Bujía", motor.Id, proveedor));
        var pendiente = await CrearProductoAsync(client, new { referencia = "SIN-DATOS" });

        var deFrenos = await ListarAsync(client, $"?categoriaId={frenos.Id}");
        var porTexto = await ListarAsync(client, "?buscar=CERÁMICA");
        var porReferencia = await ListarAsync(client, "?buscar=df-");
        var pendientes = await ListarAsync(client, "?estado=pendiente");

        Assert.Equal([disco.Id, pastilla.Id], deFrenos.Items.Select(p => p.Id)); // ordenados por nombre
        Assert.Equal([pastilla.Id], porTexto.Items.Select(p => p.Id));
        Assert.Equal([disco.Id], porReferencia.Items.Select(p => p.Id));
        Assert.Equal([pendiente.Id], pendientes.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task InactivarYActivar_VuelveAPendienteSiFaltanDatos()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var p = await CrearProductoAsync(client, new { referencia = "INC-1" });

        var inactivo = await (await client.PostAsync($"/api/v1/productos/{p.Id}/inactivar", null, Ct))
            .Content.ReadFromJsonAsync<ProductoDto>(Ct);
        var activado = await (await client.PostAsync($"/api/v1/productos/{p.Id}/activar", null, Ct))
            .Content.ReadFromJsonAsync<ProductoDto>(Ct);

        Assert.Equal("inactivo", inactivo!.Estado);
        Assert.Equal("pendiente", activado!.Estado);
    }

    [Fact]
    public async Task Producto_NoAceptaCategoriaNiMarcaDeOtraEmpresa()
    {
        using var clienteA = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa A", Ct));
        using var clienteB = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa B", Ct));
        var categoriaDeB = await CrearCategoriaAsync(clienteB, "Solo de B", null);
        var marcaDeB = await CrearMarcaAsync(clienteB, "Marca de B");

        var conCategoria = await clienteA.PostAsJsonAsync("/api/v1/productos", new { referencia = "Z-1", categoriaId = categoriaDeB.Id }, Ct);
        var conMarca = await clienteA.PostAsJsonAsync("/api/v1/productos", new { referencia = "Z-2", marcaId = marcaDeB.Id }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, conCategoria.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, conMarca.StatusCode);
    }

    // ---------- Permisos y aislamiento ----------

    [Fact]
    public async Task Vendedor_VeProductosSinCostoNiMargenYNoLosEdita()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var p = await CrearProductoAsync(dueno, new { referencia = "V-1", nombre = "Visible", precioVenta = 5000m, costo = 3000m });

        var vendedor = await fixture.CrearVendedorAsync(empresa, Ct);
        var tokens = await fixture.LoginAsync(vendedor, empresa.DuenoPassword, Ct);
        using var client = fixture.CrearCliente(tokens.AccessToken);

        var detalle = await client.GetFromJsonAsync<ProductoDto>($"/api/v1/productos/{p.Id}", Ct);
        var listado = await ListarAsync(client, "");
        var crear = await client.PostAsJsonAsync("/api/v1/productos", new { referencia = "V-2" }, Ct);
        var historial = await client.SeccionAsync<List<HistorialPrecioDto>?>($"/api/v1/productos/{p.Id}/ficha", "historialPrecios", Ct);
        var categorias = await client.GetAsync("/api/v1/categorias", Ct);

        Assert.Equal(5000m, detalle!.PrecioVenta);
        Assert.Null(detalle.Costo);
        Assert.Null(detalle.MargenPct);
        Assert.All(listado.Items, i => Assert.Null(i.Costo));
        Assert.Equal(HttpStatusCode.Forbidden, crear.StatusCode);
        Assert.Null(historial);
        Assert.Equal(HttpStatusCode.OK, categorias.StatusCode);
    }

    [Fact]
    public async Task Aislamiento_OtraEmpresaNoVeNiEditaElProducto()
    {
        using var clienteA = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa A", Ct));
        using var clienteB = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa B", Ct));
        var deA = await CrearProductoAsync(clienteA, new { referencia = "PRIV-A", nombre = "Privado" });

        var ver = await clienteB.GetAsync($"/api/v1/productos/{deA.Id}", Ct);
        var editar = await clienteB.PutAsJsonAsync($"/api/v1/productos/{deA.Id}", new { referencia = "HACK" }, Ct);
        var historial = await clienteB.GetAsync($"/api/v1/productos/{deA.Id}/ficha", Ct);
        var listado = await ListarAsync(clienteB, "?buscar=PRIV-A");

        Assert.Equal(HttpStatusCode.NotFound, ver.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, editar.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, historial.StatusCode);
        Assert.Empty(listado.Items);
    }

    [Fact]
    public async Task Rls_ProtegeElCatalogoAunqueElCodigoOlvideElFiltro()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        using (var clienteA = await ClienteDuenoAsync(a)) await CrearProductoAsync(clienteA, new { referencia = "A-1" });
        using (var clienteB = await ClienteDuenoAsync(b)) await CrearProductoAsync(clienteB, new { referencia = "B-1" });

        await using var db = fixture.CrearCatalogoDbContextApp(new TenantContextSistema(a.TenantId));
        var productos = await db.Productos.IgnoreQueryFilters().ToListAsync(Ct);

        Assert.NotEmpty(productos);
        Assert.All(productos, p => Assert.Equal(a.TenantId, p.TenantId));
    }

    [Fact]
    public async Task HistorialDePrecios_EsInmutableParaLaApi()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        using (var clienteA = await ClienteDuenoAsync(a)) await CrearProductoAsync(clienteA, new { referencia = "H-1", precioVenta = 100m });

        await using var db = fixture.CrearCatalogoDbContextApp(new TenantContextSistema(a.TenantId));
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE historial_precios SET precio_nuevo = 1", Ct));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    // ---------- Ayudantes ----------

    private static object Completo(string referencia, string nombre, Guid categoriaId, Guid proveedorId) =>
        new { referencia, nombre, categoriaId, precioVenta = 1000m, costo = 500m, proveedores = new[] { new { proveedorId } } };

    internal static async Task<Guid> CrearProveedorAsync(HttpClient client, string nombre, string? codigo = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/proveedores", new { nombre, codigo }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProveedorDto>(Ct))!.Id;
    }

    internal async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba empresa)
    {
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    internal static async Task<CategoriaDto> CrearCategoriaAsync(HttpClient client, string nombre, Guid? categoriaPadreId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/categorias", new { nombre, categoriaPadreId }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CategoriaDto>(Ct))!;
    }

    internal static async Task<MarcaDto> CrearMarcaAsync(HttpClient client, string nombre)
    {
        var response = await client.PostAsJsonAsync("/api/v1/marcas", new { nombre }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MarcaDto>(Ct))!;
    }

    /// <summary>Edita el producto como la pantalla: devuelve la versión que se leyó (la actual, si no se indica otra).</summary>
    internal static async Task<HttpResponseMessage> EditarProductoAsync(HttpClient client, Guid id, object producto, DateTimeOffset? version = null)
    {
        version ??= (await client.GetFromJsonAsync<ProductoDto>($"/api/v1/productos/{id}", Ct))!.Version;
        var cuerpo = JsonSerializer.SerializeToNode(producto, JsonSerializerOptions.Web)!.AsObject();
        cuerpo["version"] = version;
        return await client.PutAsJsonAsync($"/api/v1/productos/{id}", cuerpo, Ct);
    }

    internal static async Task<ProductoDto> CrearProductoAsync(HttpClient client, object producto)
    {
        var response = await client.PostAsJsonAsync("/api/v1/productos", producto, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProductoDto>(Ct))!;
    }

    private static async Task<PaginaDto<ProductoDto>> ListarAsync(HttpClient client, string filtros) =>
        (await client.GetFromJsonAsync<PaginaDto<ProductoDto>>("/api/v1/productos" + filtros, Ct))!;
}

public sealed record CategoriaDto(Guid Id, string Nombre, Guid? CategoriaPadreId, bool Activa);

public sealed record MarcaDto(Guid Id, string Nombre);

public sealed record ProductoDto(
    Guid Id, string Referencia, string? Nombre, string? Descripcion, Guid? CategoriaId, string? CategoriaNombre,
    Guid? MarcaId, string? MarcaNombre, string UnidadMedida, decimal? PrecioVenta, decimal? Costo, decimal? MargenPct,
    decimal StockMinimo, decimal? StockMaximo, string? Ubicacion, string Estado, decimal Stock, string[] CamposFaltantes,
    Dictionary<string, System.Text.Json.JsonElement> Atributos, Guid? ProveedorPrincipalId, string? ProveedorPrincipalNombre, DateTimeOffset CreadoEn, DateTimeOffset? ActualizadoEn,
    DateTimeOffset Version);

public sealed record HistorialPrecioDto(
    Guid Id, decimal? PrecioAnterior, decimal? PrecioNuevo, decimal? CostoAnterior, decimal? CostoNuevo,
    string Origen, Guid? UsuarioId, DateTimeOffset Fecha);
