using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Auth;

public sealed record LoginCommand(string Email, string Password, string? Ip, string? UserAgent);

/// <summary>Inicio de sesión con correo y contraseña (RF-PLT-07, RF-PLT-09).</summary>
public sealed class LoginHandler(
    IPlataformaDbContext db, IPasswordHasher hasher, SesionService sesiones, ITenantContext tenantContext, TimeProvider clock)
{
    // Mismo mensaje para correo inexistente, contraseña errada o cuenta bloqueada: no revela qué correos existen.
    private static readonly AppError CredencialesInvalidas = AppError.Unauthorized("auth.credenciales_invalidas",
        $"Correo o contraseña incorrectos. Tras {Usuario.MaxIntentosFallidos} intentos fallidos la cuenta se bloquea "
        + $"{Usuario.DuracionBloqueo.TotalMinutes:0} minutos.");

    /// <summary>Hash de una contraseña que nadie tiene, para gastar el mismo tiempo cuando no hay con qué comparar.</summary>
    private static string? _senuelo;

    public async Task<Result<AuthTokens>> HandleAsync(LoginCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrWhiteSpace(command.Email) || string.IsNullOrEmpty(command.Password))
            return Result.Failure<AuthTokens>(CredencialesInvalidas);

        string email;
        try { email = Usuario.NormalizarEmail(command.Email); }
        catch (DomainException) { return Result.Failure<AuthTokens>(CredencialesInvalidas); }

        // Antes del login no hay empresa en contexto: se busca en todas (solo por correo).
        // La elevación termina al salir del método.
        using var acceso = tenantContext.ElevarAccesoSistema();
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Email == email, ct);
        var ahora = clock.GetUtcNow();
        if (usuario is null || !usuario.PuedeIniciarSesion(ahora))
        {
            // Si respondiera de inmediato, el tiempo delataría que el correo no existe o que la cuenta está bloqueada.
            _senuelo ??= hasher.Hash(Guid.NewGuid().ToString());
            hasher.Verify(_senuelo, command.Password);
            return Result.Failure<AuthTokens>(CredencialesInvalidas);
        }

        var verificacion = hasher.Verify(usuario.PasswordHash!, command.Password);
        if (verificacion == PasswordVerification.Failed)
        {
            usuario.RegistrarAccesoFallido(ahora);
            await db.SaveChangesAsync(ct);
            return Result.Failure<AuthTokens>(CredencialesInvalidas);
        }

        if (await sesiones.ValidarEmpresaAsync(usuario, ct) is { } errorEmpresa)
            return Result.Failure<AuthTokens>(errorEmpresa);

        if (verificacion == PasswordVerification.SuccessRehashNeeded)
            usuario.CambiarPasswordHash(hasher.Hash(command.Password), ahora);

        usuario.RegistrarAccesoExitoso(ahora);
        var (tokens, _) = await sesiones.CrearAsync(usuario, command.Ip, command.UserAgent, ct);
        await db.SaveChangesAsync(ct);

        return Result.Success(tokens);
    }
}
