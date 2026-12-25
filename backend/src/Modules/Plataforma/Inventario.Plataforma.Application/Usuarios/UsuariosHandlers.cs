using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Application.Auth;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Usuarios;

/// <param name="Sucursales">Vacía = puede trabajar en todas las sucursales.</param>
public sealed record UsuarioDto(
    Guid Id, string Nombre, string Email, string? Telefono, EstadoUsuario Estado, string Rol, string RolNombre,
    List<Guid> Sucursales, decimal DescuentoMaximoPct, DateTimeOffset? UltimoAcceso, DateTimeOffset CreadoEn);

/// <param name="CorreoEnviado">false = el correo no está configurado o no salió.</param>
/// <param name="EnlaceInvitacion">Solo si el correo no salió: para entregarlo por otro medio.</param>
public sealed record InvitacionDto(UsuarioDto Usuario, bool CorreoEnviado, string? EnlaceInvitacion);

public sealed record RolDto(Guid Id, string Codigo, string Nombre, string? Descripcion, List<string> Permisos);

/// <param name="Rol">Código del rol: DUENO o VENDEDOR.</param>
public sealed record CrearUsuarioCommand(
    string Nombre, string Email, string? Telefono, string Rol, List<Guid>? Sucursales, decimal? DescuentoMaximoPct);

/// <param name="DescuentoMaximoPct">Null = no cambia (RF-VEN-03).</param>
public sealed record ActualizarUsuarioCommand(
    string Nombre, string? Telefono, string Rol, List<Guid>? Sucursales, decimal? DescuentoMaximoPct);

internal static class UsuariosErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("usuarios.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError NoEncontrado = AppError.NotFound("usuarios.no_encontrado", "El usuario no existe.");

    public static readonly AppError CorreoEnUso =
        AppError.Conflict("usuarios.correo_en_uso", "Ese correo ya está registrado en el sistema.");

    public static readonly AppError RolInvalido = AppError.Validation("usuarios.rol_invalido", "El rol no existe.");

    public static readonly AppError SucursalInvalida =
        AppError.Validation("usuarios.sucursal_invalida", "Alguna sucursal no existe o está inactiva.");

    public static readonly AppError UltimoDueno = AppError.Conflict("usuarios.ultimo_dueno",
        "La empresa debe conservar al menos un Dueño activo.");

    public static readonly AppError Propio = AppError.Conflict("usuarios.propio",
        "No puedes bloquearte ni cambiarte el rol a ti mismo.");

    public static readonly AppError NoInvitado = AppError.Conflict("usuarios.no_invitado",
        "El usuario ya activó su cuenta; si olvidó la contraseña, puede recuperarla.");

    public static AppError TopePlan(int maximo) => AppError.Conflict("usuarios.tope_plan",
        $"El plan permite {maximo} usuarios. Bloquea o retira alguno, o cambia de plan.");

    public static AppError Datos(DomainException ex) => AppError.Validation("usuarios.datos", ex.Message);
}

internal static class LecturaUsuarios
{
    public static async Task<List<UsuarioDto>> ListarAsync(IPlataformaDbContext db, Guid? id, CancellationToken ct)
    {
        var usuarios = await db.Usuarios.AsNoTracking().Where(u => !u.EsSuperAdmin && (id == null || u.Id == id))
            .OrderBy(u => u.Nombre).ToListAsync(ct);
        var rolIds = usuarios.SelectMany(u => u.Roles).Select(r => r.RolId).Distinct().ToList();
        var roles = await db.Roles.AsNoTracking().Where(r => rolIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        return [.. usuarios.Select(u =>
        {
            var rol = u.Roles.Select(r => roles.GetValueOrDefault(r.RolId)).FirstOrDefault(r => r is not null);
            return new UsuarioDto(u.Id, u.Nombre, u.Email, u.Telefono, u.Estado, rol?.Codigo ?? "", rol?.Nombre ?? "",
                [.. u.Sucursales.Select(s => s.SucursalId)], u.DescuentoMaximoPct, u.UltimoAcceso, u.CreadoEn);
        })];
    }

    public static async Task<UsuarioDto?> ObtenerAsync(IPlataformaDbContext db, Guid id, CancellationToken ct) =>
        (await ListarAsync(db, id, ct)).FirstOrDefault();

    /// <summary>Rol del sistema o propio de la empresa, por código.</summary>
    public static Task<Rol?> RolAsync(IPlataformaDbContext db, string? codigo, CancellationToken ct)
    {
        var buscado = (codigo ?? "").Trim().ToUpperInvariant();
        return db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Codigo == buscado, ct);
    }

