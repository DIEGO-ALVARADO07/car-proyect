using System.Net.Http.Headers;
using System.Net.Http.Json;
using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Inventario.IntegrationTests.ApiFixture))]

namespace Inventario.IntegrationTests;

/// <summary>
/// Levanta un PostgreSQL 18 temporal en Docker, aplica las migraciones con el administrador
/// y arranca la API real conectada como inventario_app (sin privilegios, sujeto a RLS).
/// Se comparte entre todas las pruebas del ensamblado.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string SuperAdminEmail = "superadmin@pruebas.test";
    public const string SuperAdminPassword = "SuperAdmin123";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private WebApplicationFactory<Program>? _factory;

    public string AdminConnectionString { get; private set; } = string.Empty;
    public string AppConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        AdminConnectionString = _postgres.GetConnectionString();

        var options = new DbContextOptionsBuilder<PlataformaDbContext>();
        options.UseInventarioNpgsql(AdminConnectionString, PlataformaDbContext.Modulo);
        await using (var db = new PlataformaDbContext(options.Options, new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }

        // La migración crea inventario_app sin login; aquí se le da contraseña, como haría el servidor.
        var appPassword = $"App{Guid.NewGuid():N}";
        await using (var conn = new NpgsqlConnection(AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"ALTER ROLE inventario_app LOGIN PASSWORD '{appPassword}'", conn);
            await cmd.ExecuteNonQueryAsync();
        }

        AppConnectionString = new NpgsqlConnectionStringBuilder(AdminConnectionString)
        {
            Username = "inventario_app",
            Password = appPassword,
        }.ConnectionString;

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Testing");
            web.UseSetting("ConnectionStrings:Inventario", AppConnectionString);
            web.UseSetting("Jwt:SigningKey", Convert.ToBase64String(Guid.NewGuid().ToByteArray()) + Guid.NewGuid().ToString("N"));
            web.UseSetting("SuperAdmin:Email", SuperAdminEmail);
            web.UseSetting("SuperAdmin:Password", SuperAdminPassword);
            web.UseSetting("Seguridad:LoginIntentosPorMinuto", "1000");
        });
        _ = _factory.Server; // arranca la API (crea el Super Admin inicial)
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public HttpClient CrearCliente(string? accessToken = null)
    {
        var client = _factory!.CreateClient();
        if (accessToken is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    /// <summary>DbContext de la API para una empresa dada, conectado como inventario_app.</summary>
    public PlataformaDbContext CrearDbContextApp(TenantContextBase tenantContext)
    {
        var options = new DbContextOptionsBuilder<PlataformaDbContext>();
        options.UseInventarioNpgsql(AppConnectionString, PlataformaDbContext.Modulo);
        return new PlataformaDbContext(options.Options, tenantContext);
    }

    public async Task<Tokens> LoginAsync(string email, string password, CancellationToken ct)
    {
        using var client = CrearCliente();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password }, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Tokens>(ct))!;
    }

    /// <summary>Crea una empresa nueva (con su Dueño) usando el Super Admin. Datos únicos por llamada.</summary>
    public async Task<EmpresaPrueba> CrearEmpresaAsync(string nombre, CancellationToken ct)
    {
        var sa = await LoginAsync(SuperAdminEmail, SuperAdminPassword, ct);
        using var client = CrearCliente(sa.AccessToken);
        var email = $"dueno.{Guid.NewGuid():N}@pruebas.test";
        const string password = "ClaveDueno123";

        var response = await client.PostAsJsonAsync("/api/v1/admin/empresas", new
        {
            nombreComercial = $"{nombre} {Guid.NewGuid():N}",
            nombreSucursal = $"Sucursal de {nombre}",
            duenoNombre = $"Dueño de {nombre}",
            duenoEmail = email,
            duenoPassword = password,
        }, ct);
        response.EnsureSuccessStatusCode();
        var creada = (await response.Content.ReadFromJsonAsync<EmpresaCreadaDto>(ct))!;
        return new EmpresaPrueba(creada.TenantId, creada.SucursalId, email, password);
    }
}

public sealed record Tokens(string AccessToken, DateTimeOffset AccessTokenExpiraEn, string RefreshToken, DateTimeOffset RefreshTokenExpiraEn);

public sealed record EmpresaCreadaDto(Guid TenantId, Guid SucursalId, Guid DuenoId);

public sealed record EmpresaPrueba(Guid TenantId, Guid SucursalId, string DuenoEmail, string DuenoPassword);

public sealed record SucursalDto(Guid Id, Guid TenantId, string Nombre, string? Ciudad, bool EsPrincipal, bool Activa);
