using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Inventario.IntegrationTests;

/// <summary>Los endpoints que entregan una pantalla completa en una sola petición, y lo que cada rol recibe en ellos.</summary>
public sealed class PantallasTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task IniciarSesion_YaTraeElUsuarioConSusPermisos()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        using var anonimo = fixture.CrearCliente();
        var renovada = await JsonAsync(await anonimo.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = tokens.RefreshToken }, Ct));

        Assert.Equal((empresa.DuenoEmail, empresa.TenantId), (tokens.Usuario.Email, tokens.Usuario.TenantId));
        Assert.Equal(["DUENO"], tokens.Usuario.Roles);
        Assert.Contains("usuarios.gestionar", tokens.Usuario.Permisos);
        Assert.Equal(tokens.Usuario.Permisos.Count, renovada.GetProperty("usuario").GetProperty("permisos").GetArrayLength());
        Assert.DoesNotContain("password", renovada.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Usuarios_SeEditanConSuDescuentoEnUnaSolaPeticion()
    {
        var (dueno, vendedor, vendedorId) = await EquipoAsync();
        using var _d = dueno;
        using var _v = vendedor;

        var editado = await JsonAsync(await dueno.PutAsJsonAsync($"/api/v1/usuarios/{vendedorId}",
            new { nombre = "Ana", rol = "VENDEDOR", descuentoMaximoPct = 12.5m }, Ct));
        Assert.Equal(("Ana", 12.5m), (editado.GetProperty("nombre").GetString(), editado.GetProperty("descuentoMaximoPct").GetDecimal()));

        // Un descuento inválido no deja el nombre cambiado: es una sola operación.
        var malo = await dueno.PutAsJsonAsync($"/api/v1/usuarios/{vendedorId}", new { nombre = "Otra", rol = "VENDEDOR", descuentoMaximoPct = 101 }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, malo.StatusCode);
        // Sin el dato, el descuento no cambia.
        await JsonAsync(await dueno.PutAsJsonAsync($"/api/v1/usuarios/{vendedorId}", new { nombre = "Ana", rol = "VENDEDOR" }, Ct));

        var pantalla = await JsonAsync(await dueno.GetAsync("/api/v1/usuarios/gestion", Ct));
        var ana = pantalla.GetProperty("usuarios").EnumerateArray().Single(u => u.GetProperty("id").GetGuid() == vendedorId);
        Assert.Equal(("Ana", 12.5m), (ana.GetProperty("nombre").GetString(), ana.GetProperty("descuentoMaximoPct").GetDecimal()));
        Assert.True(pantalla.GetProperty("roles").GetArrayLength() >= 2);
        Assert.Equal(1, pantalla.GetProperty("sucursales").GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/usuarios/gestion", Ct)).StatusCode);
    }

    [Fact]
    public async Task FichaDelProducto_TraeTodoYAlVendedorSinCostos()
    {
        var (dueno, vendedor, _) = await EquipoAsync();
        using var _d = dueno;
        using var _v = vendedor;
        var proveedor = await CatalogoTests.CrearProveedorAsync(dueno, "Andes", "AND");
        var producto = await CatalogoTests.CrearProductoAsync(dueno, new
        {
            referencia = "PAN-1", nombre = "Pastillas", precioVenta = 10_000m, costo = 6_000m,
            proveedores = new[] { new { proveedorId = proveedor, costo = 6_000m } },
        });
        await dueno.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = 4m, motivo = "Inicial" }, Ct);
        await dueno.PostAsJsonAsync($"/api/v1/productos/{producto.Id}/compatibilidades", new { marcaVehiculo = "Renault", lineaModelo = "Logan" }, Ct);

        var ficha = await JsonAsync(await dueno.GetAsync($"/api/v1/productos/{producto.Id}/ficha", Ct));
        Assert.Equal(6_000m, ficha.GetProperty("producto").GetProperty("costo").GetDecimal());
        Assert.Equal(4m, ficha.GetProperty("existencias").GetProperty("total").GetDecimal());
        Assert.Equal((1, 1, 1), (ficha.GetProperty("proveedores").GetArrayLength(), ficha.GetProperty("compatibilidades").GetArrayLength(),
            ficha.GetProperty("historialPrecios").GetArrayLength()));

        var delVendedor = await JsonAsync(await vendedor.GetAsync($"/api/v1/productos/{producto.Id}/ficha", Ct));
        Assert.Equal(JsonValueKind.Null, delVendedor.GetProperty("producto").GetProperty("costo").ValueKind);
        Assert.Equal(JsonValueKind.Null, delVendedor.GetProperty("proveedores")[0].GetProperty("costo").ValueKind);
        Assert.Equal(JsonValueKind.Null, delVendedor.GetProperty("historialPrecios").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await dueno.GetAsync($"/api/v1/productos/{Guid.NewGuid()}/ficha", Ct)).StatusCode);
    }

    [Fact]
    public async Task OpcionesDelCatalogo_TraenTodosLosProveedoresYSoloAQuienLosGestiona()
    {
        var (dueno, vendedor, _) = await EquipoAsync();
        using var _d = dueno;
        using var _v = vendedor;
        // Más de 100: antes la lista desplegable se cortaba en la primera página.
        for (var i = 0; i < 105; i++) await CatalogoTests.CrearProveedorAsync(dueno, $"Proveedor {i:D3}", $"P{i:D3}");

        var opciones = await JsonAsync(await dueno.GetAsync("/api/v1/catalogo/opciones", Ct));
        Assert.Equal(105, opciones.GetProperty("proveedores").GetArrayLength());
        Assert.Equal(105, (await JsonAsync(await dueno.GetAsync("/api/v1/proveedores/opciones", Ct))).GetArrayLength());
        Assert.True(opciones.GetProperty("plantilla").TryGetProperty("atributos", out _));

        Assert.Equal(JsonValueKind.Null, (await JsonAsync(await vendedor.GetAsync("/api/v1/catalogo/opciones", Ct))).GetProperty("proveedores").ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/proveedores/opciones", Ct)).StatusCode);
    }

    [Fact]
    public async Task Ajustes_CadaSeccionConSuPermiso()
    {
        var (dueno, vendedor, _) = await EquipoAsync();
        using var _d = dueno;
        using var _v = vendedor;

        var ajustes = await JsonAsync(await dueno.GetAsync("/api/v1/empresa/ajustes", Ct));
        Assert.False(ajustes.GetProperty("configuracion").GetProperty("permitirStockNegativo").GetBoolean());
        Assert.Equal(1, ajustes.GetProperty("sucursales").GetArrayLength());
        Assert.Equal(JsonValueKind.Object, ajustes.GetProperty("politica").ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/empresa/ajustes", Ct)).StatusCode);

        // El Super Admin tiene todos los permisos pero no una empresa: se le dice, no es un error 500.
        using var admin = fixture.CrearCliente((await fixture.LoginAsync(ApiFixture.SuperAdminEmail, ApiFixture.SuperAdminPassword, Ct)).AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/empresa/ajustes", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/productos/{Guid.NewGuid()}/ficha", Ct)).StatusCode);
    }

    // ---------- Ayudas ----------

    private async Task<(HttpClient Dueno, HttpClient Vendedor, Guid VendedorId)> EquipoAsync()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var dueno = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        var vendedor = await fixture.LoginAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword, Ct);
        return (fixture.CrearCliente(dueno.AccessToken), fixture.CrearCliente(vendedor.AccessToken), vendedor.Usuario.Id);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}

/// <summary>Lee una parte de la respuesta de una pantalla: "existencias" de la ficha del producto, "cargos" del crédito…</summary>
internal static class Secciones
{
    public static async Task<T> SeccionAsync<T>(this HttpClient client, string ruta, string seccion, CancellationToken ct)
    {
        var response = await client.GetAsync(ruta, ct);
        Assert.True(response.IsSuccessStatusCode, $"{ruta}: {response.StatusCode} {await response.Content.ReadAsStringAsync(ct)}");
        var cuerpo = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return cuerpo.GetProperty(seccion).Deserialize<T>(JsonSerializerOptions.Web)!;
    }
}
