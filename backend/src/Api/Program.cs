using Inventario.Api.Seguridad;
using Inventario.Plataforma.Infrastructure;
using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// La cadena de conexión NO está en appsettings: en desarrollo viene de "dotnet user-secrets"
// y en producción de la variable de entorno ConnectionStrings__Inventario.
var connectionString = builder.Configuration.GetConnectionString(NpgsqlModuleOptions.ConnectionStringName)
    ?? throw new InvalidOperationException(
        $"Falta la cadena de conexión '{NpgsqlModuleOptions.ConnectionStringName}'. Ver README, sección Backend.");

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();

// Módulos
builder.Services.AddPlataformaInfrastructure(connectionString);

// Documento OpenAPI (/openapi/v1.json). El frontend generará su cliente TypeScript desde aquí.
builder.Services.AddOpenApi();

// Salud: la API responde y la base de datos está disponible.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<PlataformaDbContext>("postgresql");

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/salud");

await app.RunAsync();
