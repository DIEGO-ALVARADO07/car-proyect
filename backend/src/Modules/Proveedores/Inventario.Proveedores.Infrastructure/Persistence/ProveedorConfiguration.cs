using Inventario.Proveedores.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Proveedores.Infrastructure.Persistence;

internal sealed class ProveedorConfiguration : IEntityTypeConfiguration<Proveedor>
{
    public void Configure(EntityTypeBuilder<Proveedor> builder)
    {
        builder.ToTable("proveedores");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Codigo).HasMaxLength(Proveedor.MaxCodigo);
        builder.Property(p => p.Nombre).HasMaxLength(Proveedor.MaxNombre).IsRequired();
        builder.Property(p => p.Nit).HasMaxLength(Proveedor.MaxNit);
        builder.Property(p => p.ContactoNombre).HasMaxLength(Proveedor.MaxContacto);
        builder.Property(p => p.Telefono).HasMaxLength(Proveedor.MaxTelefono);
        builder.Property(p => p.Whatsapp).HasMaxLength(Proveedor.MaxTelefono);
        builder.Property(p => p.Email).HasMaxLength(Proveedor.MaxEmail);
        builder.Property(p => p.Direccion).HasMaxLength(Proveedor.MaxDireccion);
        builder.Property(p => p.Ciudad).HasMaxLength(Proveedor.MaxCiudad);
        builder.Property(p => p.Notas);

        // La llave foránea a tenants (tabla de Plataforma) se crea en la migración Inicial:
        // cada módulo tiene su propio modelo y no conoce las entidades de los demás.

        // RN-02: código/alias único por empresa. Varios proveedores sin código no chocan (NULL distintos).
        builder.HasIndex(p => new { p.TenantId, p.Codigo }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.Nombre });

        builder.Ignore(p => p.DomainEvents);
    }
}
