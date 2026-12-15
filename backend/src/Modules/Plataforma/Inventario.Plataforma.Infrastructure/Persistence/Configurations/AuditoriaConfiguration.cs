using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

/// <summary>
/// RF-AUD-01: la bitácora la crea Plataforma (migra primero); todos los módulos escriben en ella
/// con AuditoriaInterceptor, en la transacción de cada cambio.
/// </summary>
internal sealed class AuditoriaConfiguration : IEntityTypeConfiguration<RegistroAuditoria>
{
    public void Configure(EntityTypeBuilder<RegistroAuditoria> builder)
    {
        builder.ToTable("auditoria");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Accion).HasMaxLength(RegistroAuditoria.MaxAccion).IsRequired();
        builder.Property(a => a.Entidad).HasMaxLength(RegistroAuditoria.MaxEntidad).IsRequired();
        builder.Property(a => a.ValoresAnteriores).HasColumnType("jsonb");
        builder.Property(a => a.ValoresNuevos).HasColumnType("jsonb");
        builder.Property(a => a.Ip).HasMaxLength(45);

        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(a => a.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(a => a.ImpersonadoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_auditoria_usuarios_impersonado_por");

        builder.HasIndex(a => new { a.TenantId, a.Entidad, a.EntidadId }).HasDatabaseName("ix_auditoria_entidad");
        builder.HasIndex(a => new { a.TenantId, a.Fecha }).HasDatabaseName("ix_auditoria_fecha");
    }
}
