using Inventario.Plataforma.Domain.Seguridad;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

internal sealed class TokenCuentaConfiguration : IEntityTypeConfiguration<TokenCuenta>
{
    public void Configure(EntityTypeBuilder<TokenCuenta> builder)
    {
        builder.ToTable("tokens_cuenta", t => t.HasCheckConstraint("ck_tokens_cuenta_tipo", "tipo IN ('invitacion','recuperacion')"));
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Tipo).ComoTexto(20);
        builder.Property(t => t.TokenHash).HasMaxLength(128).IsRequired();
        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasOne<Usuario>().WithMany().HasForeignKey(t => t.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(t => new { t.UsuarioId, t.Tipo });
    }
}
