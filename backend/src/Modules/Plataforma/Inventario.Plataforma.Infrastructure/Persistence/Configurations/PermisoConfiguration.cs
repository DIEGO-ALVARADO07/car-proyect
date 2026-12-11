using Inventario.Plataforma.Domain.Seguridad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

internal sealed class PermisoConfiguration : IEntityTypeConfiguration<Permiso>
{
    public void Configure(EntityTypeBuilder<Permiso> builder)
    {
        builder.ToTable("permisos");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Codigo).HasMaxLength(80).IsRequired();
        builder.HasIndex(p => p.Codigo).IsUnique();
        builder.Property(p => p.Modulo).HasMaxLength(40).IsRequired();
        builder.Property(p => p.Descripcion).HasMaxLength(200).IsRequired();

        builder.HasData(Permisos.Catalogo.Select(p =>
            Permiso.Crear(Permisos.IdDe(p.Numero), p.Codigo, p.Modulo, p.Descripcion)));
    }
}
