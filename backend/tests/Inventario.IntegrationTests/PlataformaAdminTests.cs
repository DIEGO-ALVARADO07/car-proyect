using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Inventario.IntegrationTests;

/// <summary>RF-PLT-03, 06 y 13: sucursales del Dueño; empresas, suspensión y reactivación del Super Admin; CORS.</summary>
public sealed class PlataformaAdminTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sucursales_ElDuenoLasCreaDentroDelTopeDelPlan()
    {
        // Plan Básico: solo la sucursal principal.
        var basica = await fixture.CrearEmpresaAsync("Básica", Ct);
        using var duenoBasico = await ClienteAsync(basica.DuenoEmail, basica.DuenoPassword);
        await AssertProblemaAsync(await duenoBasico.PostAsJsonAsync("/api/v1/sucursales", new { nombre = "Norte" }, Ct),
            HttpStatusCode.Conflict, "sucursal.tope_plan");

        // Plan Pro: 3 sucursales activas.
        var empresa = await fixture.CrearEmpresaAsync("Pro", Ct, planCodigo: "PRO");
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var norte = await CrearAsync(dueno, new { nombre = "Norte", direccion = "Calle 100 # 15-20", ciudad = "Bogotá", telefono = "6011234567" });
        Assert.Equal(("Norte", "Calle 100 # 15-20", false, true), (norte.Nombre, norte.Direccion, norte.EsPrincipal, norte.Activa));
        await AssertProblemaAsync(await dueno.PostAsJsonAsync("/api/v1/sucursales", new { nombre = "  NÓRTE " }, Ct),
            HttpStatusCode.Conflict, "sucursal.nombre_en_uso");
        var sur = await CrearAsync(dueno, new { nombre = "Sur" });
        await AssertProblemaAsync(await dueno.PostAsJsonAsync("/api/v1/sucursales", new { nombre = "Centro" }, Ct),
            HttpStatusCode.Conflict, "sucursal.tope_plan");

        // Inactivar libera el cupo; reactivar vuelve a contar. La principal no se inactiva.
        Assert.False((await EstadoAsync(dueno, sur.Id, "inactivar")).Activa);
        await CrearAsync(dueno, new { nombre = "Centro" });
        await AssertProblemaAsync(await dueno.PostAsync($"/api/v1/sucursales/{sur.Id}/activar", null, Ct), HttpStatusCode.Conflict, "sucursal.tope_plan");
        await AssertProblemaAsync(await dueno.PostAsync($"/api/v1/sucursales/{empresa.SucursalId}/inactivar", null, Ct),
            HttpStatusCode.BadRequest, "sucursal.datos");

        var editada = await dueno.PutAsJsonAsync($"/api/v1/sucursales/{norte.Id}", new { nombre = "Norte 2", ciudad = "Chía" }, Ct);
        Assert.Equal(("Norte 2", "Chía", (string?)null), await editada.Content.ReadFromJsonAsync<SucursalPruebaDto>(Ct) is { } e ? (e.Nombre, e.Ciudad, e.Direccion) : default);

        var lista = await dueno.GetFromJsonAsync<List<SucursalPruebaDto>>("/api/v1/sucursales", Ct);
        Assert.Equal(4, lista!.Count);
        Assert.True(lista[0].EsPrincipal);

        // El vendedor no administra sucursales.
        var vendedorEmail = await fixture.CrearVendedorAsync(empresa, Ct);
        using var vendedor = await ClienteAsync(vendedorEmail, empresa.DuenoPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.PostAsJsonAsync("/api/v1/sucursales", new { nombre = "X" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Empresas_ElSuperAdminLasVeSuspendeYReactiva()
    {
        var nombre = $"Ferretería Única {Guid.NewGuid():N}"[..30];
        var empresa = await fixture.CrearEmpresaAsync(nombre, Ct);
        using var admin = await ClienteAsync(ApiFixture.SuperAdminEmail, ApiFixture.SuperAdminPassword);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await dueno.GetAsync("/api/v1/admin/empresas", Ct)).StatusCode);

        // Búsqueda sin tildes ni mayúsculas.
        var encontradas = await admin.GetFromJsonAsync<List<EmpresaPruebaDto>>(
            $"/api/v1/admin/empresas?buscar={Uri.EscapeDataString(nombre.Replace("í", "i", StringComparison.Ordinal).ToUpperInvariant())}", Ct);
        var resumen = Assert.Single(encontradas!, e => e.Id == empresa.TenantId);
        Assert.Equal(("BASICO", "activo", 1, (int?)3, 1, (int?)1), (resumen.Plan, resumen.Estado, resumen.Usuarios, resumen.MaxUsuarios, resumen.SucursalesActivas, resumen.MaxSucursales));

        // RF-PLT-03: suspendida, nadie entra y se cierran las sesiones; los datos se conservan.
        var sesion = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        var suspendida = await admin.PostAsync($"/api/v1/admin/empresas/{empresa.TenantId}/suspender", null, Ct);
        Assert.Equal("suspendido", (await suspendida.Content.ReadFromJsonAsync<EmpresaPruebaDto>(Ct))!.Estado);
        using var anonimo = fixture.CrearCliente();
        await AssertProblemaAsync(await anonimo.PostAsJsonAsync("/api/v1/auth/login", new { email = empresa.DuenoEmail, password = empresa.DuenoPassword }, Ct),
            HttpStatusCode.Forbidden, "auth.empresa_inactiva");
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonimo.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = sesion.RefreshToken }, Ct)).StatusCode);
        var soloSuspendidas = await admin.GetFromJsonAsync<List<EmpresaPruebaDto>>("/api/v1/admin/empresas?estado=suspendido", Ct);
        Assert.Contains(soloSuspendidas!, e => e.Id == empresa.TenantId);

        var reactivada = await admin.PostAsync($"/api/v1/admin/empresas/{empresa.TenantId}/reactivar", null, Ct);
        Assert.Equal("activo", (await reactivada.Content.ReadFromJsonAsync<EmpresaPruebaDto>(Ct))!.Estado);
        Assert.Equal(HttpStatusCode.OK,
            (await anonimo.PostAsJsonAsync("/api/v1/auth/login", new { email = empresa.DuenoEmail, password = empresa.DuenoPassword }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/v1/admin/empresas/{Guid.NewGuid()}/suspender", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Cors_SoloElOrigenDeLaWebPuedeLlamarDesdeElNavegador()
    {
        using var client = fixture.CrearCliente();

        async Task<HttpResponseMessage> PreflightAsync(string origen)
        {
            using var solicitud = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/login");
            solicitud.Headers.Add("Origin", origen);
            solicitud.Headers.Add("Access-Control-Request-Method", "POST");
            solicitud.Headers.Add("Access-Control-Request-Headers", "content-type,authorization");
            return await client.SendAsync(solicitud, Ct);
        }

        var permitido = await PreflightAsync(ApiFixture.OrigenWeb);
        Assert.Equal(ApiFixture.OrigenWeb, permitido.Headers.GetValues("Access-Control-Allow-Origin").Single());
        var ajeno = await PreflightAsync("https://sitio-malicioso.test");
        Assert.False(ajeno.Headers.Contains("Access-Control-Allow-Origin"));
    }

    // ---------- Ayudas ----------

    private async Task<HttpClient> ClienteAsync(string email, string password) =>
        fixture.CrearCliente((await fixture.LoginAsync(email, password, Ct)).AccessToken);

    private static async Task<SucursalPruebaDto> CrearAsync(HttpClient client, object sucursal)
    {
        var response = await client.PostAsJsonAsync("/api/v1/sucursales", sucursal, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<SucursalPruebaDto>(Ct))!;
    }

    private static async Task<SucursalPruebaDto> EstadoAsync(HttpClient client, Guid id, string accion)
    {
        var response = await client.PostAsync($"/api/v1/sucursales/{id}/{accion}", null, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<SucursalPruebaDto>(Ct))!;
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == estado, $"{response.StatusCode}: {cuerpo}");
        Assert.Equal(codigo, JsonDocument.Parse(cuerpo).RootElement.GetProperty("code").GetString());
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record SucursalPruebaDto(Guid Id, string Nombre, string? Ciudad, bool EsPrincipal, bool Activa, string? Direccion);

public sealed record EmpresaPruebaDto(
    Guid Id, string NombreComercial, string Plan, string Estado, int Usuarios, int? MaxUsuarios, int SucursalesActivas, int? MaxSucursales);
