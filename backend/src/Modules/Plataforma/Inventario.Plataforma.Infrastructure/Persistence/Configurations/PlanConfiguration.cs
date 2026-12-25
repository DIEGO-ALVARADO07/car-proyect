using Inventario.Plataforma.Domain.Planes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

internal sealed class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> builder)
    {
        builder.ToTable("planes", t => t.HasCheckConstraint("ck_planes_precio", "precio_mensual >= 0"));
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Codigo).HasMaxLength(30).IsRequired();
        builder.HasIndex(p => p.Codigo).IsUnique();
        builder.Property(p => p.Nombre).HasMaxLength(80).IsRequired();
        builder.Property(p => p.PrecioMensual).HasPrecision(14, 2);
        builder.Ignore(p => p.DomainEvents);

        builder.HasData(DatosIniciales.Planes);
    }
}
