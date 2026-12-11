using System.Net;
using System.Net.Http.Json;
using Inventario.Plataforma.Domain.Sucursales;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>
/// RNF-SEG-01: una empresa nunca ve ni modifica datos de otra. Se prueba cada capa por separado:
/// la API completa, el filtro de EF Core y Row Level Security en PostgreSQL.
/// </summary>
public sealed class AislamientoEntreEmpresasTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Api_CadaDuenoSoloVeLasSucursalesDeSuEmpresa()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);

        var sucursalesA = await ListarSucursalesAsync(a);
        var sucursalesB = await ListarSucursalesAsync(b);

        Assert.All(sucursalesA, s => Assert.Equal(a.TenantId, s.TenantId));
        Assert.All(sucursalesB, s => Assert.Equal(b.TenantId, s.TenantId));
        Assert.Contains(sucursalesA, s => s.Id == a.SucursalId);
        Assert.DoesNotContain(sucursalesA, s => s.Id == b.SucursalId);
    }

    [Fact]
    public async Task Api_SinSesionResponde401()
    {
        using var client = fixture.CrearCliente();
        var response = await client.GetAsync("/api/v1/sucursales", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Api_UnDuenoNoPuedeCrearEmpresas()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var tokens = await fixture.LoginAsync(a.DuenoEmail, a.DuenoPassword, Ct);
        using var client = fixture.CrearCliente(tokens.AccessToken);

        var response = await client.PostAsJsonAsync("/api/v1/admin/empresas", new
        {
            nombreComercial = "Intrusa", duenoNombre = "X", duenoEmail = "x@pruebas.test", duenoPassword = "Clave12345",
        }, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Rls_SinEmpresaEnLaSesionLaBaseNoDevuelveNada()
    {
        await fixture.CrearEmpresaAsync("Empresa A", Ct);

        await using var conn = new NpgsqlConnection(fixture.AppConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM sucursales", conn);

        Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync(Ct))!);
    }

    [Fact]
    public async Task Rls_ProtegeAunqueElCodigoOlvideElFiltroDeEmpresa()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        await fixture.CrearEmpresaAsync("Empresa B", Ct);

        await using var db = fixture.CrearDbContextApp(new TenantContextSistema(a.TenantId));
        // Simula un error de programación: se quita el filtro de EF Core.
        var sucursales = await db.Sucursales.IgnoreQueryFilters().ToListAsync(Ct);

        Assert.NotEmpty(sucursales);
        Assert.All(sucursales, s => Assert.Equal(a.TenantId, s.TenantId));
    }

    [Fact]
    public async Task Rls_ImpideCrearDatosEnOtraEmpresa()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);

        await using var db = fixture.CrearDbContextApp(new TenantContextSistema(a.TenantId));
        db.Sucursales.Add(Sucursal.Crear(b.TenantId, "Intrusa", esPrincipal: false, DateTimeOffset.UtcNow));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, postgres.SqlState); // violación de política RLS
    }

    [Fact]
    public async Task Rls_ImpideModificarDatosDeOtraEmpresa()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);

        await using var db = fixture.CrearDbContextApp(new TenantContextSistema(a.TenantId));
        var filas = await db.Database.ExecuteSqlAsync(
            $"UPDATE sucursales SET nombre = 'Hackeada' WHERE id = {b.SucursalId}", Ct);

        Assert.Equal(0, filas);
    }

    [Fact]
    public async Task Elevacion_PermiteVerTodoYTerminaAlLiberarse()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        var contexto = new TenantContextSistema();

        await using var db = fixture.CrearDbContextApp(contexto);
        List<Guid> elevadas;
        using (contexto.ElevarAccesoSistema())
        {
            elevadas = await db.Sucursales.Select(s => s.TenantId).ToListAsync(Ct);
        }
        var sinElevar = await db.Sucursales.CountAsync(Ct);

        Assert.Contains(a.TenantId, elevadas);
        Assert.Contains(b.TenantId, elevadas);
        Assert.Equal(0, sinElevar);
    }

    private async Task<List<SucursalDto>> ListarSucursalesAsync(EmpresaPrueba empresa)
    {
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        using var client = fixture.CrearCliente(tokens.AccessToken);
        return (await client.GetFromJsonAsync<List<SucursalDto>>("/api/v1/sucursales", Ct))!;
    }
}