    /// <summary>Las sucursales deben ser de la empresa (el filtro por empresa lo garantiza) y estar activas.</summary>
    public static async Task<bool> SucursalesValidasAsync(IPlataformaDbContext db, List<Guid> sucursales, CancellationToken ct) =>
        sucursales.Count == 0
        || await db.Sucursales.CountAsync(s => sucursales.Contains(s.Id) && s.Activa, ct) == sucursales.Distinct().Count();

    /// <summary>Otros Dueños activos de la empresa, sin contar a este usuario.</summary>
    public static Task<bool> HayOtroDuenoActivoAsync(IPlataformaDbContext db, Guid usuarioId, CancellationToken ct) =>
        db.Usuarios.AnyAsync(u => u.Id != usuarioId && u.Estado == EstadoUsuario.Activo
            && u.Roles.Any(r => r.RolId == Rol.DuenoId), ct);
}

/// <summary>RF-PLT-05: usuarios de la empresa (sin el Super Admin).</summary>
public sealed class ListarUsuariosHandler(IPlataformaDbContext db)
{
    public Task<List<UsuarioDto>> HandleAsync(CancellationToken ct) => LecturaUsuarios.ListarAsync(db, null, ct);
}

public sealed class ObtenerUsuarioHandler(IPlataformaDbContext db)
{
    public async Task<Result<UsuarioDto>> HandleAsync(Guid id, CancellationToken ct) =>
        await LecturaUsuarios.ObtenerAsync(db, id, ct) is { } usuario
            ? Result.Success(usuario)
            : Result.Failure<UsuarioDto>(UsuariosErrores.NoEncontrado);
}

/// <summary>Roles que el Dueño puede asignar, con sus permisos.</summary>
public sealed class ListarRolesHandler(IPlataformaDbContext db)
{
    public async Task<List<RolDto>> HandleAsync(CancellationToken ct)
    {
        var roles = await db.Roles.AsNoTracking().OrderBy(r => r.TenantId != null).ThenBy(r => r.Nombre).ToListAsync(ct);
        var permisos = await db.Permisos.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Codigo, ct);
        return [.. roles.Select(r => new RolDto(r.Id, r.Codigo, r.Nombre, r.Descripcion,
            [.. r.Permisos.Select(p => permisos.GetValueOrDefault(p.PermisoId)).OfType<string>().Order(StringComparer.Ordinal)]))];
    }
}

