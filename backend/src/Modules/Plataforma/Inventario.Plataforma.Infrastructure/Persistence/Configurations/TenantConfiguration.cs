using Inventario.Plataforma.Domain.Industrias;
using Inventario.Plataforma.Domain.Planes;
using Inventario.Plataforma.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenants", t => t.HasCheckConstraint(
            "ck_tenants_estado", "estado IN ('activo','suspendido','cancelado')"));

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.NombreComercial).HasMaxLength(150).IsRequired();
        builder.Property(t => t.RazonSocial).HasMaxLength(200);
        builder.Property(t => t.Nit).HasMaxLength(20);
        builder.Property(t => t.EmailContacto).HasMaxLength(150);
        builder.Property(t => t.TelefonoContacto).HasMaxLength(20);
        builder.Property(t => t.ZonaHoraria).HasMaxLength(50).IsRequired();
        builder.Property(t => t.Moneda).HasMaxLength(3).IsFixedLength().IsRequired();

        builder.Property(t => t.Estado)
            .HasMaxLength(20)
            .HasConversion(e => EstadoATexto(e), s => TextoAEstado(s));

        builder.HasOne<Plan>().WithMany().HasForeignKey(t => t.PlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlantillaIndustria>().WithMany().HasForeignKey(t => t.PlantillaIndustriaId).OnDelete(DeleteBehavior.Restrict);

        builder.Ignore(t => t.DomainEvents);
    }

    // Se guarda en minúscula, igual que el modelo de datos documentado.
    private static string EstadoATexto(EstadoTenant estado) => estado switch
    {
        EstadoTenant.Activo => "activo",
        EstadoTenant.Suspendido => "suspendido",
        EstadoTenant.Cancelado => "cancelado",
        _ => throw new ArgumentOutOfRangeException(nameof(estado), estado, null),
    };

    private static EstadoTenant TextoAEstado(string texto) => texto switch
    {
        "activo" => EstadoTenant.Activo,
        "suspendido" => EstadoTenant.Suspendido,
        "cancelado" => EstadoTenant.Cancelado,
        _ => throw new ArgumentOutOfRangeException(nameof(texto), texto, null),
    };
}
