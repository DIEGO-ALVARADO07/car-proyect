using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Sucursales;
using Inventario.Plataforma.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

internal sealed class UsuarioConfiguration : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        builder.ToTable("usuarios", t =>
        {
            t.HasCheckConstraint("ck_usuarios_estado", "estado IN ('invitado','activo','bloqueado','inactivo')");
            // Solo el Super Admin puede no tener empresa.
            t.HasCheckConstraint("ck_usuarios_tenant", "es_super_admin OR tenant_id IS NOT NULL");
            t.HasCheckConstraint("ck_usuarios_descuento_maximo", "descuento_maximo_pct BETWEEN 0 AND 100");
        });

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Nombre).HasMaxLength(120).IsRequired();
        builder.Property(u => u.Email).HasMaxLength(150).IsRequired();
        builder.HasIndex(u => u.Email).IsUnique();
        builder.Property(u => u.Telefono).HasMaxLength(20);
        builder.Property(u => u.PasswordHash).HasMaxLength(255);
        builder.Property(u => u.DescuentoMaximoPct).HasPrecision(5, 2);
        builder.Property(u => u.Estado).HasMaxLength(20).HasConversion(e => EstadoATexto(e), s => TextoAEstado(s));

        builder.HasOne<Tenant>().WithMany().HasForeignKey(u => u.TenantId).OnDelete(DeleteBehavior.Restrict);

        builder.OwnsMany(u => u.Roles, roles =>
        {
            roles.ToTable("usuario_roles");
            roles.WithOwner().HasForeignKey("UsuarioId");
            roles.Property<Guid>("UsuarioId");
            roles.HasKey("UsuarioId", nameof(UsuarioRol.RolId));
            roles.HasOne<Rol>().WithMany().HasForeignKey(r => r.RolId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Navigation(u => u.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(u => u.Sucursales, sucursales =>
        {
            sucursales.ToTable("usuario_sucursales");
            sucursales.WithOwner().HasForeignKey("UsuarioId");
            sucursales.Property<Guid>("UsuarioId");
            sucursales.HasKey("UsuarioId", nameof(UsuarioSucursal.SucursalId));
            sucursales.HasOne<Sucursal>().WithMany().HasForeignKey(s => s.SucursalId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Navigation(u => u.Sucursales).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(u => u.DomainEvents);
    }

    private static string EstadoATexto(EstadoUsuario estado) => estado switch
    {
        EstadoUsuario.Invitado => "invitado",
        EstadoUsuario.Activo => "activo",
        EstadoUsuario.Bloqueado => "bloqueado",
        EstadoUsuario.Inactivo => "inactivo",
        _ => throw new ArgumentOutOfRangeException(nameof(estado), estado, null),
    };

    private static EstadoUsuario TextoAEstado(string texto) => texto switch
    {
        "invitado" => EstadoUsuario.Invitado,
        "activo" => EstadoUsuario.Activo,
        "bloqueado" => EstadoUsuario.Bloqueado,
        "inactivo" => EstadoUsuario.Inactivo,
        _ => throw new ArgumentOutOfRangeException(nameof(texto), texto, null),
    };
}
