using Inventario.Plataforma.Domain.Industrias;
using Inventario.Plataforma.Domain.Parametros;
using Inventario.Plataforma.Domain.Planes;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Sucursales;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Abstractions;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface IPlataformaDbContext
{
    DbSet<Plan> Planes { get; }
    DbSet<PlantillaIndustria> PlantillasIndustria { get; }
    DbSet<Tenant> Tenants { get; }
    DbSet<Sucursal> Sucursales { get; }
    DbSet<Usuario> Usuarios { get; }
    DbSet<Rol> Roles { get; }
    DbSet<Permiso> Permisos { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<TokenCuenta> TokensCuenta { get; }
    DbSet<ValorUvt> ValoresUvt { get; }
    DbSet<ConfiguracionEmpresa> ConfiguracionesEmpresa { get; }
    DbSet<TasaUsura> TasasUsura { get; }
    DbSet<Festivo> Festivos { get; }

    /// <summary>Bitácora de auditoría, solo para consultar (la escribe el interceptor).</summary>
    IQueryable<RegistroAuditoria> Auditoria { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
