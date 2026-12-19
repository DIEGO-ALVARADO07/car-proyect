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
        builder.Property(p => p.Atributos).ComoJsonb().IsRequired().HasDefaultValueSql("'{}'::jsonb");

        builder.HasOne<Categoria>().WithMany().HasForeignKey(p => p.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Marca>().WithMany().HasForeignKey(p => p.MarcaId).OnDelete(DeleteBehavior.Restrict);

        // RN-02: referencia única por empresa (se guarda en mayúsculas).
        builder.HasIndex(p => new { p.TenantId, p.Referencia }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.Nombre });
        builder.HasIndex(p => new { p.TenantId, p.Estado });

        // Proveedores del producto: parte del agregado (se borran con él al quitarlos de la lista).
        builder.HasMany(p => p.Proveedores).WithOne().HasForeignKey(pp => pp.ProductoId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Proveedores).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(p => p.Compatibilidades).WithOne().HasForeignKey(c => c.ProductoId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Compatibilidades).UsePropertyAccessMode(PropertyAccessMode.Field);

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

internal sealed class CompatibilidadVehicularConfiguration : IEntityTypeConfiguration<CompatibilidadVehicular>
{
    public void Configure(EntityTypeBuilder<CompatibilidadVehicular> builder)
    {
        builder.ToTable("compatibilidades_producto", t =>
        {
            t.HasCheckConstraint("ck_compatibilidades_anios",
                "(anio_desde IS NULL OR anio_desde >= 1900) AND (anio_hasta IS NULL OR anio_hasta >= 1900) " +
                "AND (anio_desde IS NULL OR anio_hasta IS NULL OR anio_desde <= anio_hasta)");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.MarcaVehiculo).HasMaxLength(CompatibilidadVehicular.MaxMarca).IsRequired();
        builder.Property(c => c.LineaModelo).HasMaxLength(CompatibilidadVehicular.MaxLinea);
        builder.Property(c => c.Motor).HasMaxLength(CompatibilidadVehicular.MaxMotor);
        builder.Property(c => c.Nota).HasMaxLength(CompatibilidadVehicular.MaxNota);
        // El índice de búsqueda y el de "mismo vehículo una sola vez" (sin distinguir mayúsculas)
        // se crean a mano en la migración.
    }
}

/// <summary>Tabla existencias del módulo Inventario, leída aquí sin crearla ni migrarla.</summary>
internal sealed class ExistenciaRefConfiguration : IEntityTypeConfiguration<ExistenciaRef>
{
    public void Configure(EntityTypeBuilder<ExistenciaRef> builder)
    {
        builder.ToTable("existencias", t => t.ExcludeFromMigrations());
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Cantidad).HasPrecision(12, 3);
    }
}

/// <summary>Tabla tenants de Plataforma, leída aquí sin crearla ni migrarla.</summary>
internal sealed class EmpresaRefConfiguration : IEntityTypeConfiguration<EmpresaRef>
{
    public void Configure(EntityTypeBuilder<EmpresaRef> builder)
    {
        builder.ToTable("tenants", t => t.ExcludeFromMigrations());
        builder.HasKey(e => e.Id);
    }
}

/// <summary>Tabla plantillas_industria de Plataforma, leída aquí sin crearla ni migrarla.</summary>
internal sealed class PlantillaRefConfiguration : IEntityTypeConfiguration<PlantillaRef>
{
    public void Configure(EntityTypeBuilder<PlantillaRef> builder)
    {
        builder.ToTable("plantillas_industria", t => t.ExcludeFromMigrations());
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Codigo).HasMaxLength(40);
        builder.Property(p => p.Nombre).HasMaxLength(100);
        builder.Property(p => p.EsquemaAtributos).ComoJsonb();
    }
}

/// <summary>Tabla del módulo Proveedores, leída aquí sin crearla ni migrarla.</summary>
internal sealed class ProveedorRefConfiguration : IEntityTypeConfiguration<ProveedorRef>
{
    public void Configure(EntityTypeBuilder<ProveedorRef> builder)
    {
        builder.ToTable("proveedores", t => t.ExcludeFromMigrations());
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Codigo).HasMaxLength(30);
        builder.Property(p => p.Nombre).HasMaxLength(150).IsRequired();
    }
}

internal sealed class ProveedorMarcaConfiguration : IEntityTypeConfiguration<ProveedorMarca>
{
    public void Configure(EntityTypeBuilder<ProveedorMarca> builder)
    {
        builder.ToTable("proveedor_marcas");
        builder.HasKey(pm => new { pm.ProveedorId, pm.MarcaId });
        builder.HasOne<ProveedorRef>().WithMany().HasForeignKey(pm => pm.ProveedorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Marca>().WithMany().HasForeignKey(pm => pm.MarcaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(pm => new { pm.TenantId, pm.MarcaId });
    }
}

internal sealed class ProductoProveedorConfiguration : IEntityTypeConfiguration<ProductoProveedor>
{
    public void Configure(EntityTypeBuilder<ProductoProveedor> builder)
    {
        builder.ToTable("producto_proveedores", t =>
        {
            t.HasCheckConstraint("ck_producto_proveedores_costo", "costo IS NULL OR costo >= 0");
            t.HasCheckConstraint("ck_producto_proveedores_entrega", "tiempo_entrega_dias IS NULL OR tiempo_entrega_dias BETWEEN 0 AND 365");
        });
        builder.HasKey(pp => pp.Id);
        builder.Property(pp => pp.Id).ValueGeneratedNever();
        builder.Property(pp => pp.ReferenciaProveedor).HasMaxLength(ProductoProveedor.MaxReferencia);
        builder.Property(pp => pp.Costo).HasPrecision(14, 2);

        builder.HasOne<ProveedorRef>().WithMany().HasForeignKey(pp => pp.ProveedorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(pp => new { pp.ProductoId, pp.ProveedorId }).IsUnique();
        builder.HasIndex(pp => new { pp.TenantId, pp.ProveedorId });
        // "Un solo principal por producto" se crea a mano en la migración como restricción
        // diferible, para poder cambiar de principal en una sola transacción.
    }
}