using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

internal sealed class RolConfiguration : IEntityTypeConfiguration<Rol>
{
    private static readonly DateTimeOffset Fecha = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);

    public void Configure(EntityTypeBuilder<Rol> builder)
    {
        builder.ToTable("roles");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Codigo).HasMaxLength(40).IsRequired();
        builder.Property(r => r.Nombre).HasMaxLength(80).IsRequired();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);

        // Código único por empresa; los roles del sistema (tenant_id NULL) tampoco se repiten.
        builder.HasIndex(r => new { r.TenantId, r.Codigo }).IsUnique().AreNullsDistinct(false);

        builder.OwnsMany(r => r.Permisos, permisos =>
        {
            permisos.ToTable("rol_permisos");
            permisos.WithOwner().HasForeignKey("RolId");
            permisos.Property<Guid>("RolId");
            permisos.HasKey("RolId", nameof(RolPermiso.PermisoId));
            permisos.HasOne<Permiso>().WithMany().HasForeignKey(p => p.PermisoId).OnDelete(DeleteBehavior.Restrict);

            permisos.HasData(
                Permisos.Catalogo.Select(p => (object)new { RolId = Rol.DuenoId, PermisoId = Permisos.IdDe(p.Numero) })
                    .Concat(Permisos.Catalogo
                        .Where(p => Permisos.DeVendedor.Contains(p.Codigo))
                        .Select(p => (object)new { RolId = Rol.VendedorId, PermisoId = Permisos.IdDe(p.Numero) }))
                    .ToArray());
        });
        builder.Navigation(r => r.Permisos).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(r => r.DomainEvents);

        builder.HasData(
            Rol.CrearDeSistema(Rol.DuenoId, Rol.CodigoDueno, "Dueño", "Acceso total a su negocio", Fecha),
            Rol.CrearDeSistema(Rol.VendedorId, Rol.CodigoVendedor, "Vendedor",
                "Vende, consulta stock, maneja su caja; no ve costos", Fecha));
    }
}
