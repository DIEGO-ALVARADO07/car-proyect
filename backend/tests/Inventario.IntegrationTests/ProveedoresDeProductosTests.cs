using System.Net;
using System.Net.Http.Json;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.IntegrationTests;

/// <summary>RF-PRV-03/04/05 y RN-24 a RN-26: marcas por proveedor y proveedores de cada producto.</summary>
public sealed class ProveedoresDeProductosTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UnSoloPrincipal_ElPrimeroLoEsYSePuedeCambiar()
    {
        using var client = await ClienteDuenoAsync();
        var a = await CatalogoTests.CrearProveedorAsync(client, "Proveedor A");
        var b = await CatalogoTests.CrearProveedorAsync(client, "Proveedor B");
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "P-1" });

        var conA = await AsignarAsync(client, producto.Id, a, new { referenciaProveedor = "a-001", costo = 1000m });
        var conB = await AsignarAsync(client, producto.Id, b, new { costo = 900m, esPrincipal = true });
        var sinB = await (await client.DeleteAsync($"/api/v1/productos/{producto.Id}/proveedores/{b}", Ct))
            .Content.ReadFromJsonAsync<List<ProductoProveedorDto>>(Ct);

        Assert.True(Assert.Single(conA).EsPrincipal);
        Assert.Equal("A-001", conA[0].ReferenciaProveedor);
        Assert.Equal(2, conB.Count);
        Assert.Equal(b, conB.Single(p => p.EsPrincipal).ProveedorId); // B pasó a principal, A a alterno
        Assert.True(Assert.Single(sinB!).EsPrincipal); // al quitar el principal, A vuelve a serlo
    }

    [Fact]
    public async Task AsignarProveedor_LeAgregaLaMarcaDelProductoSiNoLaTenia()
    {
        using var client = await ClienteDuenoAsync();
        var bosch = await CatalogoTests.CrearMarcaAsync(client, "Bosch");
        var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Autopartes XY");
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "B-1", marcaId = bosch.Id });

        await AsignarAsync(client, producto.Id, proveedor, new { });
        var marcas = await client.SeccionAsync<List<MarcaDto>>($"/api/v1/proveedores/{proveedor}/ficha", "marcas", Ct);

        Assert.Equal([bosch.Id], marcas!.Select(m => m.Id));
    }

    [Fact]
    public async Task Sugeridos_SonLosQueManejanLaMarcaYAunNoSurtenElProducto()
    {
        using var client = await ClienteDuenoAsync();
        var bosch = await CatalogoTests.CrearMarcaAsync(client, "Bosch");
        var brembo = await CatalogoTests.CrearMarcaAsync(client, "Brembo");
        var distBosch = await CatalogoTests.CrearProveedorAsync(client, "Dist. Bosch");
        var autopartes = await CatalogoTests.CrearProveedorAsync(client, "Autopartes XY");
        var soloBrembo = await CatalogoTests.CrearProveedorAsync(client, "Solo Brembo");
        var inactivo = await CatalogoTests.CrearProveedorAsync(client, "Inactivo con Bosch");
        await DefinirMarcasAsync(client, distBosch, bosch.Id);
        await DefinirMarcasAsync(client, autopartes, bosch.Id, brembo.Id); // dos proveedores comparten Bosch
        await DefinirMarcasAsync(client, soloBrembo, brembo.Id);
        await DefinirMarcasAsync(client, inactivo, bosch.Id);
        await client.PostAsync($"/api/v1/proveedores/{inactivo}/inactivar", null, Ct);

        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "PB-1", marcaId = bosch.Id });
        await AsignarAsync(client, producto.Id, autopartes, new { });

        var sugeridos = await client.GetFromJsonAsync<List<ProveedorSugeridoDto>>(
            $"/api/v1/productos/{producto.Id}/proveedores/sugeridos", Ct);

        Assert.Equal([distBosch], sugeridos!.Select(s => s.Id));
    }

    [Fact]
    public async Task MarcasDeProveedor_SeReemplazanYNoAceptanMarcasDeOtraEmpresa()
    {
        using var client = await ClienteDuenoAsync();
        using var otra = await ClienteDuenoAsync();
        var ngk = await CatalogoTests.CrearMarcaAsync(client, "NGK");
        var gates = await CatalogoTests.CrearMarcaAsync(client, "Gates");
        var ajena = await CatalogoTests.CrearMarcaAsync(otra, "Ajena");
        var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Proveedor");

        await DefinirMarcasAsync(client, proveedor, ngk.Id, gates.Id);
        var reemplazadas = await DefinirMarcasAsync(client, proveedor, gates.Id);
        var conAjena = await client.PutAsJsonAsync($"/api/v1/proveedores/{proveedor}/marcas", new { marcaIds = new[] { ajena.Id } }, Ct);

        Assert.Equal(["Gates"], reemplazadas.Select(m => m.Nombre));
        Assert.Equal(HttpStatusCode.NotFound, conAjena.StatusCode);
    }

    [Fact]
    public async Task VistaPorProveedor_AgrupaLosProductosPorMarca()
    {
        using var client = await ClienteDuenoAsync();
        var bosch = await CatalogoTests.CrearMarcaAsync(client, "Bosch");
        var brembo = await CatalogoTests.CrearMarcaAsync(client, "Brembo");
        var ngk = await CatalogoTests.CrearMarcaAsync(client, "NGK");
        var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Autopartes XY");
        await DefinirMarcasAsync(client, proveedor, ngk.Id); // marca registrada aún sin productos

        // RN-24: la misma pieza en dos marcas son dos productos con su propio precio.
        var pBosch = await CatalogoTests.CrearProductoAsync(client, new { referencia = "SPK-BOSCH", nombre = "Pastillas Spark", marcaId = bosch.Id, precioVenta = 120000m });
        var pBrembo = await CatalogoTests.CrearProductoAsync(client, new { referencia = "SPK-BREMBO", nombre = "Pastillas Spark", marcaId = brembo.Id, precioVenta = 150000m });
        var sinMarca = await CatalogoTests.CrearProductoAsync(client, new { referencia = "GEN-1", nombre = "Genérico" });
        foreach (var id in new[] { pBosch.Id, pBrembo.Id, sinMarca.Id })
            await AsignarAsync(client, id, proveedor, new { costo = 50000m });

        var grupos = (await client.SeccionAsync<List<GrupoMarcaDto>>($"/api/v1/proveedores/{proveedor}/ficha", "productos", Ct))!;

        Assert.Equal(["Bosch", "Brembo", "NGK", null], grupos.Select(g => g.MarcaNombre));
        Assert.Equal([pBosch.Id], grupos[0].Productos.Select(p => p.Id));
        Assert.Equal(150000m, grupos[1].Productos[0].PrecioVenta);
        Assert.Empty(grupos[2].Productos);
        Assert.Equal([sinMarca.Id], grupos[3].Productos.Select(p => p.Id));
        Assert.Equal(50000m, grupos[0].Productos[0].Costo);
    }

    [Fact]
    public async Task NoSeAsignaUnProveedorInactivoNiUnoDeOtraEmpresa()
    {
        using var client = await ClienteDuenoAsync();
        using var otra = await ClienteDuenoAsync();
        var inactivo = await CatalogoTests.CrearProveedorAsync(client, "Inactivo");
        await client.PostAsync($"/api/v1/proveedores/{inactivo}/inactivar", null, Ct);
        var ajeno = await CatalogoTests.CrearProveedorAsync(otra, "De otra empresa");
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "X-1" });

        var conInactivo = await client.PutAsJsonAsync($"/api/v1/productos/{producto.Id}/proveedores/{inactivo}", new { }, Ct);
        var conAjeno = await client.PutAsJsonAsync($"/api/v1/productos/{producto.Id}/proveedores/{ajeno}", new { }, Ct);
        var alCrear = await client.PostAsJsonAsync("/api/v1/productos",
            new { referencia = "X-2", proveedores = new[] { new { proveedorId = ajeno } } }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, conInactivo.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, conAjeno.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, alCrear.StatusCode);
    }

    [Fact]
    public async Task Vendedor_VeLosProveedoresSinCostoYNoLosCambia()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var proveedor = await CatalogoTests.CrearProveedorAsync(dueno, "Proveedor");
        var producto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "V-1" });
        await AsignarAsync(dueno, producto.Id, proveedor, new { costo = 7000m });

        var tokens = await fixture.LoginAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword, Ct);
        using var vendedor = fixture.CrearCliente(tokens.AccessToken);

        var lista = await vendedor.SeccionAsync<List<ProductoProveedorDto>>($"/api/v1/productos/{producto.Id}/ficha", "proveedores", Ct);
        var cambiar = await vendedor.PutAsJsonAsync($"/api/v1/productos/{producto.Id}/proveedores/{proveedor}", new { costo = 1m }, Ct);

        Assert.Null(Assert.Single(lista!).Costo);
        Assert.Equal(HttpStatusCode.Forbidden, cambiar.StatusCode);
    }

    [Fact]
    public async Task Rls_ProtegeLosProveedoresDeProductos()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        foreach (var empresa in new[] { a, b })
        {
            using var client = await ClienteDuenoAsync(empresa);
            var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Proveedor");
            var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "R-1" });
            await AsignarAsync(client, producto.Id, proveedor, new { });
        }

        await using var db = fixture.CrearCatalogoDbContextApp(new TenantContextSistema(a.TenantId));
        var filas = await db.ProductoProveedores.IgnoreQueryFilters().ToListAsync(Ct);

        Assert.NotEmpty(filas);
        Assert.All(filas, f => Assert.Equal(a.TenantId, f.TenantId));
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private static async Task<List<ProductoProveedorDto>> AsignarAsync(HttpClient client, Guid productoId, Guid proveedorId, object condiciones)
    {
        var response = await client.PutAsJsonAsync($"/api/v1/productos/{productoId}/proveedores/{proveedorId}", condiciones, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<ProductoProveedorDto>>(Ct))!;
    }

    private static async Task<List<MarcaDto>> DefinirMarcasAsync(HttpClient client, Guid proveedorId, params Guid[] marcaIds)
    {
        var response = await client.PutAsJsonAsync($"/api/v1/proveedores/{proveedorId}/marcas", new { marcaIds }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<MarcaDto>>(Ct))!;
    }
}

public sealed record ProductoProveedorDto(
    Guid ProveedorId, string? ProveedorCodigo, string ProveedorNombre, bool ProveedorActivo,
    string? ReferenciaProveedor, decimal? Costo, bool EsPrincipal, int? TiempoEntregaDias);

public sealed record ProveedorSugeridoDto(Guid Id, string? Codigo, string Nombre);

public sealed record ProductoDeProveedorDto(
    Guid Id, string Referencia, string? Nombre, string Estado, decimal? PrecioVenta,
    string? ReferenciaProveedor, decimal? Costo, bool EsPrincipal);

public sealed record GrupoMarcaDto(Guid? MarcaId, string? MarcaNombre, List<ProductoDeProveedorDto> Productos);
