using Inventario.Plataforma.Domain.Sucursales;
using Inventario.Plataforma.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

internal sealed class SucursalConfiguration : IEntityTypeConfiguration<Sucursal>
{
    public void Configure(EntityTypeBuilder<Sucursal> builder)
    {
        builder.ToTable("sucursales");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Nombre).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Direccion).HasMaxLength(200);
        builder.Property(s => s.Ciudad).HasMaxLength(80);
        builder.Property(s => s.Telefono).HasMaxLength(20);

        builder.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.TenantId, s.Nombre }).IsUnique();

        // Una sola sucursal principal por empresa.
        builder.HasIndex(s => s.TenantId).IsUnique().HasFilter("es_principal").HasDatabaseName("ux_sucursales_principal");

        builder.Ignore(s => s.DomainEvents);
    }
}
