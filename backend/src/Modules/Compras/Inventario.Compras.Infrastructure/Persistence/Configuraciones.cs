using Inventario.Compras.Domain;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Compras.Infrastructure.Persistence;

// Las llaves foráneas a tenants, la RLS y los permisos (una recepción confirmada no se borra) se
// crean a mano en la migración Inicial.

internal sealed class OrdenCompraConfiguration : IEntityTypeConfiguration<OrdenCompra>
{
    public void Configure(EntityTypeBuilder<OrdenCompra> builder)
    {
        builder.ToTable("ordenes_compra", t =>
        {
            t.HasCheckConstraint("ck_ordenes_compra_estado", "estado IN ('borrador','enviada','parcial','recibida','cancelada')");
            t.HasCheckConstraint("ck_ordenes_compra_total", "total_estimado >= 0");
        });
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Numero).HasMaxLength(20).IsRequired();
        builder.Property(o => o.Estado).ComoTexto(20);
        builder.Property(o => o.TotalEstimado).HasPrecision(14, 2);
        builder.Property(o => o.Notas).HasMaxLength(OrdenCompra.MaxNotas);
        builder.Ignore(o => o.AdmiteRecepcion);

        builder.HasMany(o => o.Lineas).WithOne().HasForeignKey(l => l.OrdenCompraId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Lineas).HasField("_lineas").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<SucursalCompra>().WithMany().HasForeignKey(o => o.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_ordenes_compra_sucursales_sucursal_id");
        builder.HasOne<ProveedorCompra>().WithMany().HasForeignKey(o => o.ProveedorId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_ordenes_compra_proveedores_proveedor_id");
        builder.HasOne<UsuarioCompra>().WithMany().HasForeignKey(o => o.CreadoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_ordenes_compra_usuarios_creado_por");

        // RN-17: el número es consecutivo por empresa y sucursal.
        builder.HasIndex(o => new { o.TenantId, o.SucursalId, o.Numero }).IsUnique();
        builder.HasIndex(o => new { o.TenantId, o.ProveedorId, o.Estado });
    }
}

internal sealed class OrdenCompraDetalleConfiguration : IEntityTypeConfiguration<OrdenCompraDetalle>
{
    public void Configure(EntityTypeBuilder<OrdenCompraDetalle> builder)
    {
        builder.ToTable("orden_compra_detalles", t =>
        {
            t.HasCheckConstraint("ck_orden_compra_detalles_cantidades", "cantidad_pedida > 0 AND cantidad_recibida >= 0");
            t.HasCheckConstraint("ck_orden_compra_detalles_costo", "costo_unitario IS NULL OR costo_unitario >= 0");
        });
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.ReferenciaProveedor).HasMaxLength(OrdenCompraDetalle.MaxReferencia);
        builder.Property(l => l.CantidadPedida).HasPrecision(12, 3);
        builder.Property(l => l.CantidadRecibida).HasPrecision(12, 3);
        builder.Property(l => l.CostoUnitario).HasPrecision(14, 2);
        builder.Ignore(l => l.Pendiente);
        builder.HasOne<ProductoCompra>().WithMany().HasForeignKey(l => l.ProductoId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_orden_compra_detalles_productos_producto_id");
        builder.HasIndex(l => new { l.OrdenCompraId, l.ProductoId }).IsUnique();
    }
}

internal sealed class RecepcionConfiguration : IEntityTypeConfiguration<Recepcion>
{
    public void Configure(EntityTypeBuilder<Recepcion> builder)
    {
        builder.ToTable("recepciones", t =>
        {
            t.HasCheckConstraint("ck_recepciones_origen", "origen IN ('manual','factura_pdf')");
            t.HasCheckConstraint("ck_recepciones_estado", "estado IN ('en_revision','confirmada','descartada')");
            t.HasCheckConstraint("ck_recepciones_confirmada",
                "estado <> 'confirmada' OR (confirmado_por IS NOT NULL AND confirmado_en IS NOT NULL AND fecha_vencimiento_pago IS NOT NULL)");
            t.HasCheckConstraint("ck_recepciones_total", "total >= 0");
            t.HasCheckConstraint("ck_recepciones_total_factura", "total_factura IS NULL OR total_factura >= 0");
            // RF-COM-12: la recepción leída de un PDF siempre guarda el archivo.
            t.HasCheckConstraint("ck_recepciones_archivo",
                "origen <> 'factura_pdf' OR (archivo_clave IS NOT NULL AND archivo_sha256 IS NOT NULL)");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Origen).ComoTexto(15);
        builder.Property(r => r.Estado).ComoTexto(15);
        builder.Property(r => r.NumeroFacturaProveedor).HasMaxLength(Recepcion.MaxNumeroFactura);
        builder.Property(r => r.Total).HasPrecision(14, 2);
        builder.Property(r => r.Notas).HasMaxLength(Recepcion.MaxNotas);
        builder.Property(r => r.TotalFactura).HasPrecision(14, 2);
        builder.Property(r => r.ArchivoClave).HasMaxLength(200);
        builder.Property(r => r.ArchivoNombre).HasMaxLength(Recepcion.MaxNombreArchivo);
        builder.Property(r => r.ArchivoSha256).HasMaxLength(64).IsFixedLength();
        builder.Property(r => r.AdvertenciasLectura).ComoJsonb().HasDefaultValueSql("'[]'::jsonb");
        builder.Ignore(r => r.LineasIncluidas);
        builder.Ignore(r => r.MontoAPagar);

        builder.HasMany(r => r.Lineas).WithOne().HasForeignKey(l => l.RecepcionId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Lineas).HasField("_lineas").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<OrdenCompra>().WithMany().HasForeignKey(r => r.OrdenCompraId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SucursalCompra>().WithMany().HasForeignKey(r => r.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_recepciones_sucursales_sucursal_id");
        builder.HasOne<ProveedorCompra>().WithMany().HasForeignKey(r => r.ProveedorId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_recepciones_proveedores_proveedor_id");
        builder.HasOne<UsuarioCompra>().WithMany().HasForeignKey(r => r.RecibidoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_recepciones_usuarios_recibido_por");
        builder.HasOne<UsuarioCompra>().WithMany().HasForeignKey(r => r.ConfirmadoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_recepciones_usuarios_confirmado_por");

        // RN-29: una factura del proveedor se carga una sola vez (las descartadas no cuentan).
        builder.HasIndex(r => new { r.TenantId, r.ProveedorId, r.NumeroFacturaProveedor }).IsUnique()
            .HasFilter("numero_factura_proveedor IS NOT NULL AND estado <> 'descartada'")
            .HasDatabaseName("ux_recepciones_factura");
        // RN-29: el mismo PDF (misma huella) tampoco se carga dos veces.
        builder.HasIndex(r => new { r.TenantId, r.ProveedorId, r.ArchivoSha256 }).IsUnique()
            .HasFilter("archivo_sha256 IS NOT NULL AND estado <> 'descartada'")
            .HasDatabaseName("ux_recepciones_archivo");
        builder.HasIndex(r => new { r.TenantId, r.Estado, r.Fecha });
        builder.HasIndex(r => new { r.TenantId, r.FechaVencimientoPago });
    }
}

internal sealed class RecepcionDetalleConfiguration : IEntityTypeConfiguration<RecepcionDetalle>
{
    public void Configure(EntityTypeBuilder<RecepcionDetalle> builder)
    {
        builder.ToTable("recepcion_detalles", t =>
        {
            t.HasCheckConstraint("ck_recepcion_detalles_cantidad", "cantidad > 0");
            t.HasCheckConstraint("ck_recepcion_detalles_costo", "costo_unitario >= 0");
            t.HasCheckConstraint("ck_recepcion_detalles_precio", "precio_venta_nuevo IS NULL OR precio_venta_nuevo > 0");
        });
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.ReferenciaProveedor).HasMaxLength(OrdenCompraDetalle.MaxReferencia);
        builder.Property(l => l.DescripcionFactura).HasMaxLength(RecepcionDetalle.MaxDescripcion);
        builder.Property(l => l.Cantidad).HasPrecision(12, 3);
        builder.Property(l => l.CostoUnitario).HasPrecision(14, 2);
        builder.Property(l => l.PrecioVentaAnterior).HasPrecision(14, 2);
        builder.Property(l => l.PrecioVentaNuevo).HasPrecision(14, 2);
        builder.Ignore(l => l.Subtotal);
        builder.HasOne<OrdenCompraDetalle>().WithMany().HasForeignKey(l => l.OrdenCompraDetalleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductoCompra>().WithMany().HasForeignKey(l => l.ProductoId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_recepcion_detalles_productos_producto_id");
    }
}

// ---------- Tablas de otros módulos, leídas aquí sin crearlas ni migrarlas ----------

internal sealed class ProductoCompraConfiguration : IEntityTypeConfiguration<ProductoCompra>
{
    public void Configure(EntityTypeBuilder<ProductoCompra> builder)
    {
        builder.ToTable("productos", t => t.ExcludeFromMigrations());
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Referencia).HasMaxLength(60);
        builder.Property(p => p.Nombre).HasMaxLength(200);
        builder.Property(p => p.UnidadMedida).HasMaxLength(10);
        builder.Property(p => p.PrecioVenta).HasPrecision(14, 2);
        builder.Property(p => p.CostoPromedio).HasPrecision(14, 2);
        builder.Property(p => p.StockMinimo).HasPrecision(12, 3);
        builder.Property(p => p.StockMaximo).HasPrecision(12, 3);
        builder.Property(p => p.Estado).HasMaxLength(20);
    }
}

internal sealed class ExistenciaCompraConfiguration : IEntityTypeConfiguration<ExistenciaCompra>
{
    public void Configure(EntityTypeBuilder<ExistenciaCompra> builder)
    {
        builder.ToTable("existencias", t => t.ExcludeFromMigrations());
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Cantidad).HasPrecision(12, 3);
    }
}

internal sealed class ProductoProveedorCompraConfiguration : IEntityTypeConfiguration<ProductoProveedorCompra>
{
    public void Configure(EntityTypeBuilder<ProductoProveedorCompra> builder)
    {
        builder.ToTable("producto_proveedores", t => t.ExcludeFromMigrations());
        builder.HasKey(p => p.Id);
        builder.Property(p => p.ReferenciaProveedor).HasMaxLength(60);
        builder.Property(p => p.Costo).HasPrecision(14, 2);
    }
}

internal sealed class ProveedorCompraConfiguration : IEntityTypeConfiguration<ProveedorCompra>
{
    public void Configure(EntityTypeBuilder<ProveedorCompra> builder)
    {
        builder.ToTable("proveedores", t => t.ExcludeFromMigrations());
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Codigo).HasMaxLength(30);
        builder.Property(p => p.Nombre).HasMaxLength(150);
        builder.Property(p => p.Telefono).HasMaxLength(20);
        builder.Property(p => p.Whatsapp).HasMaxLength(20);
    }
}

internal sealed class CategoriaCompraConfiguration : IEntityTypeConfiguration<CategoriaCompra>
{
    public void Configure(EntityTypeBuilder<CategoriaCompra> builder)
    {
        builder.ToTable("categorias", t => t.ExcludeFromMigrations());
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Nombre).HasMaxLength(100);
    }
}

internal sealed class MarcaCompraConfiguration : IEntityTypeConfiguration<MarcaCompra>
{
    public void Configure(EntityTypeBuilder<MarcaCompra> builder)
    {
        builder.ToTable("marcas", t => t.ExcludeFromMigrations());
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Nombre).HasMaxLength(100);
    }
}

internal sealed class SucursalCompraConfiguration : IEntityTypeConfiguration<SucursalCompra>
{
    public void Configure(EntityTypeBuilder<SucursalCompra> builder)
    {
        builder.ToTable("sucursales", t => t.ExcludeFromMigrations());
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Nombre).HasMaxLength(100);
    }
}

internal sealed class UsuarioCompraConfiguration : IEntityTypeConfiguration<UsuarioCompra>
{
    public void Configure(EntityTypeBuilder<UsuarioCompra> builder)
    {
        builder.ToTable("usuarios", t => t.ExcludeFromMigrations());
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Nombre).HasMaxLength(120);
    }
}

internal sealed class EmpresaCompraConfiguration : IEntityTypeConfiguration<EmpresaCompra>
{
    public void Configure(EntityTypeBuilder<EmpresaCompra> builder)
    {
        builder.ToTable("tenants", t => t.ExcludeFromMigrations());
        builder.HasKey(e => e.Id);
        builder.Property(e => e.ZonaHoraria).HasMaxLength(50);
    }
}
