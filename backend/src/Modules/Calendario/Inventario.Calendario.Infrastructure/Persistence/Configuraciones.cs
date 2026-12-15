using Inventario.Calendario.Domain;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Calendario.Infrastructure.Persistence;

// Las llaves foráneas a tenants, sucursales, usuarios, recepciones y gastos, la RLS y los permisos
// se crean a mano en la migración Inicial.

internal sealed class ObligacionConfiguration : IEntityTypeConfiguration<Obligacion>
{
    public void Configure(EntityTypeBuilder<Obligacion> builder)
    {
        builder.ToTable("obligaciones", t =>
        {
            t.HasCheckConstraint("ck_obligaciones_tipo", "tipo IN ('unica','recurrente')");
            t.HasCheckConstraint("ck_obligaciones_frecuencia",
                "frecuencia IS NULL OR frecuencia IN ('semanal','quincenal','mensual','bimestral','trimestral','anual')");
            t.HasCheckConstraint("ck_obligaciones_recurrente", "tipo = 'unica' OR frecuencia IS NOT NULL");
            t.HasCheckConstraint("ck_obligaciones_monto", "monto_estimado > 0");
            t.HasCheckConstraint("ck_obligaciones_dia", "dia_vencimiento IS NULL OR dia_vencimiento BETWEEN 1 AND 31");
            t.HasCheckConstraint("ck_obligaciones_fechas", "fecha_fin IS NULL OR fecha_fin >= fecha_inicio");
            t.HasCheckConstraint("ck_obligaciones_aviso", "dias_aviso BETWEEN 0 AND 60");
        });
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Nombre).HasMaxLength(Obligacion.MaxNombre).IsRequired();
        builder.Property(o => o.Descripcion).HasMaxLength(Obligacion.MaxDescripcion);
        builder.Property(o => o.MontoEstimado).HasPrecision(14, 2);
        builder.Property(o => o.Tipo).ComoTexto(15);
        builder.Property(o => o.Frecuencia).HasMaxLength(15).HasConversion(
            f => f == null ? null : System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(f.Value.ToString()),
            s => s == null ? null : Enum.Parse<FrecuenciaObligacion>(s, true));

        builder.HasOne<CategoriaGastoRef>().WithMany().HasForeignKey(o => o.CategoriaGastoId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_obligaciones_categorias_gasto_categoria_gasto_id");
        builder.HasOne<ProveedorRef>().WithMany().HasForeignKey(o => o.ProveedorId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_obligaciones_proveedores_proveedor_id");

        // RF-COM-07: una factura de proveedor se agenda una sola vez.
        builder.HasIndex(o => o.RecepcionId).IsUnique();
        builder.HasIndex(o => new { o.TenantId, o.Activa });
    }
}

internal sealed class ObligacionPagoConfiguration : IEntityTypeConfiguration<ObligacionPago>
{
    public void Configure(EntityTypeBuilder<ObligacionPago> builder)
    {
        builder.ToTable("obligacion_pagos", t =>
        {
            // "vencido" no se guarda: se calcula con la fecha de hoy.
            t.HasCheckConstraint("ck_obligacion_pagos_estado", "estado IN ('pendiente','pagado','omitido')");
            t.HasCheckConstraint("ck_obligacion_pagos_monto", "monto > 0 AND (monto_pagado IS NULL OR monto_pagado > 0)");
            t.HasCheckConstraint("ck_obligacion_pagos_pagado", "estado <> 'pagado' OR (gasto_id IS NOT NULL AND pagado_en IS NOT NULL)");
        });
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Monto).HasPrecision(14, 2);
        builder.Property(p => p.MontoPagado).HasPrecision(14, 2);
        builder.Property(p => p.Estado).ComoTexto(15);
        builder.HasOne<Obligacion>().WithMany().HasForeignKey(p => p.ObligacionId).OnDelete(DeleteBehavior.Restrict);

        // Una ocurrencia por fecha de la regla; un gasto paga una sola ocurrencia.
        builder.HasIndex(p => new { p.ObligacionId, p.FechaOriginal }).IsUnique();
        builder.HasIndex(p => p.GastoId).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.Estado, p.FechaVencimiento }).HasDatabaseName("ix_obligacion_pagos_venc");
    }
}

// ---------- Tablas de otros módulos, leídas aquí sin crearlas ni migrarlas ----------

internal sealed class ProveedorRefConfiguration : IEntityTypeConfiguration<ProveedorRef>
{
    public void Configure(EntityTypeBuilder<ProveedorRef> builder)
    {
        builder.ToTable("proveedores", t => t.ExcludeFromMigrations());
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Nombre).HasMaxLength(150);
    }
}

internal sealed class CategoriaGastoRefConfiguration : IEntityTypeConfiguration<CategoriaGastoRef>
{
    public void Configure(EntityTypeBuilder<CategoriaGastoRef> builder)
    {
        builder.ToTable("categorias_gasto", t => t.ExcludeFromMigrations());
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Nombre).HasMaxLength(80);
    }
}

internal sealed class EmpresaRefConfiguration : IEntityTypeConfiguration<EmpresaRef>
{
    public void Configure(EntityTypeBuilder<EmpresaRef> builder)
    {
        builder.ToTable("tenants", t => t.ExcludeFromMigrations());
        builder.HasKey(e => e.Id);
        builder.Property(e => e.ZonaHoraria).HasMaxLength(50);
    }
}
