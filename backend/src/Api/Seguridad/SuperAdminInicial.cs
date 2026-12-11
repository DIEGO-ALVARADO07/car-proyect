using Inventario.Plataforma.Application.Auth;

namespace Inventario.Api.Seguridad;

/// <summary>
/// Al arrancar crea el primer Super Admin si no existe y están configurados los secretos
/// SuperAdmin:Email y SuperAdmin:Password. Si ya existe uno, no hace nada.
/// </summary>
internal static partial class SuperAdminInicial
{
    public static async Task CrearSiFaltaAsync(WebApplication app)
    {
        var config = app.Configuration.GetSection("SuperAdmin");
        var email = config["Email"];
        var password = config["Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return;

        await using var scope = app.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CrearSuperAdminInicialHandler>();
        var result = await handler.HandleAsync(config["Nombre"] ?? "Super Admin", email, password, CancellationToken.None);

        if (!result.IsSuccess) LogError(app.Logger, result.Error!.Message);
        else if (result.Value) LogCreado(app.Logger);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Se creó el Super Admin inicial.")]
    private static partial void LogCreado(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo crear el Super Admin inicial: {Motivo}")]
    private static partial void LogError(ILogger logger, string motivo);
}
