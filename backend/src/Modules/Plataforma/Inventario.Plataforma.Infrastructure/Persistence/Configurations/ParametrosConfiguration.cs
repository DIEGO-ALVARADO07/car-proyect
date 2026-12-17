using Inventario.Plataforma.Domain.Parametros;
using Inventario.Plataforma.Domain.Seguridad;
using Inventario.Plataforma.Domain.Sucursales;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

internal sealed class ValorUvtConfiguration : IEntityTypeConfiguration<ValorUvt>
{
    /// <summary>UVT 2026 fijada por la DIAN: 5 UVT = $261.870 (docs/04-vigilancia-tecnologica.md).</summary>
    public const decimal Uvt2026 = 52_374m;

    public void Configure(EntityTypeBuilder<ValorUvt> builder)
    {
        builder.ToTable("valores_uvt", t => t.HasCheckConstraint("ck_valores_uvt_valor", "valor > 0"));
        builder.HasKey(u => u.Anio);
        builder.Property(u => u.Anio).ValueGeneratedNever();
        builder.Property(u => u.Valor).HasPrecision(14, 2);
        builder.HasData(new
        {
            Anio = 2026,
            Valor = Uvt2026,
            ActualizadoEn = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        });
    }
}

internal sealed class TasaUsuraConfiguration : IEntityTypeConfiguration<TasaUsura>
{
    public void Configure(EntityTypeBuilder<TasaUsura> builder)
    {
        builder.ToTable("tasas_usura", t =>
        {
            t.HasCheckConstraint("ck_tasas_usura_vigencia", "vigencia_hasta >= vigencia_desde");
            t.HasCheckConstraint("ck_tasas_usura_tasa", "tasa_efectiva_anual_pct > 0");
        });
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Modalidad).HasMaxLength(40).IsRequired();
        builder.Property(t => t.TasaEfectivaAnualPct).HasPrecision(6, 3);
        builder.Property(t => t.Fuente).HasMaxLength(TasaUsura.MaxFuente);
        builder.HasIndex(t => new { t.Modalidad, t.VigenciaDesde }).IsUnique();
    }
}

internal sealed class ConfiguracionEmpresaConfiguration : IEntityTypeConfiguration<ConfiguracionEmpresa>
{
    public void Configure(EntityTypeBuilder<ConfiguracionEmpresa> builder)
    {
        builder.ToTable("configuraciones_empresa");
        builder.HasKey(c => c.TenantId);
        builder.Property(c => c.TenantId).ValueGeneratedNever();
        builder.HasOne<Tenant>().WithOne().HasForeignKey<ConfiguracionEmpresa>(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(c => c.ActualizadoPor).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ConsecutivoConfiguration : IEntityTypeConfiguration<Consecutivo>
{
    public void Configure(EntityTypeBuilder<Consecutivo> builder)
    {
        builder.ToTable("consecutivos", t =>
        {
            t.HasCheckConstraint("ck_consecutivos_tipo_documento", $"tipo_documento IN {TiposConsecutivo.Check}");
            t.HasCheckConstraint("ck_consecutivos_siguiente_numero", "siguiente_numero > 0");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.TipoDocumento).HasMaxLength(30).IsRequired();
        builder.Property(c => c.Prefijo).HasMaxLength(10).IsRequired();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(c => c.SucursalId).OnDelete(DeleteBehavior.Restrict);

        // Sucursal NULL = numeración de toda la empresa; NULLS NOT DISTINCT para que también sea única.
        builder.HasIndex(c => new { c.TenantId, c.SucursalId, c.TipoDocumento }).IsUnique().AreNullsDistinct(false);
    }
}

internal sealed class FestivoConfiguration : IEntityTypeConfiguration<Festivo>
{
    public void Configure(EntityTypeBuilder<Festivo> builder)
    {
        builder.ToTable("festivos");
        builder.HasKey(f => new { f.Fecha, f.Pais });
        builder.Property(f => f.Pais).HasMaxLength(2).IsFixedLength();
        builder.Property(f => f.Nombre).HasMaxLength(Festivo.MaxNombre);
    }
}
