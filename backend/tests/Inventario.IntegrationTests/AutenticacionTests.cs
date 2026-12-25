using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Inventario.IntegrationTests;

/// <summary>RF-PLT-07/09 y RNF-SEG-04: inicio de sesión, bloqueo y renovación de sesión.</summary>
public sealed class AutenticacionTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_ConCredencialesCorrectas_EntregaTokens()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);

        var tokens = await fixture.LoginAsync(a.DuenoEmail, a.DuenoPassword, Ct);

        Assert.False(string.IsNullOrEmpty(tokens.AccessToken));
        Assert.False(string.IsNullOrEmpty(tokens.RefreshToken));
        Assert.True(tokens.AccessTokenExpiraEn < tokens.RefreshTokenExpiraEn);
    }

    [Fact]
    public async Task Login_CorreoInexistenteYClaveErrada_DanElMismoMensaje()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        using var client = fixture.CrearCliente();

        var inexistente = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "nadie@pruebas.test", password = "Clave12345" }, Ct);
        var errada = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = a.DuenoEmail, password = "Errada12345" }, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, inexistente.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, errada.StatusCode);
        Assert.Equal(await CodigoAsync(inexistente), await CodigoAsync(errada));
    }

    [Fact]
    public async Task Login_TrasCincoIntentosFallidos_BloqueaLaCuentaAunqueLaClaveSeaCorrecta()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        using var client = fixture.CrearCliente();

        for (var i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/api/v1/auth/login", new { email = a.DuenoEmail, password = "Errada12345" }, Ct);
        var conClaveCorrecta = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = a.DuenoEmail, password = a.DuenoPassword }, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, conClaveCorrecta.StatusCode);
        Assert.Equal("auth.credenciales_invalidas", await CodigoAsync(conClaveCorrecta)); // sin delatar que la cuenta existe
    }

    [Fact]
    public async Task Refresh_ReusarUnTokenYaUsado_CierraTodasLasSesiones()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var original = await fixture.LoginAsync(a.DuenoEmail, a.DuenoPassword, Ct);
        using var client = fixture.CrearCliente();

        var renovada = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = original.RefreshToken }, Ct);
        var nuevos = (await renovada.Content.ReadFromJsonAsync<Tokens>(Ct))!;
        var reuso = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = original.RefreshToken }, Ct);
        var conElNuevo = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = nuevos.RefreshToken }, Ct);

        Assert.Equal(HttpStatusCode.OK, renovada.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, reuso.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, conElNuevo.StatusCode);
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
