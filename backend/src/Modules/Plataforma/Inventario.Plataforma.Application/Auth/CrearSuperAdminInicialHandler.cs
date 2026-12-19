using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Auth;

/// <summary>
/// Crea el primer Super Admin al arrancar, si todavía no existe ninguno y se configuraron sus
/// datos (secretos SuperAdmin:Email / SuperAdmin:Password). Si ya existe, no hace nada.
/// </summary>
public sealed class CrearSuperAdminInicialHandler(
    IPlataformaDbContext db, IPasswordHasher hasher, ITenantContext tenantContext, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string nombre, string email, string password, CancellationToken ct)
    {
        // Corre al arrancar, sin usuario: operación de sistema elevada.
        using var acceso = tenantContext.ElevarAccesoSistema();
        var existe = await db.Usuarios.AnyAsync(u => u.EsSuperAdmin, ct);
        if (existe) return Result.Success(false);

        if (PasswordPolicy.Validar(password) is { } error) return Result.Failure<bool>(error);

        db.Usuarios.Add(Usuario.CrearSuperAdmin(nombre, email, hasher.Hash(password), clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        return Result.Success(true);
    }
}
