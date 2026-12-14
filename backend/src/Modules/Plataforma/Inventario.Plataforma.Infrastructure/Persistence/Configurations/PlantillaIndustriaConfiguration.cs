using Inventario.Plataforma.Domain.Industrias;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

internal sealed class PlantillaIndustriaConfiguration : IEntityTypeConfiguration<PlantillaIndustria>
{
    public void Configure(EntityTypeBuilder<PlantillaIndustria> builder)
    {
        builder.ToTable("plantillas_industria");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Codigo).HasMaxLength(40).IsRequired();
        builder.HasIndex(p => p.Codigo).IsUnique();
        builder.Property(p => p.Nombre).HasMaxLength(100).IsRequired();
        builder.Property(p => p.EsquemaAtributos).ComoJsonb().IsRequired().HasDefaultValueSql("'[]'::jsonb");
        builder.Ignore(p => p.DomainEvents);

        builder.HasData(DatosIniciales.PlantillasIndustria);
    }
}
