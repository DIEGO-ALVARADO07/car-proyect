using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Catalogo.Infrastructure.Persistence;

// Las llaves foráneas a tablas de Plataforma (tenants, usuarios) y los índices únicos sin
// distinguir mayúsculas se crean a mano en la migración Inicial.

internal sealed class CategoriaConfiguration : IEntityTypeConfiguration<Categoria>
{
    public void Configure(EntityTypeBuilder<Categoria> builder)
    {
        builder.ToTable("categorias");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Nombre).HasMaxLength(Categoria.MaxNombre).IsRequired();
        builder.HasOne<Categoria>().WithMany().HasForeignKey(c => c.CategoriaPadreId).OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class MarcaConfiguration : IEntityTypeConfiguration<Marca>
{
    public void Configure(EntityTypeBuilder<Marca> builder)
    {
        builder.ToTable("marcas");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Nombre).HasMaxLength(Marca.MaxNombre).IsRequired();
        builder.Ignore(m => m.DomainEvents);
    }
}

internal sealed class ProductoConfiguration : IEntityTypeConfiguration<Producto>
{
    public void Configure(EntityTypeBuilder<Producto> builder)
    {
        builder.ToTable("productos", t =>
        {
            t.HasCheckConstraint("ck_productos_estado", "estado IN ('activo','pendiente','inactivo')");
            t.HasCheckConstraint("ck_productos_precio", "precio_venta IS NULL OR precio_venta > 0");
            t.HasCheckConstraint("ck_productos_costo", "costo_promedio IS NULL OR costo_promedio >= 0");
            t.HasCheckConstraint("ck_productos_stock",
                "stock_minimo >= 0 AND (stock_maximo IS NULL OR stock_maximo >= stock_minimo)");
        });

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Referencia).HasMaxLength(Producto.MaxReferencia).IsRequired();
        builder.Property(p => p.Nombre).HasMaxLength(Producto.MaxNombre);
        builder.Property(p => p.Descripcion);
        builder.Property(p => p.UnidadMedida).HasMaxLength(Producto.MaxUnidad).IsRequired();
        builder.Property(p => p.CostoPromedio).HasPrecision(14, 2);
        builder.Property(p => p.PrecioVenta).HasPrecision(14, 2);
        builder.Property(p => p.StockMinimo).HasPrecision(12, 3);
        builder.Property(p => p.StockMaximo).HasPrecision(12, 3);
        builder.Property(p => p.Ubicacion).HasMaxLength(Producto.MaxUbicacion);
        builder.Property(p => p.Estado).ComoTexto();
        builder.Property(p => p.CamposFaltantes).IsRequired();

        builder.HasOne<Categoria>().WithMany().HasForeignKey(p => p.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Marca>().WithMany().HasForeignKey(p => p.MarcaId).OnDelete(DeleteBehavior.Restrict);

        // RN-02: referencia única por empresa (se guarda en mayúsculas).
        builder.HasIndex(p => new { p.TenantId, p.Referencia }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.Nombre });
        builder.HasIndex(p => new { p.TenantId, p.Estado });

        builder.Ignore(p => p.SePuedeVender);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class HistorialPrecioConfiguration : IEntityTypeConfiguration<HistorialPrecio>
{
    public void Configure(EntityTypeBuilder<HistorialPrecio> builder)
    {
        builder.ToTable("historial_precios", t =>
            t.HasCheckConstraint("ck_historial_precios_origen", "origen IN ('manual','importacion','recepcion','ajuste')"));

        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.PrecioAnterior).HasPrecision(14, 2);
        builder.Property(h => h.PrecioNuevo).HasPrecision(14, 2);
        builder.Property(h => h.CostoAnterior).HasPrecision(14, 2);
        builder.Property(h => h.CostoNuevo).HasPrecision(14, 2);
        builder.Property(h => h.Origen).ComoTexto();

        builder.HasOne<Producto>().WithMany().HasForeignKey(h => h.ProductoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(h => new { h.ProductoId, h.Fecha });
    }
}
