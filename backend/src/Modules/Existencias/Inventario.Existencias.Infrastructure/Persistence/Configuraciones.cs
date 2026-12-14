using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Existencias.Infrastructure.Persistence;

// Las llaves foráneas a tablas de otros módulos (tenants, sucursales, usuarios, productos), la
// RLS y los permisos de solo inserción del kardex se crean a mano en la migración Inicial.

internal sealed class MovimientoInventarioConfiguration : IEntityTypeConfiguration<MovimientoInventario>
{
    public void Configure(EntityTypeBuilder<MovimientoInventario> builder)
    {
        builder.ToTable("movimientos_inventario", t =>
        {
            t.HasCheckConstraint("ck_movimientos_inventario_tipo",
                "tipo IN ('carga_inicial','venta','anulacion_venta','devolucion','compra'," +
                "'ajuste_conteo','ajuste_manual','traslado_salida','traslado_entrada')");
            t.HasCheckConstraint("ck_movimientos_inventario_cantidad", "cantidad <> 0");
        });
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Tipo).ComoTexto(30);
        builder.Property(m => m.Cantidad).HasPrecision(12, 3);
        builder.Property(m => m.CostoUnitario).HasPrecision(14, 2);
        builder.Property(m => m.SaldoResultante).HasPrecision(12, 3);
        builder.Property(m => m.DocumentoTipo).HasMaxLength(MovimientoInventario.MaxDocumentoTipo);
        builder.Property(m => m.Motivo).HasMaxLength(MovimientoInventario.MaxMotivo);

        builder.HasOne<ProductoRef>().WithMany().HasForeignKey(m => m.ProductoId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_movimientos_inventario_productos_producto_id");
        builder.HasOne<SucursalRef>().WithMany().HasForeignKey(m => m.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_movimientos_inventario_sucursales_sucursal_id");
        builder.HasIndex(m => new { m.TenantId, m.ProductoId, m.Fecha }).HasDatabaseName("ix_kardex_producto");
        builder.HasIndex(m => new { m.DocumentoTipo, m.DocumentoId });
    }
}

internal sealed class ExistenciaConfiguration : IEntityTypeConfiguration<Existencia>
{
    public void Configure(EntityTypeBuilder<Existencia> builder)
    {
        builder.ToTable("existencias");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Cantidad).HasPrecision(12, 3);
        builder.HasOne<ProductoRef>().WithMany().HasForeignKey(e => e.ProductoId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_existencias_productos_producto_id");
        builder.HasOne<SucursalRef>().WithMany().HasForeignKey(e => e.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_existencias_sucursales_sucursal_id");
        builder.HasIndex(e => new { e.ProductoId, e.SucursalId }).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.SucursalId });
    }
}

/// <summary>Tabla productos del Catálogo, leída aquí sin crearla ni migrarla.</summary>
internal sealed class ProductoRefConfiguration : IEntityTypeConfiguration<ProductoRef>
{
    public void Configure(EntityTypeBuilder<ProductoRef> builder)
    {
        builder.ToTable("productos", t => t.ExcludeFromMigrations());
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Referencia).HasMaxLength(60);
        builder.Property(p => p.Nombre).HasMaxLength(200);
        builder.Property(p => p.UnidadMedida).HasMaxLength(10);
        builder.Property(p => p.CostoPromedio).HasPrecision(14, 2);
        builder.Property(p => p.Estado).HasMaxLength(20);
    }
}

/// <summary>Tabla sucursales de Plataforma, leída aquí sin crearla ni migrarla.</summary>
internal sealed class SucursalRefConfiguration : IEntityTypeConfiguration<SucursalRef>
{
    public void Configure(EntityTypeBuilder<SucursalRef> builder)
    {
        builder.ToTable("sucursales", t => t.ExcludeFromMigrations());
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Nombre).HasMaxLength(120);
    }
}