/// <summary>
/// RF-PLT-05 y 17: el Dueño crea un usuario con su rol y sucursales. Queda invitado y recibe por correo
/// un enlace de un solo uso para crear su contraseña. Respeta el tope de usuarios del plan.
/// </summary>
public sealed class CrearUsuarioHandler(
    IPlataformaDbContext db, ITenantContext tenant, EmisorTokensCuenta emisor, InvitacionesCuenta invitaciones, TimeProvider clock)
{
    public async Task<Result<InvitacionDto>> HandleAsync(CrearUsuarioCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<InvitacionDto>(UsuariosErrores.SinEmpresa);
        if (await LecturaUsuarios.RolAsync(db, command.Rol, ct) is not { } rol) return Result.Failure<InvitacionDto>(UsuariosErrores.RolInvalido);
        var sucursales = command.Sucursales ?? [];
        if (!await LecturaUsuarios.SucursalesValidasAsync(db, sucursales, ct)) return Result.Failure<InvitacionDto>(UsuariosErrores.SucursalInvalida);

        var tope = await db.Tenants.Where(t => t.Id == tenantId)
            .Select(t => db.Planes.Where(p => p.Id == t.PlanId).Select(p => p.MaxUsuarios).FirstOrDefault()).FirstOrDefaultAsync(ct);
        if (tope is { } maximo && await db.Usuarios.CountAsync(u => u.Estado != EstadoUsuario.Inactivo, ct) >= maximo)
            return Result.Failure<InvitacionDto>(UsuariosErrores.TopePlan(maximo));

        var ahora = clock.GetUtcNow();
        Usuario usuario;
        try
        {
            usuario = Usuario.CrearInvitado(tenantId, command.Nombre, command.Email, command.Telefono, rol.Id, ahora);
            usuario.AsignarSucursales(sucursales, ahora);
            if (command.DescuentoMaximoPct is { } descuento) usuario.DefinirDescuentoMaximo(descuento, ahora);
        }
        catch (DomainException ex)
        {
            return Result.Failure<InvitacionDto>(UsuariosErrores.Datos(ex));
        }

        // El correo es único en toda la plataforma (es el usuario para iniciar sesión).
        using (tenant.ElevarAccesoSistema())
        {
            if (await db.Usuarios.AnyAsync(u => u.Email == usuario.Email, ct)) return Result.Failure<InvitacionDto>(UsuariosErrores.CorreoEnUso);
        }

        db.Usuarios.Add(usuario);
        var token = await emisor.EmitirAsync(usuario.Id, TipoTokenCuenta.Invitacion, ahora, ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.EsDuplicado())
        {
            // Otra persona registró el mismo correo al mismo tiempo.
            return Result.Failure<InvitacionDto>(UsuariosErrores.CorreoEnUso);
        }

        var (enviado, enlace) = await invitaciones.EnviarAsync(usuario, token, ct);
        return Result.Success(new InvitacionDto((await LecturaUsuarios.ObtenerAsync(db, usuario.Id, ct))!, enviado, enviado ? null : enlace));
    }
}

/// <summary>Envía el correo de invitación; devuelve si salió y el enlace (para entregarlo a mano si no salió).</summary>
public sealed class InvitacionesCuenta(IPlataformaDbContext db, ITenantContext tenant, IEnviadorCorreo correo, EnlacesCuenta enlaces)
{
    public async Task<(bool Enviado, string Enlace)> EnviarAsync(Usuario usuario, string token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        var enlace = enlaces.Activar(token);
        var empresa = await db.Tenants.Where(t => t.Id == tenant.TenantId).Select(t => t.NombreComercial).FirstOrDefaultAsync(ct) ?? "Tu empresa";
        var enviado = correo.Configurado && await correo.EnviarAsync(CorreosCuenta.Invitacion(usuario.Email, usuario.Nombre, empresa, enlace), ct);
        return (enviado, enlace);
    }
}

/// <summary>RF-PLT-17: nuevo enlace de invitación (anula el anterior) para quien todavía no activó su cuenta.</summary>
public sealed class ReenviarInvitacionHandler(
    IPlataformaDbContext db, EmisorTokensCuenta emisor, InvitacionesCuenta invitaciones, TimeProvider clock)
{
    public async Task<Result<InvitacionDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id && !u.EsSuperAdmin, ct);
        if (usuario is null) return Result.Failure<InvitacionDto>(UsuariosErrores.NoEncontrado);
        if (usuario.Estado != EstadoUsuario.Invitado) return Result.Failure<InvitacionDto>(UsuariosErrores.NoInvitado);

        var token = await emisor.EmitirAsync(usuario.Id, TipoTokenCuenta.Invitacion, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        var (enviado, enlace) = await invitaciones.EnviarAsync(usuario, token, ct);
        return Result.Success(new InvitacionDto((await LecturaUsuarios.ObtenerAsync(db, id, ct))!, enviado, enviado ? null : enlace));
    }
}

