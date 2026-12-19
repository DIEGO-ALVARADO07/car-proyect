using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Application.Auth;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Sucursales;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Tenants;

public sealed record CrearEmpresaCommand(
    string NombreComercial,
    string? Nit,
    string? RazonSocial,
    string? EmailContacto,
    string? TelefonoContacto,
    string? PlanCodigo,
    string? PlantillaCodigo,
    string? NombreSucursal,
    string DuenoNombre,
    string DuenoEmail,
    string DuenoPassword);

public sealed record EmpresaCreada(Guid TenantId, Guid SucursalId, Guid DuenoId);

/// <summary>
/// RF-PLT-01/02: el Super Admin da de alta una empresa con su sucursal principal y su usuario Dueño.
/// (La contraseña inicial del Dueño se reemplazará por una invitación por correo cuando esté el correo.)
/// </summary>
public sealed class CrearEmpresaHandler(IPlataformaDbContext db, IPasswordHasher hasher, TimeProvider clock)
{
    public const string PlanPorDefecto = "BASICO";
    public const string PlantillaPorDefecto = "REPUESTOS_AUTO";

    public async Task<Result<EmpresaCreada>> HandleAsync(CrearEmpresaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (PasswordPolicy.Validar(command.DuenoPassword) is { } errorPassword)
            return Result.Failure<EmpresaCreada>(errorPassword);

        string emailDueno;
        try { emailDueno = Usuario.NormalizarEmail(command.DuenoEmail); }
        catch (DomainException ex) { return Result.Failure<EmpresaCreada>(AppError.Validation("usuario.email", ex.Message)); }

        // Solo lo ejecuta el Super Admin, que ya ve todas las empresas (filtro y RLS).
        var emailEnUso = await db.Usuarios.AnyAsync(u => u.Email == emailDueno, ct);
        if (emailEnUso)
            return Result.Failure<EmpresaCreada>(AppError.Conflict("usuario.email_en_uso", "Ya existe un usuario con ese correo."));

        var codigoPlan = (command.PlanCodigo ?? PlanPorDefecto).Trim().ToUpperInvariant();
        var plan = await db.Planes.FirstOrDefaultAsync(p => p.Codigo == codigoPlan && p.Activo, ct);
        if (plan is null)
            return Result.Failure<EmpresaCreada>(AppError.Validation("empresa.plan", $"El plan '{codigoPlan}' no existe."));

        var codigoPlantilla = (command.PlantillaCodigo ?? PlantillaPorDefecto).Trim().ToUpperInvariant();
        var plantilla = await db.PlantillasIndustria.FirstOrDefaultAsync(p => p.Codigo == codigoPlantilla && p.Activa, ct);
        if (plantilla is null)
            return Result.Failure<EmpresaCreada>(AppError.Validation("empresa.plantilla", $"La plantilla '{codigoPlantilla}' no existe."));

        try
        {
            var ahora = clock.GetUtcNow();
            var tenant = Tenant.Crear(command.NombreComercial, plan.Id, plantilla.Id, ahora,
                command.RazonSocial, command.Nit, command.EmailContacto, command.TelefonoContacto);
            var sucursal = Sucursal.Crear(tenant.Id, command.NombreSucursal ?? "Principal", esPrincipal: true, ahora);
            var dueno = Usuario.CrearDeEmpresa(tenant.Id, command.DuenoNombre, emailDueno,
                hasher.Hash(command.DuenoPassword), Rol.DuenoId, ahora);

            db.Tenants.Add(tenant);
            db.Sucursales.Add(sucursal);
            db.Usuarios.Add(dueno);
            await db.SaveChangesAsync(ct);

            return Result.Success(new EmpresaCreada(tenant.Id, sucursal.Id, dueno.Id));
        }
        catch (DomainException ex)
        {
            return Result.Failure<EmpresaCreada>(AppError.Validation("empresa.datos", ex.Message));
        }
    }
}
