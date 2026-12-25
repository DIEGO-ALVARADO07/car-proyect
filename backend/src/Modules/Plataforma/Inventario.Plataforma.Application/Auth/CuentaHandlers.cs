using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Application.Usuarios;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Auth;

internal static class CuentaErrores
{
    public static readonly AppError EnlaceInvalido = AppError.Validation("auth.enlace_invalido",
        "El enlace no es válido, ya se usó o venció. Pide uno nuevo.");

    public static readonly AppError PasswordActualIncorrecta =
        AppError.Validation("auth.password_actual", "La contraseña actual no es correcta.");
}

/// <summary>Cierra todas las sesiones del usuario (tokens de renovación).</summary>
internal static class Sesiones
{
    public static async Task CerrarTodasAsync(IPlataformaDbContext db, Guid usuarioId, DateTimeOffset ahora, CancellationToken ct)
    {
        var activas = await db.RefreshTokens.Where(t => t.UsuarioId == usuarioId && t.RevocadoEn == null).ToListAsync(ct);
        activas.ForEach(t => t.Revocar(ahora));
    }
}

/// <summary>RF-PLT-17: el invitado crea su contraseña con el enlace del correo y queda con la sesión iniciada.</summary>
public sealed class ActivarCuentaHandler(
    IPlataformaDbContext db, IPasswordHasher hasher, EmisorTokensCuenta emisor, SesionService sesiones, ITenantContext tenantContext,
    TimeProvider clock)
{
    public async Task<Result<AuthTokens>> HandleAsync(string? token, string? password, string? ip, string? userAgent, CancellationToken ct)
    {
        if (PasswordPolicy.Validar(password) is { } debil) return Result.Failure<AuthTokens>(debil);

        // Sin sesión todavía: se busca en todas las empresas, solo por el token.
        using var acceso = tenantContext.ElevarAccesoSistema();
        var ahora = clock.GetUtcNow();
        if (await emisor.BuscarValidoAsync(token, TipoTokenCuenta.Invitacion, ahora, ct) is not { } enlace)
            return Result.Failure<AuthTokens>(CuentaErrores.EnlaceInvalido);
        var usuario = await db.Usuarios.FirstAsync(u => u.Id == enlace.UsuarioId, ct);
        if (usuario.Estado != EstadoUsuario.Invitado) return Result.Failure<AuthTokens>(CuentaErrores.EnlaceInvalido);
        if (await sesiones.ValidarEmpresaAsync(usuario, ct) is { } empresa) return Result.Failure<AuthTokens>(empresa);

        usuario.Activar(hasher.Hash(password!), ahora);
        enlace.Usar(ahora);
        usuario.RegistrarAccesoExitoso(ahora);
        var (tokens, _) = await sesiones.CrearAsync(usuario, ip, userAgent, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(tokens);
    }
}

/// <summary>
/// RF-PLT-08: "olvidé mi contraseña". Siempre responde igual, exista o no el correo (no revela qué
/// correos están registrados). Si es un usuario activo, le llega un enlace de 1 hora.
/// </summary>
public sealed class SolicitarRecuperacionHandler(
    IPlataformaDbContext db, EmisorTokensCuenta emisor, IEnviadorCorreo correo, EnlacesCuenta enlaces, ITenantContext tenantContext,
    TimeProvider clock)
{
    public async Task HandleAsync(string? email, CancellationToken ct)
    {
        string normalizado;
        try { normalizado = Usuario.NormalizarEmail(email ?? ""); }
        catch (DomainException) { return; }

        using var acceso = tenantContext.ElevarAccesoSistema();
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Email == normalizado && u.Estado == EstadoUsuario.Activo, ct);
        if (usuario is null || !correo.Configurado) return;

        var token = await emisor.EmitirAsync(usuario.Id, TipoTokenCuenta.Recuperacion, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        // Sin esperar: el envío tarda segundos y esa demora delataría que el correo existe. Si falla, queda en el registro.
        _ = correo.EnviarAsync(CorreosCuenta.Recuperacion(usuario.Email, usuario.Nombre, enlaces.Restablecer(token)), CancellationToken.None);
    }
}

/// <summary>RF-PLT-08: contraseña nueva con el enlace; cierra todas las sesiones abiertas.</summary>
public sealed class RestablecerPasswordHandler(
    IPlataformaDbContext db, IPasswordHasher hasher, EmisorTokensCuenta emisor, ITenantContext tenantContext, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string? token, string? password, CancellationToken ct)
    {
        if (PasswordPolicy.Validar(password) is { } debil) return Result.Failure<bool>(debil);

        using var acceso = tenantContext.ElevarAccesoSistema();
        var ahora = clock.GetUtcNow();
        if (await emisor.BuscarValidoAsync(token, TipoTokenCuenta.Recuperacion, ahora, ct) is not { } enlace)
            return Result.Failure<bool>(CuentaErrores.EnlaceInvalido);
        var usuario = await db.Usuarios.FirstAsync(u => u.Id == enlace.UsuarioId, ct);
        if (usuario.Estado != EstadoUsuario.Activo) return Result.Failure<bool>(CuentaErrores.EnlaceInvalido);

        usuario.RestablecerPassword(hasher.Hash(password!), ahora);
        enlace.Usar(ahora);
        await Sesiones.CerrarTodasAsync(db, usuario.Id, ahora, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(true);
    }
}

/// <summary>El usuario cambia su contraseña conociendo la actual; se cierran sus sesiones (vuelve a iniciar sesión).</summary>
public sealed class CambiarPasswordHandler(
    IPlataformaDbContext db, IPasswordHasher hasher, IUsuarioActual actual, ITenantContext tenantContext, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string? passwordActual, string? passwordNueva, CancellationToken ct)
    {
        if (actual.UsuarioId is not { } usuarioId)
            return Result.Failure<bool>(AppError.Unauthorized("auth.sin_sesion", "Inicia sesión para cambiar la contraseña."));
        if (PasswordPolicy.Validar(passwordNueva) is { } debil) return Result.Failure<bool>(debil);

        // El Super Admin no tiene empresa: se lee con acceso de sistema, solo su propio usuario.
        using var acceso = tenantContext.ElevarAccesoSistema();
        var usuario = await db.Usuarios.FirstAsync(u => u.Id == usuarioId, ct);
        if (usuario.PasswordHash is null || string.IsNullOrEmpty(passwordActual)
            || hasher.Verify(usuario.PasswordHash, passwordActual) == PasswordVerification.Failed)
            return Result.Failure<bool>(CuentaErrores.PasswordActualIncorrecta);

        var ahora = clock.GetUtcNow();
        usuario.CambiarPasswordHash(hasher.Hash(passwordNueva!), ahora);
        await Sesiones.CerrarTodasAsync(db, usuario.Id, ahora, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(true);
    }
}
