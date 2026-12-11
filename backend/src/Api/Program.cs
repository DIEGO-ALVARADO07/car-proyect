var builder = WebApplication.CreateBuilder(args);

// Documento OpenAPI (/openapi/v1.json). El frontend generará su cliente TypeScript desde aquí.
builder.Services.AddOpenApi();

// Chequeo de salud para el monitoreo y el contenedor. Más adelante se agrega la base de datos.
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/salud");

await app.RunAsync();
