using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-INV-01/02/03/05 y RN-04: kardex, existencias por sucursal y ajustes manuales.</summary>
public sealed class InventarioTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ajustes_ActualizanExistenciaKardexYStockDelProducto()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "INV-1", costo = 5000m });

        var inicial = await AjustarAsync(client, new { productoId = producto.Id, cantidadFinal = 10, motivo = "Conteo inicial" });
        var salida = await AjustarAsync(client, new { productoId = producto.Id, diferencia = -3, motivo = "Pieza dañada" });

        var existencias = await client.SeccionAsync<ExistenciasProductoDto>($"/api/v1/productos/{producto.Id}/ficha", "existencias", Ct);
        var kardex = await KardexAsync(client, producto.Id, "");
        var detalle = await client.GetFromJsonAsync<ProductoDto>($"/api/v1/productos/{producto.Id}", Ct);

        Assert.Equal(10m, inicial.Cantidad);
        Assert.Equal(10m, inicial.SaldoResultante);
        Assert.Equal("ajuste_manual", inicial.Tipo);
        Assert.Equal(5000m, inicial.CostoUnitario); // costo promedio del momento
        Assert.Equal(-3m, salida.Cantidad);
        Assert.Equal(7m, salida.SaldoResultante);

        Assert.Equal(7m, existencias!.Total);
        var principal = Assert.Single(existencias.Sucursales);
        Assert.True(principal.EsPrincipal);
        Assert.Equal(7m, principal.Cantidad);
        Assert.Equal(7m, detalle!.Stock);

        Assert.Equal(2, kardex.Total);
        Assert.Equal([salida.Id, inicial.Id], kardex.Items.Select(m => m.Id)); // más reciente primero
        Assert.Equal("Pieza dañada", kardex.Items[0].Motivo);
    }

    [Fact]
    public async Task Ajuste_NoDejaStockNegativoNiRegistraNada()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "INV-NEG" });
        await AjustarAsync(client, new { productoId = producto.Id, cantidadFinal = 2, motivo = "Conteo" });

        var response = await client.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = producto.Id, diferencia = -5, motivo = "Salida" }, Ct);

        await AssertProblemaAsync(response, HttpStatusCode.Conflict, "inventario.stock_insuficiente");
        Assert.Equal(1, (await KardexAsync(client, producto.Id, "")).Total);
        Assert.Equal(2m, (await client.GetFromJsonAsync<ProductoDto>($"/api/v1/productos/{producto.Id}", Ct))!.Stock);
    }

    [Theory]
    [InlineData("""{"diferencia": 1}""", "inventario.datos")]                              // sin motivo
    [InlineData("""{"cantidadFinal": 5, "diferencia": 1, "motivo": "x"}""", "inventario.ajuste")] // las dos
    [InlineData("""{"motivo": "x"}""", "inventario.ajuste")]                                // ninguna
    [InlineData("""{"diferencia": 0.0001, "motivo": "x"}""", "inventario.datos")]          // 4 decimales
    [InlineData("""{"cantidadFinal": 0, "motivo": "x"}""", "inventario.sin_cambios")]      // ya está en 0
    public async Task Ajuste_InvalidoSeRechaza(string cuerpo, string codigo)
    {
        using var client = await ClienteDuenoAsync();
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "INV-V" });
        var datos = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(cuerpo)!;
        datos["productoId"] = JsonSerializer.SerializeToElement(producto.Id);

        var response = await client.PostAsJsonAsync("/api/v1/inventario/ajustes", datos, Ct);

        await AssertProblemaAsync(response, HttpStatusCode.BadRequest, codigo);
        Assert.Equal(0, (await KardexAsync(client, producto.Id, "")).Total);
    }

    [Fact]
    public async Task AjustesSimultaneos_NoPierdenNiRepitenSaldos()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var client = await ClienteDuenoAsync(empresa);
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "INV-C" });

        // Diez clientes a la vez: con la fila bloqueada, cada uno ve el saldo del anterior.
        var tareas = Enumerable.Range(0, 10).Select(async _ =>
        {
            using var c = await ClienteDuenoAsync(empresa);
            return await AjustarAsync(c, new { productoId = producto.Id, diferencia = 1, motivo = "Entrada" });
        });
        var movimientos = await Task.WhenAll(tareas);

        Assert.Equal(Enumerable.Range(1, 10).Select(i => (decimal)i), movimientos.Select(m => m.SaldoResultante).Order());
        Assert.Equal(10m, (await client.GetFromJsonAsync<ProductoDto>($"/api/v1/productos/{producto.Id}", Ct))!.Stock);
    }

    [Fact]
    public async Task Kardex_FiltraPorTipoYFecha()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "INV-K" });
        for (var i = 1; i <= 3; i++)
            await AjustarAsync(client, new { productoId = producto.Id, diferencia = i, motivo = $"Entrada {i}" });

        var ajustes = await KardexAsync(client, producto.Id, "?tipo=AJUSTE_MANUAL&tamano=2");
        var ventas = await KardexAsync(client, producto.Id, "?tipo=venta");
        var futuro = await KardexAsync(client, producto.Id,
            $"?desde={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"))}");
        var tipoMalo = await client.GetAsync($"/api/v1/productos/{producto.Id}/kardex?tipo=regalo", Ct);

        Assert.Equal(3, ajustes.Total);
        Assert.Equal(2, ajustes.Items.Count);
        Assert.Equal(6m, ajustes.Items[0].SaldoResultante);
        Assert.Equal(0, ventas.Total);
        Assert.Equal(0, futuro.Total);
        await AssertProblemaAsync(tipoMalo, HttpStatusCode.BadRequest, "inventario.tipo");
    }

    [Fact]
    public async Task Vendedor_VeStockYKardexSinCostosPeroNoAjusta()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var producto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "INV-VEN", costo = 1000m });
        await AjustarAsync(dueno, new { productoId = producto.Id, cantidadFinal = 4, motivo = "Conteo" });

        var tokens = await fixture.LoginAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword, Ct);
        using var vendedor = fixture.CrearCliente(tokens.AccessToken);

        var existencias = await vendedor.SeccionAsync<ExistenciasProductoDto>($"/api/v1/productos/{producto.Id}/ficha", "existencias", Ct);
        var kardex = await KardexAsync(vendedor, producto.Id, "");
        var ajuste = await vendedor.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = producto.Id, diferencia = 1, motivo = "x" }, Ct);

        Assert.Equal(4m, existencias!.Total);
        Assert.Null(Assert.Single(kardex.Items).CostoUnitario);
        Assert.Equal(HttpStatusCode.Forbidden, ajuste.StatusCode);
    }

    [Fact]
    public async Task OtraEmpresa_NoVeNiAjustaElProducto()
    {
        using var clienteA = await ClienteDuenoAsync();
        using var clienteB = await ClienteDuenoAsync();
        var producto = await CatalogoTests.CrearProductoAsync(clienteA, new { referencia = "INV-A" });

        var ajuste = await clienteB.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = producto.Id, diferencia = 1, motivo = "x" }, Ct);
        var existencias = await clienteB.GetAsync($"/api/v1/productos/{producto.Id}/ficha", Ct);

        await AssertProblemaAsync(ajuste, HttpStatusCode.NotFound, "producto.no_encontrado");
        Assert.Equal(HttpStatusCode.NotFound, existencias.StatusCode);
    }

    [Fact]
    public async Task Rls_AislaElKardexYNoDejaEditarlo()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        foreach (var empresa in new[] { a, b })
        {
            using var client = await ClienteDuenoAsync(empresa);
            var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "R-1" });
            await AjustarAsync(client, new { productoId = producto.Id, cantidadFinal = 3, motivo = "Conteo" });
        }

        await using var db = fixture.CrearExistenciasDbContextApp(new TenantContextSistema(a.TenantId));
        var movimientos = await db.Movimientos.IgnoreQueryFilters().ToListAsync(Ct);
        var existencias = await db.Existencias.IgnoreQueryFilters().ToListAsync(Ct);

        Assert.NotEmpty(movimientos);
        Assert.All(movimientos, m => Assert.Equal(a.TenantId, m.TenantId));
        Assert.All(existencias, e => Assert.Equal(a.TenantId, e.TenantId));

        // RN-04: el usuario de la aplicación no puede modificar ni borrar el kardex.
        var editar = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE movimientos_inventario SET motivo = 'cambiado'", Ct));
        var borrar = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("DELETE FROM movimientos_inventario", Ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, editar.SqlState);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, borrar.SqlState);
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private static async Task<MovimientoDto> AjustarAsync(HttpClient client, object ajuste)
    {
        var response = await client.PostAsJsonAsync("/api/v1/inventario/ajustes", ajuste, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MovimientoDto>(Ct))!;
    }

    private static async Task<PaginaDto<MovimientoDto>> KardexAsync(HttpClient client, Guid productoId, string filtros) =>
        (await client.GetFromJsonAsync<PaginaDto<MovimientoDto>>($"/api/v1/productos/{productoId}/kardex{filtros}", Ct))!;

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        Assert.Equal(estado, response.StatusCode);
        var problema = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(codigo, problema.GetProperty("code").GetString());
    }
}

public sealed record MovimientoDto(
    Guid Id, Guid ProductoId, Guid SucursalId, string SucursalNombre, string Tipo, decimal Cantidad,
    decimal? CostoUnitario, decimal SaldoResultante, string? DocumentoTipo, Guid? DocumentoId, string? Motivo,
    Guid UsuarioId, DateTimeOffset Fecha);

public sealed record ExistenciaSucursalDto(Guid SucursalId, string SucursalNombre, bool EsPrincipal, decimal Cantidad);

public sealed record ExistenciasProductoDto(
    Guid ProductoId, string Referencia, string? Nombre, string UnidadMedida, decimal Total, List<ExistenciaSucursalDto> Sucursales);
