using System.Net;
using System.Net.Http.Json;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RNF-LEG-01 y 02: la prueba de cada autorización del cliente y los canales por los que acepta que le cobren.</summary>
public sealed class AutorizacionesClienteTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Historial_GuardaQuienCuandoQueTextoYParaQueNumero()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos El Motor", Ct);
        using var dueno = fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);
        var antes = DateTimeOffset.UtcNow.AddSeconds(-5);

        var creado = await GuardarAsync(dueno, null, new
        {
            tipoDocumento = "cc", numeroDocumento = "52100200", nombre = "Ana Pérez", telefono = "6011234567", whatsapp = "3001234567",
            email = "ana@correo.test", autorizaDatos = true, autorizaWhatsapp = true, autorizaLlamada = true, autorizaEmail = false,
        });
        Assert.Equal((true, true, true, false), (creado.AutorizaDatos, creado.AutorizaWhatsapp, creado.AutorizaLlamada, creado.AutorizaEmail));

        var primera = Assert.Single(await HistorialAsync(dueno, creado.Id));
        Assert.Equal(("ficha", true, "3001234567", "6011234567", null),
            (primera.Origen, primera.Datos, primera.Whatsapp, primera.Llamada, primera.Correo));
        Assert.False(string.IsNullOrWhiteSpace(primera.UsuarioNombre));
        Assert.InRange(primera.Fecha, antes, DateTimeOffset.UtcNow.AddSeconds(5));
        // El texto guardado es el que muestra la pantalla, con el nombre del negocio.
        var texto = await dueno.GetFromJsonAsync<TextoAutorizacionPruebaDto>("/api/v1/clientes/texto-autorizacion", Ct);
        Assert.Equal(texto!.Texto, primera.Texto);
        Assert.Contains("Repuestos El Motor", primera.Texto, StringComparison.Ordinal);

        // Cambiar otro dato no agrega nada; cambiar el número autorizado sí.
        object Datos(string whatsapp, string nombre, bool autoriza) => new
        {
            tipoDocumento = "cc", numeroDocumento = "52100200", nombre, telefono = "6011234567", whatsapp, email = "ana@correo.test",
            autorizaDatos = autoriza, autorizaWhatsapp = true, autorizaLlamada = true, autorizaEmail = false,
        };
        await GuardarAsync(dueno, creado.Id, Datos("3001234567", "Ana María Pérez", true));
        Assert.Single(await HistorialAsync(dueno, creado.Id));
        await GuardarAsync(dueno, creado.Id, Datos("3109876543", "Ana María Pérez", true));
        Assert.Equal("3109876543", (await HistorialAsync(dueno, creado.Id))[0].Whatsapp);

        // Al retirarla se apagan los canales y queda cuándo la retiró, sin perder la anterior.
        var retirado = await GuardarAsync(dueno, creado.Id, Datos("3109876543", "Ana María Pérez", false));
        Assert.Equal((false, false, false), (retirado.AutorizaDatos, retirado.AutorizaWhatsapp, retirado.AutorizaLlamada));
        Assert.Null(retirado.FechaAutorizacion);
        var historial = await HistorialAsync(dueno, creado.Id);
        Assert.Equal([false, true, true], historial.Select(a => a.Datos));
        Assert.Equal((null, null), (historial[0].Whatsapp, historial[0].Llamada));
        Assert.StartsWith("El cliente retiró", historial[0].Texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Canales_NecesitanLaAutorizacionDeDatosYADondeContactar()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);

        // Sin teléfono, WhatsApp ni correo no hay canal que autorizar. "pas" es el pasaporte.
        var sinNumeros = await GuardarAsync(dueno, null, new
        {
            tipoDocumento = "pas", numeroDocumento = "AB123456", nombre = "John Smith",
            autorizaDatos = true, autorizaWhatsapp = true, autorizaLlamada = true, autorizaEmail = true,
        });
        Assert.Equal((true, false, false, false),
            (sinNumeros.AutorizaDatos, sinNumeros.AutorizaWhatsapp, sinNumeros.AutorizaLlamada, sinNumeros.AutorizaEmail));

        // Sin la autorización de datos no vale ninguna otra, y no hay nada que probar.
        var sinPermiso = await GuardarAsync(dueno, null, new
        {
            tipoDocumento = "cc", numeroDocumento = "80100200", nombre = "Luis Gómez", telefono = "3001112233", whatsapp = "3001112233",
            autorizaDatos = false, autorizaWhatsapp = true, autorizaLlamada = true,
        });
        Assert.Equal((false, false, false), (sinPermiso.AutorizaDatos, sinPermiso.AutorizaWhatsapp, sinPermiso.AutorizaLlamada));
        Assert.Empty(await HistorialAsync(dueno, sinPermiso.Id));
    }

    [Fact]
    public async Task Historial_NoSeEditaNiSeVeDesdeOtraEmpresa()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);
        var cliente = await GuardarAsync(dueno, null, new { tipoDocumento = "cc", numeroDocumento = "52100201", nombre = "Ana", autorizaDatos = true });

        var otra = await fixture.CrearEmpresaAsync("Otra", Ct);
        using var ajeno = fixture.CrearCliente((await fixture.LoginAsync(otra.DuenoEmail, otra.DuenoPassword, Ct)).AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, (await ajeno.GetAsync($"/api/v1/clientes/{cliente.Id}/autorizaciones", Ct)).StatusCode);

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT has_table_privilege('inventario_app', 'autorizaciones_cliente', 'UPDATE') OR has_table_privilege('inventario_app', 'autorizaciones_cliente', 'DELETE')",
            conn);
        Assert.False((bool)(await cmd.ExecuteScalarAsync(Ct))!);
    }

    private static async Task<ClienteAutorizacionesPruebaDto> GuardarAsync(HttpClient client, Guid? id, object datos)
    {
        var respuesta = id is null
            ? await client.PostAsJsonAsync("/api/v1/clientes", datos, Ct)
            : await client.PutAsJsonAsync($"/api/v1/clientes/{id}", datos, Ct);
        Assert.True(respuesta.IsSuccessStatusCode, await respuesta.Content.ReadAsStringAsync(Ct));
        return (await respuesta.Content.ReadFromJsonAsync<ClienteAutorizacionesPruebaDto>(Ct))!;
    }

    private static async Task<List<AutorizacionPruebaDto>> HistorialAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<List<AutorizacionPruebaDto>>($"/api/v1/clientes/{id}/autorizaciones", Ct))!;
}

public sealed record ClienteAutorizacionesPruebaDto(
    Guid Id, bool AutorizaDatos, bool AutorizaWhatsapp, bool AutorizaLlamada, bool AutorizaEmail, DateTimeOffset? FechaAutorizacion);

public sealed record AutorizacionPruebaDto(
    DateTimeOffset Fecha, string Origen, string? UsuarioNombre, bool Datos, string? Whatsapp, string? Llamada, string? Correo, string Texto);

public sealed record TextoAutorizacionPruebaDto(string Texto);
