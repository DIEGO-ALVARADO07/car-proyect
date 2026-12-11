using System.Net;
using System.Net.Http.Json;
using Inventario.Proveedores.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-PRV-01/02 y RN-02: proveedores con código/alias, búsqueda, permisos y aislamiento.</summary>
public sealed class ProveedoresTests(ApiFixture fixture)
{
    private const string Ruta = "/api/v1/proveedores";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Crear_GuardaElCodigoEnMayusculasYSePuedeConsultar()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));

        var response = await client.PostAsJsonAsync(Ruta, new
        {
            nombre = "  Distribuidora Bosch  ",
            codigo = " prv-bosch ",
            nit = "900123456-7",
            email = "Ventas@Bosch.test",
            diasCredito = 30,
        }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var creado = (await response.Content.ReadFromJsonAsync<ProveedorDto>(Ct))!;
        Assert.Equal("Distribuidora Bosch", creado.Nombre);
        Assert.Equal("PRV-BOSCH", creado.Codigo);
        Assert.Equal("ventas@bosch.test", creado.Email);
        Assert.Equal(30, creado.DiasCredito);
        Assert.True(creado.Activo);

        // PostgreSQL guarda microsegundos; se compara todo menos la fecha de creación.
        var consultado = await client.GetFromJsonAsync<ProveedorDto>($"{Ruta}/{creado.Id}", Ct);
        Assert.Equal(creado with { CreadoEn = default }, consultado! with { CreadoEn = default });
    }

    [Fact]
    public async Task Codigo_EsUnicoPorEmpresaPeroSePuedeRepetirEnOtra()
    {
        using var clienteA = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa A", Ct));
        using var clienteB = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa B", Ct));

        var primero = await clienteA.PostAsJsonAsync(Ruta, new { nombre = "Proveedor 1", codigo = "045" }, Ct);
        var repetido = await clienteA.PostAsJsonAsync(Ruta, new { nombre = "Proveedor 2", codigo = "045" }, Ct);
        var otraEmpresa = await clienteB.PostAsJsonAsync(Ruta, new { nombre = "Proveedor 1", codigo = "045" }, Ct);
        var sinCodigo1 = await clienteA.PostAsJsonAsync(Ruta, new { nombre = "Sin código 1" }, Ct);
        var sinCodigo2 = await clienteA.PostAsJsonAsync(Ruta, new { nombre = "Sin código 2", codigo = "  " }, Ct);

        Assert.Equal(HttpStatusCode.Created, primero.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal("proveedor.codigo_en_uso", await CodigoErrorAsync(repetido));
        Assert.Equal(HttpStatusCode.Created, otraEmpresa.StatusCode);
        Assert.Equal(HttpStatusCode.Created, sinCodigo1.StatusCode);
        Assert.Equal(HttpStatusCode.Created, sinCodigo2.StatusCode);
    }

    [Fact]
    public async Task Editar_NoPermiteTomarElCodigoDeOtroProveedor()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        await CrearAsync(client, "Proveedor 1", "P1");
        var segundo = await CrearAsync(client, "Proveedor 2", "P2");

        var choque = await client.PutAsJsonAsync($"{Ruta}/{segundo.Id}", new { nombre = "Proveedor 2", codigo = "p1" }, Ct);
        var mismoCodigo = await client.PutAsJsonAsync($"{Ruta}/{segundo.Id}",
            new { nombre = "Proveedor Dos", codigo = "P2", ciudad = "Bogotá" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, choque.StatusCode);
        Assert.Equal(HttpStatusCode.OK, mismoCodigo.StatusCode);
        var editado = (await mismoCodigo.Content.ReadFromJsonAsync<ProveedorDto>(Ct))!;
        Assert.Equal("Proveedor Dos", editado.Nombre);
        Assert.Equal("Bogotá", editado.Ciudad);
    }

    [Fact]
    public async Task Buscar_PorNombreOCodigoSinDistinguirMayusculas()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var bosch = await CrearAsync(client, "Distribuidora Bosch", "PRV-01");
        var mann = await CrearAsync(client, "Filtros Mann", "BOSCH-ALT");
        var otro = await CrearAsync(client, "Lubricantes Mobil", "045");

        var porTexto = await ListarAsync(client, "?buscar=bosch");
        var porCodigo = await ListarAsync(client, "?buscar=045");

        Assert.Equal([bosch.Id, mann.Id], porTexto.Items.Select(p => p.Id));
        Assert.Equal([otro.Id], porCodigo.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task Inactivar_LoSacaDelListadoDeActivosYSePuedeReactivar()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        var proveedor = await CrearAsync(client, "Proveedor temporal", null);

        var inactivar = await client.PostAsync($"{Ruta}/{proveedor.Id}/inactivar", null, Ct);
        var activos = await ListarAsync(client, "?activo=true");
        var inactivos = await ListarAsync(client, "?activo=false");
        var activar = await client.PostAsync($"{Ruta}/{proveedor.Id}/activar", null, Ct);

        Assert.Equal(HttpStatusCode.OK, inactivar.StatusCode);
        Assert.DoesNotContain(activos.Items, p => p.Id == proveedor.Id);
        Assert.Contains(inactivos.Items, p => p.Id == proveedor.Id);
        Assert.True((await activar.Content.ReadFromJsonAsync<ProveedorDto>(Ct))!.Activo);
    }

    [Fact]
    public async Task Listar_PaginaLosResultados()
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));
        for (var i = 1; i <= 5; i++) await CrearAsync(client, $"Proveedor {i}", null);

        var pagina2 = await ListarAsync(client, "?pagina=2&tamano=2");

        Assert.Equal(5, pagina2.Total);
        Assert.Equal(3, pagina2.TotalPaginas);
        Assert.Equal(["Proveedor 3", "Proveedor 4"], pagina2.Items.Select(p => p.Nombre));
    }

    [Theory]
    [InlineData("", null, null)]
    [InlineData("Proveedor", null, -1)]
    [InlineData("Proveedor", "correo-sin-arroba", null)]
    public async Task DatosInvalidos_Responde400(string nombre, string? email, int? diasCredito)
    {
        using var client = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Repuestos", Ct));

        var response = await client.PostAsJsonAsync(Ruta, new { nombre, email, diasCredito }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("proveedor.datos", await CodigoErrorAsync(response));
    }

    [Fact]
    public async Task Vendedor_NoTienePermisoDeGestionarProveedores()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var vendedor = await fixture.CrearVendedorAsync(empresa, Ct);
        var tokens = await fixture.LoginAsync(vendedor, empresa.DuenoPassword, Ct);
        using var client = fixture.CrearCliente(tokens.AccessToken);

        var listar = await client.GetAsync(Ruta, Ct);
        var crear = await client.PostAsJsonAsync(Ruta, new { nombre = "No debería" }, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, listar.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, crear.StatusCode);
    }

    [Fact]
    public async Task Aislamiento_OtraEmpresaNoVeNiModificaElProveedor()
    {
        using var clienteA = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa A", Ct));
        using var clienteB = await ClienteDuenoAsync(await fixture.CrearEmpresaAsync("Empresa B", Ct));
        var deA = await CrearAsync(clienteA, "Proveedor privado de A", "PRIV-A");

        var ver = await clienteB.GetAsync($"{Ruta}/{deA.Id}", Ct);
        var editar = await clienteB.PutAsJsonAsync($"{Ruta}/{deA.Id}", new { nombre = "Hackeado" }, Ct);
        var inactivar = await clienteB.PostAsync($"{Ruta}/{deA.Id}/inactivar", null, Ct);
        var listadoB = await ListarAsync(clienteB, "?buscar=PRIV-A");

        Assert.Equal(HttpStatusCode.NotFound, ver.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, editar.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inactivar.StatusCode);
        Assert.Empty(listadoB.Items);

        var intacto = await clienteA.GetFromJsonAsync<ProveedorDto>($"{Ruta}/{deA.Id}", Ct);
        Assert.Equal("Proveedor privado de A", intacto!.Nombre);
        Assert.True(intacto.Activo);
    }

    [Fact]
    public async Task Rls_ProtegeLosProveedoresAunqueElCodigoOlvideElFiltro()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        using (var clienteA = await ClienteDuenoAsync(a)) await CrearAsync(clienteA, "De A", null);
        using (var clienteB = await ClienteDuenoAsync(b)) await CrearAsync(clienteB, "De B", null);

        await using var db = fixture.CrearProveedoresDbContextApp(new TenantContextSistema(a.TenantId));
        var visibles = await db.Proveedores.IgnoreQueryFilters().ToListAsync(Ct);

        Assert.NotEmpty(visibles);
        Assert.All(visibles, p => Assert.Equal(a.TenantId, p.TenantId));

        db.Proveedores.Add(Proveedor.Crear(b.TenantId, new DatosProveedor("Intruso"), DateTimeOffset.UtcNow));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, postgres.SqlState);
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba empresa)
    {
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private static async Task<ProveedorDto> CrearAsync(HttpClient client, string nombre, string? codigo)
    {
        var response = await client.PostAsJsonAsync(Ruta, new { nombre, codigo }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProveedorDto>(Ct))!;
    }

    private static async Task<PaginaDto<ProveedorDto>> ListarAsync(HttpClient client, string filtros) =>
        (await client.GetFromJsonAsync<PaginaDto<ProveedorDto>>(Ruta + filtros, Ct))!;

    private static async Task<string?> CodigoErrorAsync(HttpResponseMessage response)
    {
        var problema = await response.Content.ReadFromJsonAsync<ProblemaDto>(Ct);
        return problema?.Code;
    }
}

public sealed record ProveedorDto(
    Guid Id, string? Codigo, string Nombre, string? Nit, string? ContactoNombre, string? Telefono, string? Whatsapp,
    string? Email, string? Direccion, string? Ciudad, int DiasCredito, string? Notas, bool Activo, DateTimeOffset CreadoEn);

public sealed record PaginaDto<T>(List<T> Items, int Numero, int Tamano, int Total, int TotalPaginas);

public sealed record ProblemaDto(int Status, string? Title, string? Code);