/// <summary>RF-PLT-05: cambia nombre, teléfono, rol, sucursales y descuento máximo. Nadie se cambia el rol a sí mismo y siempre queda un Dueño.</summary>
public sealed class ActualizarUsuarioHandler(IPlataformaDbContext db, IUsuarioActual actual, TimeProvider clock)
{
    public async Task<Result<UsuarioDto>> HandleAsync(Guid id, ActualizarUsuarioCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id && !u.EsSuperAdmin, ct);
        if (usuario is null) return Result.Failure<UsuarioDto>(UsuariosErrores.NoEncontrado);
        if (await LecturaUsuarios.RolAsync(db, command.Rol, ct) is not { } rol) return Result.Failure<UsuarioDto>(UsuariosErrores.RolInvalido);
        var sucursales = command.Sucursales ?? [];
        if (!await LecturaUsuarios.SucursalesValidasAsync(db, sucursales, ct)) return Result.Failure<UsuarioDto>(UsuariosErrores.SucursalInvalida);

        if (!usuario.TieneRol(rol.Id))
        {
            if (usuario.Id == actual.UsuarioId) return Result.Failure<UsuarioDto>(UsuariosErrores.Propio);
            if (usuario.TieneRol(Rol.DuenoId) && !await LecturaUsuarios.HayOtroDuenoActivoAsync(db, usuario.Id, ct))
                return Result.Failure<UsuarioDto>(UsuariosErrores.UltimoDueno);
        }

        var ahora = clock.GetUtcNow();
        try
        {
            usuario.ActualizarDatos(command.Nombre, command.Telefono, ahora);
            usuario.CambiarRol(rol.Id, ahora);
            usuario.AsignarSucursales(sucursales, ahora);
            if (command.DescuentoMaximoPct is { } descuento) usuario.DefinirDescuentoMaximo(descuento, ahora);
        }
        catch (DomainException ex)
        {
            return Result.Failure<UsuarioDto>(UsuariosErrores.Datos(ex));
        }

        await db.SaveChangesAsync(ct);
        return Result.Success((await LecturaUsuarios.ObtenerAsync(db, id, ct))!);
    }
}

/// <summary>
/// RF-PLT-05: bloquear quita el acceso y cierra sus sesiones (el token de acceso que ya tenga vence en
/// máximo 15 minutos); desbloquear lo devuelve. Nadie se bloquea a sí mismo y siempre queda un Dueño activo.
/// </summary>
public sealed class BloquearUsuarioHandler(IPlataformaDbContext db, IUsuarioActual actual, TimeProvider clock)
{
    public async Task<Result<UsuarioDto>> HandleAsync(Guid id, bool bloquear, CancellationToken ct)
    {
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id && !u.EsSuperAdmin, ct);
        if (usuario is null) return Result.Failure<UsuarioDto>(UsuariosErrores.NoEncontrado);

        var ahora = clock.GetUtcNow();
        if (bloquear)
        {
            if (usuario.Id == actual.UsuarioId) return Result.Failure<UsuarioDto>(UsuariosErrores.Propio);
            if (usuario.TieneRol(Rol.DuenoId) && !await LecturaUsuarios.HayOtroDuenoActivoAsync(db, usuario.Id, ct))
                return Result.Failure<UsuarioDto>(UsuariosErrores.UltimoDueno);
            usuario.Bloquear(ahora);
            await Sesiones.CerrarTodasAsync(db, id, ahora, ct);
        }
        else
        {
            usuario.Desbloquear(ahora);
        }

        await db.SaveChangesAsync(ct);
        return Result.Success((await LecturaUsuarios.ObtenerAsync(db, id, ct))!);
    }
}
