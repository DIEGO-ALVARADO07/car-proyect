using Inventario.Plataforma.Application.Usuarios;
using Inventario.SharedKernel.Infrastructure.Correo;
using Microsoft.AspNetCore.HttpOverrides;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Inventario.Api.Endpoints;
using Inventario.Api.Persistencia;
using Inventario.Api.Seguridad;
using Inventario.Caja.Application;
using Inventario.Caja.Infrastructure;
using Inventario.Calendario.Application;
using Inventario.Calendario.Infrastructure;
using Inventario.Cartera.Application;
using Inventario.Cartera.Infrastructure;
using Inventario.Compras.Application;
using Inventario.Compras.Infrastructure;
using Inventario.Finanzas.Application;
using Inventario.Finanzas.Infrastructure;
using Inventario.Notificaciones.Application;
using Inventario.Notificaciones.Infrastructure;
using Inventario.Catalogo.Application;
using Inventario.Catalogo.Infrastructure;
using Inventario.Existencias.Application;
using Inventario.Existencias.Infrastructure;
using Inventario.Importacion.Application;
using Inventario.Importacion.Infrastructure;
using Inventario.Plataforma.Application;
using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Infrastructure;
using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.Proveedores.Application;
using Inventario.Proveedores.Infrastructure;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Archivos;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Inventario.Ventas.Application;
using Inventario.Ventas.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

// "Inventario.Api migrar" solo pone la base de datos al día y termina (ver Migrador).
if (args is [Migrador.Comando]) return await Migrador.EjecutarAsync();

var builder = WebApplication.CreateBuilder(args);

// El archivo más grande que se acepta es de 10 MB (más lo que ocupa el formulario). Sin el encabezado
// "Server": no hace falta contar qué programa responde.
builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = 11 * 1024 * 1024;
});

// ---------- Configuración y secretos ----------
// Nada sensible vive en appsettings: en desarrollo viene de "dotnet user-secrets" y en
// producción de variables de entorno (ConnectionStrings__Inventario, Jwt__SigningKey...).
var connectionString = builder.Configuration.GetConnectionString(NpgsqlModuleOptions.ConnectionStringName)
    ?? throw new InvalidOperationException(
        $"Falta la cadena de conexión '{NpgsqlModuleOptions.ConnectionStringName}'. Ver README, sección Backend.");

builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Falta la sección 'Jwt' (Jwt:SigningKey es un secreto).");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ContextoTrabajo>();
builder.Services.AddScoped<HttpTenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<HttpTenantContext>());
builder.Services.AddScoped<IContextoAuditoria>(sp => sp.GetRequiredService<HttpTenantContext>());
builder.Services.AddScoped<IUsuarioActual, HttpUsuarioActual>();
builder.Services.AddSingleton<ITokenService, JwtTokenService>();

// Archivos que suben los usuarios (facturas PDF de proveedores). En producción, Almacenamiento__Ruta
// debe apuntar a un volumen persistente con copia de seguridad.
builder.Services.AddSingleton<IAlmacenArchivos>(new AlmacenArchivosLocal(
    builder.Configuration["Almacenamiento:Ruta"] ?? Path.Combine(builder.Environment.ContentRootPath, "almacen")));

// Correo del sistema (invitaciones y recuperación de contraseña). Sin credenciales SMTP no se envía
// y la invitación devuelve el enlace para entregarlo por otro medio.
builder.Services.AddSingleton(builder.Configuration.GetSection(OpcionesCorreo.Seccion).Get<OpcionesCorreo>() ?? new OpcionesCorreo());
builder.Services.AddSingleton<IEnviadorCorreo, EnviadorCorreoSmtp>();
// Exportaciones a Excel de todos los módulos (RF-REP-01).
builder.Services.AddSingleton<IGeneradorExcel, GeneradorExcel>();
builder.Services.AddSingleton<IGeneradorPdf, GeneradorPdf>();
builder.Services.AddSingleton<ILectorExcel, LectorExcel>();
// Dirección de la aplicación web: los enlaces de los correos llevan a sus pantallas.
builder.Services.AddSingleton(new EnlacesCuenta(builder.Configuration["Web:UrlBase"] ?? "http://localhost:4200"));

// ---------- Módulos ----------
// Una conexión por petición compartida por todos los módulos (transacciones entre módulos).
builder.Services.AddInventarioPersistencia(connectionString);
builder.Services.AddPlataformaApplication();
builder.Services.AddPlataformaInfrastructure();
builder.Services.AddProveedoresApplication();
builder.Services.AddProveedoresInfrastructure();
builder.Services.AddCatalogoApplication();
builder.Services.AddCatalogoInfrastructure();
builder.Services.AddExistenciasApplication();
builder.Services.AddExistenciasInfrastructure();
builder.Services.AddImportacionApplication();
builder.Services.AddImportacionInfrastructure(builder.Configuration);
builder.Services.AddCajaApplication();
builder.Services.AddCajaInfrastructure();
builder.Services.AddVentasApplication();
builder.Services.AddVentasInfrastructure();
builder.Services.AddCarteraApplication();
builder.Services.AddCarteraInfrastructure();
builder.Services.AddComprasApplication();
builder.Services.AddComprasInfrastructure();
builder.Services.AddCalendarioApplication();
builder.Services.AddCalendarioInfrastructure();
builder.Services.AddFinanzasApplication();
builder.Services.AddFinanzasInfrastructure();
builder.Services.AddNotificacionesApplication();
builder.Services.AddNotificacionesInfrastructure(builder.Configuration);

