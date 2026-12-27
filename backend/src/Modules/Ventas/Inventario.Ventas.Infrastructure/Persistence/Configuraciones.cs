using Inventario.SharedKernel.Domain;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Ventas.Infrastructure.Persistence;

// Las llaves foráneas a tenants y a sesiones_caja, la RLS y los permisos (la venta no se borra)
// se crean a mano en las migraciones (Inicial y CreditoYSolicitudes).

internal sealed class ClienteConfiguration : IEntityTypeConfiguration<Cliente>
{
    public void Configure(EntityTypeBuilder<Cliente> builder)
    {
        builder.ToTable("clientes", t =>
        {
            t.HasCheckConstraint("ck_clientes_tipo_documento", "tipo_documento IN ('cc','ce','nit','pas','ppt','ti','otro')");
            t.HasCheckConstraint("ck_clientes_cupo_credito", "cupo_credito >= 0");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.TipoDocumento).ComoTexto(5);
        builder.Property(c => c.NumeroDocumento).HasMaxLength(Cliente.MaxNumeroDocumento).IsRequired();
        builder.Property(c => c.Nombre).HasMaxLength(Cliente.MaxNombre).IsRequired();
        builder.Property(c => c.Telefono).HasMaxLength(Cliente.MaxTelefono);
        builder.Property(c => c.Whatsapp).HasMaxLength(Cliente.MaxTelefono);
        builder.Property(c => c.Email).HasMaxLength(Cliente.MaxEmail);
        builder.Property(c => c.Direccion).HasMaxLength(Cliente.MaxDireccion);
        builder.Property(c => c.Ciudad).HasMaxLength(Cliente.MaxCiudad);
        builder.Property(c => c.CupoCredito).HasPrecision(14, 2);
        builder.Property(c => c.Notas).HasMaxLength(Cliente.MaxNotas);
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(c => c.CreditoHabilitadoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_clientes_usuarios_credito_habilitado_por");

        builder.HasIndex(c => new { c.TenantId, c.TipoDocumento, c.NumeroDocumento }).IsUnique();
        builder.HasIndex(c => new { c.TenantId, c.Nombre });
        builder.HasMany(c => c.Autorizaciones).WithOne().HasForeignKey(a => a.ClienteId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_autorizaciones_cliente_clientes_cliente_id");
    }
}

internal sealed class AutorizacionClienteConfiguration : IEntityTypeConfiguration<AutorizacionCliente>
{
    public void Configure(EntityTypeBuilder<AutorizacionCliente> builder)
    {
        builder.ToTable("autorizaciones_cliente",
            t => t.HasCheckConstraint("ck_autorizaciones_cliente_origen", "origen IN ('ficha','venta','whatsapp','anterior')"));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Origen).ComoTexto(10);
        builder.Property(a => a.Whatsapp).HasMaxLength(Cliente.MaxTelefono);
        builder.Property(a => a.Llamada).HasMaxLength(Cliente.MaxTelefono);
        builder.Property(a => a.Correo).HasMaxLength(Cliente.MaxEmail);
        builder.Property(a => a.Texto).HasMaxLength(AutorizacionCliente.MaxTexto).IsRequired();
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(a => a.UsuarioId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_autorizaciones_cliente_usuarios_usuario_id");

        builder.HasIndex(a => new { a.ClienteId, a.Fecha });
    }
}

internal sealed class VentaConfiguration : IEntityTypeConfiguration<Venta>
{
    public void Configure(EntityTypeBuilder<Venta> builder)
    {
        builder.ToTable("ventas", t =>
        {
            t.HasCheckConstraint("ck_ventas_tipo", "tipo IN ('contado','credito')");
            t.HasCheckConstraint("ck_ventas_estado", "estado IN ('registrada','anulada')");
            t.HasCheckConstraint("ck_ventas_estado_facturacion", "estado_facturacion IN ('por_facturar','facturada')");
            t.HasCheckConstraint("ck_ventas_credito_con_cliente", "tipo = 'contado' OR cliente_id IS NOT NULL");
            t.HasCheckConstraint("ck_ventas_total", "total >= 0 AND total = subtotal - descuento_total");
            t.HasCheckConstraint("ck_ventas_anulacion", "estado = 'registrada' OR (motivo_anulacion IS NOT NULL AND anulada_en IS NOT NULL)");
        });
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.Numero).HasMaxLength(20).IsRequired();
        builder.Property(v => v.Tipo).ComoTexto(10);
        builder.Property(v => v.Estado).ComoTexto(20);
        builder.Property(v => v.EstadoFacturacion).ComoTexto(20);
        builder.Property(v => v.Subtotal).HasPrecision(14, 2);
        builder.Property(v => v.DescuentoTotal).HasPrecision(14, 2);
        builder.Property(v => v.Total).HasPrecision(14, 2);
        builder.Property(v => v.CostoTotal).HasPrecision(14, 2);
        builder.Property(v => v.MotivoAnulacion).HasMaxLength(Venta.MaxMotivo);
        builder.Property(v => v.NumeroFacturaExterna).HasMaxLength(Venta.MaxNumeroFactura);
        builder.Property(v => v.Notas).HasMaxLength(Venta.MaxNotas);
        builder.Ignore(v => v.Margen);
        builder.Ignore(v => v.CuotaInicial);

        builder.HasMany(v => v.Lineas).WithOne().HasForeignKey(l => l.VentaId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(v => v.Lineas).HasField("_lineas").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(v => v.Pagos).WithOne().HasForeignKey(p => p.VentaId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(v => v.Pagos).HasField("_pagos").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<Cliente>().WithMany().HasForeignKey(v => v.ClienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SucursalRef>().WithMany().HasForeignKey(v => v.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_ventas_sucursales_sucursal_id");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(v => v.VendedorId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_ventas_usuarios_vendedor_id");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(v => v.AnuladaPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_ventas_usuarios_anulada_por");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(v => v.FacturadaPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_ventas_usuarios_facturada_por");

        // RN-17: el número es consecutivo por empresa y sucursal.
        builder.HasIndex(v => new { v.TenantId, v.SucursalId, v.Numero }).IsUnique();
        // El historial y el panel piden las ventas de toda la empresa por fecha; con una sucursal elegida sirve el segundo.
        builder.HasIndex(v => new { v.TenantId, v.Fecha });
        builder.HasIndex(v => new { v.TenantId, v.SucursalId, v.Fecha }).HasDatabaseName("ix_ventas_fecha");
        builder.HasIndex(v => new { v.TenantId, v.EstadoFacturacion }).HasDatabaseName("ix_ventas_facturacion");
        builder.HasIndex(v => new { v.VendedorId, v.Fecha });
        builder.HasIndex(v => v.SesionCajaId);
    }
}

internal sealed class VentaDetalleConfiguration : IEntityTypeConfiguration<VentaDetalle>
{
    public void Configure(EntityTypeBuilder<VentaDetalle> builder)
    {
        builder.ToTable("venta_detalles", t =>
        {
            t.HasCheckConstraint("ck_venta_detalles_cantidad", "cantidad > 0");
            t.HasCheckConstraint("ck_venta_detalles_valores",
                "precio_unitario >= 0 AND descuento >= 0 AND costo_unitario >= 0 AND subtotal >= 0");
        });
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Referencia).HasMaxLength(60).IsRequired();
        builder.Property(l => l.Descripcion).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Cantidad).HasPrecision(12, 3);
        builder.Property(l => l.PrecioUnitario).HasPrecision(14, 2);
        builder.Property(l => l.Descuento).HasPrecision(14, 2);
        builder.Property(l => l.CostoUnitario).HasPrecision(14, 2);
        builder.Property(l => l.Subtotal).HasPrecision(14, 2);
        builder.HasOne<ProductoRef>().WithMany().HasForeignKey(l => l.ProductoId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_venta_detalles_productos_producto_id");
    }
}

internal sealed class DevolucionConfiguration : IEntityTypeConfiguration<Devolucion>
{
    public void Configure(EntityTypeBuilder<Devolucion> builder)
    {
        builder.ToTable("devoluciones", t =>
        {
            t.HasCheckConstraint("ck_devoluciones_valores", "total > 0 AND aplicado_credito >= 0 AND reembolsado >= 0 AND costo_devuelto >= 0");
            t.HasCheckConstraint("ck_devoluciones_metodo_reembolso", $"metodo_reembolso IS NULL OR metodo_reembolso IN {MetodosPago.Check}");
        });
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Numero).HasMaxLength(20);
        builder.Property(d => d.Motivo).HasMaxLength(Devolucion.MaxMotivo);
        builder.Property(d => d.Total).HasPrecision(14, 2);
        builder.Property(d => d.CostoDevuelto).HasPrecision(14, 2);
        builder.Property(d => d.AplicadoCredito).HasPrecision(14, 2);
        builder.Property(d => d.Reembolsado).HasPrecision(14, 2);
        builder.Property(d => d.MetodoReembolso).ComoTexto(20);
        builder.HasIndex(d => new { d.TenantId, d.Numero }).IsUnique();
        builder.HasIndex(d => new { d.TenantId, d.Fecha });
        builder.HasIndex(d => d.SesionCajaId);
        builder.HasOne<Venta>().WithMany().HasForeignKey(d => d.VentaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(d => d.UsuarioId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_devoluciones_usuarios_usuario_id");

        builder.HasMany(d => d.Detalles).WithOne().HasForeignKey(x => x.DevolucionId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(d => d.Detalles).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class DevolucionDetalleConfiguration : IEntityTypeConfiguration<DevolucionDetalle>
{
    public void Configure(EntityTypeBuilder<DevolucionDetalle> builder)
    {
        builder.ToTable("devolucion_detalles", t =>
        {
            t.HasCheckConstraint("ck_devolucion_detalles_cantidad", "cantidad > 0");
            t.HasCheckConstraint("ck_devolucion_detalles_valores", "valor >= 0 AND costo_unitario >= 0");
        });
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Cantidad).HasPrecision(12, 3);
        builder.Property(d => d.Valor).HasPrecision(14, 2);
        builder.Property(d => d.CostoUnitario).HasPrecision(14, 2);
        builder.HasOne<VentaDetalle>().WithMany().HasForeignKey(d => d.VentaDetalleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductoRef>().WithMany().HasForeignKey(d => d.ProductoId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_devolucion_detalles_productos_producto_id");
    }
}

internal sealed class VentaPagoConfiguration : IEntityTypeConfiguration<VentaPago>
{
    public void Configure(EntityTypeBuilder<VentaPago> builder)
    {
        builder.ToTable("venta_pagos", t =>
        {
            t.HasCheckConstraint("ck_venta_pagos_metodo_pago", $"metodo_pago IN {MetodosPago.Check}");
            t.HasCheckConstraint("ck_venta_pagos_valor", "valor > 0");
        });
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.MetodoPago).ComoTexto(20);
        builder.Property(p => p.Valor).HasPrecision(14, 2);
        builder.Property(p => p.Referencia).HasMaxLength(VentaPago.MaxReferencia);
    }
}

internal sealed class SolicitudCreditoConfiguration : IEntityTypeConfiguration<SolicitudCredito>
{
    public void Configure(EntityTypeBuilder<SolicitudCredito> builder)
    {
        builder.ToTable("solicitudes_credito", t =>
        {
            // "vencida" se guarda solo cuando se libera al cliente para una nueva solicitud.
            t.HasCheckConstraint("ck_solicitudes_credito_estado", "estado IN ('pendiente','aprobada','rechazada','vencida','cancelada')");
            t.HasCheckConstraint("ck_solicitudes_credito_frecuencia", "frecuencia IN ('unica','semanal','quincenal','mensual')");
            t.HasCheckConstraint("ck_solicitudes_credito_valores", "cuota_inicial >= 0 AND cuota_inicial < total");
            t.HasCheckConstraint("ck_solicitudes_credito_aprobada", "estado <> 'aprobada' OR venta_id IS NOT NULL");
            t.HasCheckConstraint("ck_solicitudes_credito_rechazada", "estado <> 'rechazada' OR motivo_rechazo IS NOT NULL");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Carrito).ComoJsonb().IsRequired();
        builder.Property(s => s.Total).HasPrecision(14, 2);
        builder.Property(s => s.CuotaInicial).HasPrecision(14, 2);
        builder.Property(s => s.Frecuencia).ComoTexto(15);
        builder.Property(s => s.Estado).ComoTexto(15);
        builder.Property(s => s.MotivoRechazo).HasMaxLength(SolicitudCredito.MaxMotivo);

        builder.HasOne<Cliente>().WithMany().HasForeignKey(s => s.ClienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Venta>().WithOne().HasForeignKey<SolicitudCredito>(s => s.VentaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SucursalRef>().WithMany().HasForeignKey(s => s.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_solicitudes_credito_sucursales_sucursal_id");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(s => s.SolicitadoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_solicitudes_credito_usuarios_solicitado_por");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(s => s.ResueltoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_solicitudes_credito_usuarios_resuelto_por");

        builder.HasIndex(s => s.VentaId).IsUnique();
        builder.HasIndex(s => new { s.TenantId, s.Estado, s.CreadoEn }).HasDatabaseName("ix_solicitudes_pendientes");
        // Una sola solicitud pendiente por cliente.
        builder.HasIndex(s => s.ClienteId).IsUnique().HasFilter("estado = 'pendiente'")
            .HasDatabaseName("ux_solicitudes_credito_pendiente_por_cliente");
    }
}

// ---------- Tablas de otros módulos, leídas aquí sin crearlas ni migrarlas ----------

internal sealed class ProductoRefConfiguration : IEntityTypeConfiguration<ProductoRef>
{
    public void Configure(EntityTypeBuilder<ProductoRef> builder)
    {
        builder.ToTable("productos", t => t.ExcludeFromMigrations());
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Referencia).HasMaxLength(60);
        builder.Property(p => p.Nombre).HasMaxLength(200);
        builder.Property(p => p.UnidadMedida).HasMaxLength(10);
        builder.Property(p => p.PrecioVenta).HasPrecision(14, 2);
        builder.Property(p => p.CostoPromedio).HasPrecision(14, 2);
        builder.Property(p => p.Estado).HasMaxLength(20);
    }
}

internal sealed class UsuarioRefConfiguration : IEntityTypeConfiguration<UsuarioRef>
{
    public void Configure(EntityTypeBuilder<UsuarioRef> builder)
    {
        builder.ToTable("usuarios", t => t.ExcludeFromMigrations());
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Nombre).HasMaxLength(120);
        builder.Property(u => u.DescuentoMaximoPct).HasPrecision(5, 2);
    }
}

internal sealed class SucursalRefConfiguration : IEntityTypeConfiguration<SucursalRef>
{
    public void Configure(EntityTypeBuilder<SucursalRef> builder)
    {
        builder.ToTable("sucursales", t => t.ExcludeFromMigrations());
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Nombre).HasMaxLength(100);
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

internal sealed class ConfiguracionRefConfiguration : IEntityTypeConfiguration<ConfiguracionRef>
{
    public void Configure(EntityTypeBuilder<ConfiguracionRef> builder)
    {
        builder.ToTable("configuraciones_empresa", t => t.ExcludeFromMigrations());
        builder.HasKey(c => c.TenantId);
    }
}

internal sealed class ValorUvtRefConfiguration : IEntityTypeConfiguration<ValorUvtRef>
{
    public void Configure(EntityTypeBuilder<ValorUvtRef> builder)
    {
        builder.ToTable("valores_uvt", t => t.ExcludeFromMigrations());
        builder.HasKey(u => u.Anio);
        builder.Property(u => u.Valor).HasPrecision(14, 2);
    }
}

internal sealed class CreditoRefConfiguration : IEntityTypeConfiguration<CreditoRef>
{
    public void Configure(EntityTypeBuilder<CreditoRef> builder)
    {
        // La crea la Cartera, que migra después de Ventas: aquí solo se consulta.
        builder.ToTable("creditos", t => t.ExcludeFromMigrations());
        builder.HasKey(c => c.Id);
    }
}
