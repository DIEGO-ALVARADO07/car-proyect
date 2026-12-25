using System.Net.Http.Headers;
using System.Net.Http.Json;
using Inventario.Caja.Infrastructure.Persistence;
using Inventario.Calendario.Infrastructure.Persistence;
using Inventario.Cartera.Infrastructure.Persistence;
using Inventario.Catalogo.Infrastructure.Persistence;
using Inventario.Compras.Infrastructure.Persistence;
using Inventario.Existencias.Infrastructure.Persistence;
using Inventario.Importacion.Infrastructure.Persistence;
using Inventario.Notificaciones.Application;
using Inventario.Notificaciones.Infrastructure.Persistence;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.Proveedores.Infrastructure.Persistence;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Inventario.Ventas.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
    public const string TwilioAuthToken = "token-twilio-de-pruebas";
    public const string TwilioUrlPublica = "https://api.pruebas.test";
    public const string OrigenWeb = "https://app.pruebas.test";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private WebApplicationFactory<Program>? _factory;

    /// <summary>Carpeta temporal para los archivos que suben las pruebas (facturas PDF); se borra al final.</summary>
    private readonly string _almacen = Path.Combine(Path.GetTempPath(), $"inventario-pruebas-{Guid.NewGuid():N}");

    /// <summary>Registra lo que la API habría enviado por push y WhatsApp.</summary>
    public EnviadoresFalsos Enviadores { get; } = new();

    /// <summary>Registra los correos que la API habría enviado (invitaciones, recuperación).</summary>
    public CorreosFalsos Correos { get; } = new();

    /// <summary>Servicios de la API (para despachar envíos y correr tareas programadas en las pruebas).</summary>
    public IServiceProvider Servicios => _factory!.Services;

    public string AdminConnectionString { get; private set; } = string.Empty;
    public string AppConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        AdminConnectionString = _postgres.GetConnectionString();

        // Mismo orden que en producción: Plataforma primero (tenants y funciones de RLS).
        await using (var db = new PlataformaDbContext(OpcionesAdmin<PlataformaDbContext>(PlataformaDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new ProveedoresDbContext(OpcionesAdmin<ProveedoresDbContext>(ProveedoresDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new CatalogoDbContext(OpcionesAdmin<CatalogoDbContext>(CatalogoDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new ExistenciasDbContext(OpcionesAdmin<ExistenciasDbContext>(ExistenciasDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new ImportacionDbContext(OpcionesAdmin<ImportacionDbContext>(ImportacionDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new CajaDbContext(OpcionesAdmin<CajaDbContext>(CajaDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new VentasDbContext(OpcionesAdmin<VentasDbContext>(VentasDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new CarteraDbContext(OpcionesAdmin<CarteraDbContext>(CarteraDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new ComprasDbContext(OpcionesAdmin<ComprasDbContext>(ComprasDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new CalendarioDbContext(OpcionesAdmin<CalendarioDbContext>(CalendarioDbContext.Modulo), new TenantContextSistema()))
        {
            await db.Database.MigrateAsync();
        }
        await using (var db = new NotificacionesDbContext(OpcionesAdmin<NotificacionesDbContext>(NotificacionesDbContext.Modulo), new TenantContextSistema()))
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
            web.UseSetting("Seguridad:RenovacionesPorMinuto", "1000");
            web.UseSetting("Seguridad:PeticionesPorMinuto", "10000");
            web.UseSetting("Almacenamiento:Ruta", _almacen);
            // Las pruebas despachan y corren las tareas a mano; los envíos van a enviadores falsos.
            web.UseSetting("Notificaciones:Trabajos:Activo", "false");
            // Las importaciones confirmadas las guarda el servicio de verdad; revisa seguido lo que quedó a medias.
            web.UseSetting("Importacion:SegundosRevision", "1");
            web.UseSetting("Importacion:EmpresasALaVez", "4");
            // Firma de los webhooks de Twilio (los envíos reales los reemplaza EnviadoresFalsos).
            web.UseSetting("Twilio:AuthToken", TwilioAuthToken);
            web.UseSetting("Twilio:UrlPublica", TwilioUrlPublica);
            web.UseSetting("Web:OrigenesPermitidos:0", OrigenWeb);
            // Configuración web de Firebase (pública) para el push en el navegador; los envíos son falsos.
            web.UseSetting("Firebase:Web:ApiKey", "clave-web-prueba");
            web.UseSetting("Firebase:Web:AuthDomain", "prueba.firebaseapp.com");
            web.UseSetting("Firebase:Web:ProjectId", "prueba");
            web.UseSetting("Firebase:Web:MessagingSenderId", "123456");
            web.UseSetting("Firebase:Web:AppId", "1:123456:web:abc");
            web.UseSetting("Firebase:Web:VapidKey", "vapid-prueba");
            web.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEnviadorPush>();
                services.RemoveAll<IEnviadorWhatsApp>();
                services.AddSingleton<IEnviadorPush>(Enviadores);
                services.AddSingleton<IEnviadorWhatsApp>(Enviadores);
                services.RemoveAll<IEnviadorCorreo>();
                services.AddSingleton<IEnviadorCorreo>(Correos);
            });
        });
        _ = _factory.Server; // arranca la API (crea el Super Admin inicial)
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
        if (Directory.Exists(_almacen)) Directory.Delete(_almacen, recursive: true);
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

    /// <summary>DbContext del Catálogo para una empresa dada, conectado como inventario_app.</summary>
    public CatalogoDbContext CrearCatalogoDbContextApp(TenantContextBase tenantContext)
    {
        var options = new DbContextOptionsBuilder<CatalogoDbContext>();
        options.UseInventarioNpgsql(AppConnectionString, CatalogoDbContext.Modulo);
        return new CatalogoDbContext(options.Options, tenantContext);
    }
    /// <summary>DbContext de Inventario (kardex y existencias) para una empresa dada, conectado como inventario_app.</summary>
    public ExistenciasDbContext CrearExistenciasDbContextApp(TenantContextBase tenantContext)
    {
        var options = new DbContextOptionsBuilder<ExistenciasDbContext>();
        options.UseInventarioNpgsql(AppConnectionString, ExistenciasDbContext.Modulo);
        return new ExistenciasDbContext(options.Options, tenantContext);
    }

    /// <summary>DbContext de Importación para una empresa dada, conectado como inventario_app.</summary>
    public ImportacionDbContext CrearImportacionDbContextApp(TenantContextBase tenantContext)
    {
        var options = new DbContextOptionsBuilder<ImportacionDbContext>();
        options.UseInventarioNpgsql(AppConnectionString, ImportacionDbContext.Modulo);
        return new ImportacionDbContext(options.Options, tenantContext);
    }

    /// <summary>DbContext de Ventas para una empresa dada, conectado como inventario_app.</summary>
    public VentasDbContext CrearVentasDbContextApp(TenantContextBase tenantContext)
    {
        var options = new DbContextOptionsBuilder<VentasDbContext>();
        options.UseInventarioNpgsql(AppConnectionString, VentasDbContext.Modulo);
        return new VentasDbContext(options.Options, tenantContext);
    }

    /// <summary>DbContext de Cartera para una empresa dada, conectado como inventario_app.</summary>
    public CarteraDbContext CrearCarteraDbContextApp(TenantContextBase tenantContext)
    {
        var options = new DbContextOptionsBuilder<CarteraDbContext>();
        options.UseInventarioNpgsql(AppConnectionString, CarteraDbContext.Modulo);
        return new CarteraDbContext(options.Options, tenantContext);
    }

    /// <summary>DbContext de Compras para una empresa dada, conectado como inventario_app.</summary>
    public ComprasDbContext CrearComprasDbContextApp(TenantContextBase tenantContext)
    {
        var options = new DbContextOptionsBuilder<ComprasDbContext>();
        options.UseInventarioNpgsql(AppConnectionString, ComprasDbContext.Modulo);
        return new ComprasDbContext(options.Options, tenantContext);
    }

    /// <summary>DbContext del Calendario para una empresa dada, conectado como inventario_app.</summary>
    public CalendarioDbContext CrearCalendarioDbContextApp(TenantContextBase tenantContext)
    {
        var options = new DbContextOptionsBuilder<CalendarioDbContext>();
        options.UseInventarioNpgsql(AppConnectionString, CalendarioDbContext.Modulo);
        return new CalendarioDbContext(options.Options, tenantContext);
    }

    /// <summary>DbContext de Proveedores para una empresa dada, conectado como inventario_app.</summary>
    public ProveedoresDbContext CrearProveedoresDbContextApp(TenantContextBase tenantContext)
    {
        var options = new DbContextOptionsBuilder<ProveedoresDbContext>();
        options.UseInventarioNpgsql(AppConnectionString, ProveedoresDbContext.Modulo);
        return new ProveedoresDbContext(options.Options, tenantContext);
    }

    /// <summary>
    /// Crea un usuario con el rol Vendedor en la empresa. (Todavía no hay endpoint para invitar
    /// usuarios; se inserta con el administrador.) Devuelve el correo; la contraseña es la del Dueño.
    /// </summary>
    public async Task<string> CrearVendedorAsync(EmpresaPrueba empresa, CancellationToken ct, decimal descuentoMaximoPct = 0)
    {
        var email = $"vendedor.{Guid.NewGuid():N}@pruebas.test";
        var hash = new PasswordHasher<Usuario>().HashPassword(null!, empresa.DuenoPassword);

        await using var db = new PlataformaDbContext(
            OpcionesAdmin<PlataformaDbContext>(PlataformaDbContext.Modulo), new TenantContextSistema(empresa.TenantId));
        var vendedor = Usuario.CrearDeEmpresa(empresa.TenantId, "Vendedor de prueba", email, hash, Rol.VendedorId, DateTimeOffset.UtcNow);
        vendedor.DefinirDescuentoMaximo(descuentoMaximoPct, DateTimeOffset.UtcNow);
        db.Usuarios.Add(vendedor);
        await db.SaveChangesAsync(ct);
        return email;
    }

    private DbContextOptions<TContext> OpcionesAdmin<TContext>(string modulo) where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>();
        options.UseInventarioNpgsql(AdminConnectionString, modulo);
        return options.Options;
    }

    public async Task<Tokens> LoginAsync(string email, string password, CancellationToken ct)
    {
        using var client = CrearCliente();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password }, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Tokens>(ct))!;
    }

    /// <summary>Crea una empresa nueva (con su Dueño) usando el Super Admin. Datos únicos por llamada.</summary>
    public async Task<EmpresaPrueba> CrearEmpresaAsync(string nombre, CancellationToken ct, string? plantillaCodigo = null, string? planCodigo = null)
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
            plantillaCodigo,
            planCodigo,
        }, ct);
        response.EnsureSuccessStatusCode();
        var creada = (await response.Content.ReadFromJsonAsync<EmpresaCreadaDto>(ct))!;
        return new EmpresaPrueba(creada.TenantId, creada.SucursalId, email, password);
    }
}

public sealed record Tokens(string AccessToken, DateTimeOffset AccessTokenExpiraEn, string RefreshToken, DateTimeOffset RefreshTokenExpiraEn, SesionPruebaDto Usuario);

public sealed record SesionPruebaDto(Guid Id, string Nombre, string Email, Guid? TenantId, List<string> Roles, List<string> Permisos);

public sealed record EmpresaCreadaDto(Guid TenantId, Guid SucursalId, Guid DuenoId);

public sealed record EmpresaPrueba(Guid TenantId, Guid SucursalId, string DuenoEmail, string DuenoPassword);

public sealed record SucursalDto(Guid Id, Guid TenantId, string Nombre, string? Ciudad, bool EsPrincipal, bool Activa);