// Los enums viajan como texto en minúsculas ("pendiente", "importacion"), igual que en la base de datos.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower)));

// ---------- Seguridad ----------
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // conserva los nombres cortos: sub, role, tenant_id, permiso
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = JwtTokenService.CrearLlave(jwt.SigningKey),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            NameClaimType = "name",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });
builder.Services.AddAuthorization();

// RNF-SEG-06: máximo 10 intentos de login por minuto por IP, y 60 renovaciones de sesión (configurables).
// La renovación va aparte: todos los empleados de una tienda suelen salir por la misma IP y cada pestaña
// renueva su sesión; con el tope del login los sacaba. Un token de renovación no se puede adivinar.
var intentosPorMinuto = builder.Configuration.GetValue("Seguridad:LoginIntentosPorMinuto", 10);
var renovacionesPorMinuto = builder.Configuration.GetValue("Seguridad:RenovacionesPorMinuto", 60);
// Lo demás: por usuario (o por IP sin sesión), 600 peticiones y 20 archivos por minuto.
var peticionesPorMinuto = builder.Configuration.GetValue("Seguridad:PeticionesPorMinuto", 600);
var archivosPorMinuto = builder.Configuration.GetValue("Seguridad:ArchivosPorMinuto", 20);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http => RateLimitPartition.GetFixedWindowLimiter(
        Limites.Quien(http), _ => new FixedWindowRateLimiterOptions { PermitLimit = peticionesPorMinuto, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(Limites.Archivos, http => RateLimitPartition.GetFixedWindowLimiter(
        Limites.Quien(http), _ => new FixedWindowRateLimiterOptions { PermitLimit = archivosPorMinuto, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(AuthEndpoints.LoginRateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = intentosPorMinuto, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(AuthEndpoints.RenovacionRateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = renovacionesPorMinuto, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ManejadorErroresBaseDatos>();
// Un cuerpo mal formado (JSON inválido, texto que no es UTF-8) es error del cliente: 400, no 500.
builder.Services.Configure<ExceptionHandlerOptions>(options =>
    options.StatusCodeSelector = ex => ex is BadHttpRequestException malo ? malo.StatusCode : StatusCodes.Status500InternalServerError);

// CORS: la aplicación web (Angular) vive en otro dominio. Solo esos orígenes pueden llamar a la API
// desde el navegador. La sesión viaja en el encabezado Authorization (no en cookies).
var origenesWeb = builder.Configuration.GetSection("Web:OrigenesPermitidos").Get<string[]>() ?? [];
if (origenesWeb.Length == 0 && builder.Environment.IsDevelopment()) origenesWeb = ["http://localhost:4200"];
builder.Services.AddCors(options => options.AddDefaultPolicy(politica => politica
    .WithOrigins(origenesWeb)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders("Content-Disposition")
    .SetPreflightMaxAge(TimeSpan.FromHours(1))));

// Detrás de un proxy (Caddy, Nginx, el balanceador de la nube): la IP real del cliente y el esquema
// llegan en X-Forwarded-For / X-Forwarded-Proto. Solo se confía en ellos si se activa, porque sin
// proxy cualquiera podría falsear su IP y saltarse el límite de intentos de login.
var detrasDeProxy = builder.Configuration.GetValue("Proxy:ConfiarEncabezados", false);
if (detrasDeProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

// HSTS: el navegador solo vuelve a entrar por HTTPS (se envía solo en respuestas HTTPS, nunca en localhost).
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});

// Documento OpenAPI (/openapi/v1.json). El frontend generará su cliente TypeScript desde aquí.
builder.Services.AddOpenApi();

// Salud: la API responde y la base de datos está disponible.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<PlataformaDbContext>("postgresql");

var app = builder.Build();

if (detrasDeProxy) app.UseForwardedHeaders();
app.UseEncabezadosSeguridad();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/salud");
app.MapAuthEndpoints();
app.MapPlataformaEndpoints();
app.MapUsuariosEndpoints();
app.MapPantallasEndpoints();
app.MapProveedoresEndpoints();
app.MapCatalogoEndpoints();
app.MapInventarioEndpoints();
app.MapImportacionEndpoints();
app.MapEmpresaEndpoints();
app.MapCajaEndpoints();
app.MapVentasEndpoints();
app.MapCarteraEndpoints();
app.MapComprasEndpoints();
app.MapCalendarioEndpoints();
app.MapFinanzasEndpoints();
app.MapNotificacionesEndpoints();
app.MapWebhooksEndpoints();

await GuardiaBaseDatos.VerificarAsync(app.Services.GetRequiredService<NpgsqlDataSource>(), CancellationToken.None);
await SuperAdminInicial.CrearSiFaltaAsync(app);

await app.RunAsync();
return 0;
