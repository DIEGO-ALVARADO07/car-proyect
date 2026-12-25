using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-AUD-01 y 02: bitácora de auditoría de productos, inventario, ventas, caja, usuarios y configuración.</summary>
public sealed class AuditoriaTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Bitacora_RegistraQuienYQueCambioConValoresAntesYDespues()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);

        var producto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "AUD-1", nombre = "Bujía", precioVenta = 10_000m, costo = 5_000m });
        var ajuste = await dueno.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = producto.Id, cantidadFinal = 4m, motivo = "Conteo inicial" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ajuste.StatusCode);

        var creado = Assert.Single(await BitacoraAsync(dueno, $"entidad=productos&entidadId={producto.Id}"));
        Assert.Equal(("crear", "Dueño de Repuestos"), (creado.Accion, creado.UsuarioNombre));
        Assert.Equal("AUD-1", creado.ValoresNuevos!.Value.GetProperty("referencia").GetString());
        Assert.Equal(empresa.TenantId, creado.TenantId);

        var ajusteRegistrado = Assert.Single(await BitacoraAsync(dueno, "entidad=movimientos_inventario"));
        Assert.Equal(("ajuste_manual", 4m),
            (ajusteRegistrado.ValoresNuevos!.Value.GetProperty("tipo").GetString(), ajusteRegistrado.ValoresNuevos!.Value.GetProperty("cantidad").GetDecimal()));

        // Al modificar quedan solo los campos que cambiaron, antes y después.
        using var vendedor = await ClienteVendedorAsync(empresa);
        var usuarioVendedor = (await BitacoraAsync(dueno, "entidad=usuarios&accion=crear"))[0].EntidadId!.Value; // el más reciente
        var descuento = await dueno.PutAsJsonAsync($"/api/v1/usuarios/{usuarioVendedor}",
            new { nombre = "Vendedor de prueba", rol = "VENDEDOR", descuentoMaximoPct = 10m }, Ct);
        Assert.Equal(HttpStatusCode.OK, descuento.StatusCode);
        var cambio = Assert.Single(await BitacoraAsync(dueno, $"entidad=usuarios&entidadId={usuarioVendedor}&accion=modificar"));
        Assert.Equal(0m, cambio.ValoresAnteriores!.Value.GetProperty("descuentoMaximoPct").GetDecimal());
        Assert.Equal(10m, cambio.ValoresNuevos!.Value.GetProperty("descuentoMaximoPct").GetDecimal());

        // Iniciar sesión no deja ruido, y la contraseña nunca llega a la bitácora.
        var delUsuario = await BitacoraAsync(dueno, $"entidad=usuarios&entidadId={usuarioVendedor}");
        Assert.Equal(["modificar", "crear"], delUsuario.Select(r => r.Accion));
        Assert.All(delUsuario, r => Assert.DoesNotContain("password", r.ValoresNuevos?.GetRawText() ?? "", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Bitacora_NombraLosCambiosDeEstadoYSeDeshaceConElCambio()
    {
        using var client = await ClienteDuenoAsync();
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "AUD-2", nombre = "Filtro", precioVenta = 8_000m, costo = 4_000m });
        await client.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = 5m, motivo = "Inicial" }, Ct);
        var sesion = await AbrirCajaAsync(client);

        var anulada = await VenderAsync(client, producto.Id);
        var noAnulada = await VenderAsync(client, producto.Id);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/ventas/{anulada}/anular", new { motivo = "Error" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/caja/sesiones/{sesion}/cerrar", new { efectivoContado = 8_000m }, Ct)).StatusCode);

        // Con la caja cerrada la anulación falla (no hay dónde devolver el dinero): su rastro tampoco queda.
        var fallida = await client.PostAsJsonAsync($"/api/v1/ventas/{noAnulada}/anular", new { motivo = "Error" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, fallida.StatusCode);

        var ventas = await BitacoraAsync(client, "entidad=ventas");
        var registro = Assert.Single(ventas); // las ventas nuevas no se auditan; la anulación sí
        Assert.Equal(("estado_anulada", (Guid?)anulada), (registro.Accion, registro.EntidadId));
        Assert.Equal("Error", registro.ValoresNuevos!.Value.GetProperty("motivoAnulacion").GetString());
        var cierre = Assert.Single(await BitacoraAsync(client, "entidad=sesiones_caja"));
        Assert.Equal(("estado_cerrada", (Guid?)sesion), (cierre.Accion, cierre.EntidadId));
    }

    [Fact]
    public async Task Bitacora_SoloLaVeElDuenoDeCadaEmpresaYNoSeEditaNiSeBorra()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        using var duenoA = await ClienteDuenoAsync(a);
        using var duenoB = await ClienteDuenoAsync(b);
        var config = await duenoA.PutAsJsonAsync("/api/v1/empresa/configuracion", new { permitirStockNegativo = true }, Ct);
        Assert.Equal(HttpStatusCode.OK, config.StatusCode);

        Assert.Single(await BitacoraAsync(duenoA, "entidad=configuraciones_empresa"));
        Assert.Empty(await BitacoraAsync(duenoB, "entidad=configuraciones_empresa"));

        using var vendedor = await ClienteVendedorAsync(a);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/auditoria", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await duenoA.GetAsync("/api/v1/admin/auditoria", Ct)).StatusCode);

        // El Super Admin ve la de cualquier empresa (soporte).
        var sa = await fixture.LoginAsync(ApiFixture.SuperAdminEmail, ApiFixture.SuperAdminPassword, Ct);
        using var admin = fixture.CrearCliente(sa.AccessToken);
        var deA = await admin.GetFromJsonAsync<PaginaDto<RegistroAuditoriaDto>>(
            $"/api/v1/admin/auditoria?tenantId={a.TenantId}&entidad=configuraciones_empresa", Ct);
        Assert.Equal(a.TenantId, Assert.Single(deA!.Items).TenantId);

        await using var db = fixture.CrearDbContextApp(new TenantContextSistema(a.TenantId));
        Assert.All(await db.Auditoria.IgnoreQueryFilters().ToListAsync(Ct), r => Assert.Equal(a.TenantId, r.TenantId));
        foreach (var sql in new[] { "UPDATE auditoria SET accion = 'x'", "DELETE FROM auditoria" })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, Ct));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
    }

    // ---------- Ayudas ----------

    private static async Task<List<RegistroAuditoriaDto>> BitacoraAsync(HttpClient client, string filtros) =>
        (await client.GetFromJsonAsync<PaginaDto<RegistroAuditoriaDto>>($"/api/v1/auditoria?{filtros}", Ct))!.Items;

    private static async Task<Guid> AbrirCajaAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> VenderAsync(HttpClient client, Guid productoId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", new
        {
            lineas = new[] { new { productoId, cantidad = 1m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = 8_000m } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private async Task<HttpClient> ClienteVendedorAsync(EmpresaPrueba empresa)
    {
        var email = await fixture.CrearVendedorAsync(empresa, Ct);
        var tokens = await fixture.LoginAsync(email, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }
}

public sealed record RegistroAuditoriaDto(
    Guid Id, DateTimeOffset Fecha, Guid? TenantId, Guid? UsuarioId, string? UsuarioNombre, string Accion, string Entidad,
    Guid? EntidadId, JsonElement? ValoresAnteriores, JsonElement? ValoresNuevos, string? Ip);
