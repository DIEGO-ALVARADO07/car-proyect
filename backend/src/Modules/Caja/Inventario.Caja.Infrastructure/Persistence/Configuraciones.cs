using Inventario.Caja.Domain;
using Inventario.SharedKernel.Domain;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Caja.Infrastructure.Persistence;

// Las llaves foráneas a tenants, la RLS y los permisos de solo inserción del libro de caja se
// crean a mano en la migración Inicial.

internal sealed class CajaConfiguration : IEntityTypeConfiguration<CajaRegistradora>
{
    public void Configure(EntityTypeBuilder<CajaRegistradora> builder)
    {
        builder.ToTable("cajas");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Nombre).HasMaxLength(CajaRegistradora.MaxNombre).IsRequired();

        builder.HasOne<SucursalRef>().WithMany().HasForeignKey(c => c.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_cajas_sucursales_sucursal_id");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_cajas_usuarios_usuario_id");

        // Una caja por vendedor en cada sucursal.
        builder.HasIndex(c => new { c.SucursalId, c.UsuarioId }).IsUnique();
        builder.HasIndex(c => new { c.TenantId, c.SucursalId });
    }
}

internal sealed class SesionCajaConfiguration : IEntityTypeConfiguration<SesionCaja>
{
    public void Configure(EntityTypeBuilder<SesionCaja> builder)
    {
        builder.ToTable("sesiones_caja", t =>
        {
            t.HasCheckConstraint("ck_sesiones_caja_estado", "estado IN ('abierta','cerrada')");
            t.HasCheckConstraint("ck_sesiones_caja_monto_apertura", "monto_apertura >= 0");
            t.HasCheckConstraint("ck_sesiones_caja_cierre",
                "estado = 'abierta' OR (cerrada_en IS NOT NULL AND efectivo_contado IS NOT NULL AND efectivo_esperado IS NOT NULL)");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Estado).ComoTexto(20);
        builder.Property(s => s.MontoApertura).HasPrecision(14, 2);
        builder.Property(s => s.EfectivoEsperado).HasPrecision(14, 2);
        builder.Property(s => s.EfectivoContado).HasPrecision(14, 2);
        builder.Property(s => s.Diferencia).HasPrecision(14, 2);
        builder.Property(s => s.Justificacion).HasMaxLength(SesionCaja.MaxJustificacion);
        builder.Ignore(s => s.EstaAbierta);

        builder.HasOne<CajaRegistradora>().WithMany().HasForeignKey(s => s.CajaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SucursalRef>().WithMany().HasForeignKey(s => s.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sesiones_caja_sucursales_sucursal_id");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(s => s.UsuarioId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sesiones_caja_usuarios_usuario_id");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(s => s.CerradaPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sesiones_caja_usuarios_cerrada_por");

        // RF-CAJ-01: una sola sesión abierta por caja, y el vendedor no puede tener dos cajas abiertas.
        builder.HasIndex(s => s.CajaId).IsUnique().HasFilter("estado = 'abierta'").HasDatabaseName("ux_sesion_abierta_por_caja");
        builder.HasIndex(s => s.UsuarioId).IsUnique().HasFilter("estado = 'abierta'").HasDatabaseName("ux_sesion_abierta_por_usuario");
        builder.HasIndex(s => new { s.TenantId, s.AbiertaEn });
    }
}

internal sealed class MovimientoCajaConfiguration : IEntityTypeConfiguration<MovimientoCaja>
{
    public void Configure(EntityTypeBuilder<MovimientoCaja> builder)
    {
        builder.ToTable("movimientos_caja", t =>
        {
            t.HasCheckConstraint("ck_movimientos_caja_tipo",
                "tipo IN ('venta','abono','gasto','ingreso_otro','retiro','anulacion')");
            t.HasCheckConstraint("ck_movimientos_caja_metodo_pago", $"metodo_pago IN {MetodosPago.Check}");
            t.HasCheckConstraint("ck_movimientos_caja_valor", "valor <> 0");
        });
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Tipo).ComoTexto(20);
        builder.Property(m => m.MetodoPago).ComoTexto(20);
        builder.Property(m => m.Valor).HasPrecision(14, 2);
        builder.Property(m => m.DocumentoTipo).HasMaxLength(MovimientoCaja.MaxDocumentoTipo);
        builder.Property(m => m.Descripcion).HasMaxLength(MovimientoCaja.MaxDescripcion);

        builder.HasOne<SesionCaja>().WithMany().HasForeignKey(m => m.SesionCajaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(m => m.UsuarioId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_movimientos_caja_usuarios_usuario_id");
        builder.HasIndex(m => new { m.SesionCajaId, m.Fecha });
        builder.HasIndex(m => new { m.DocumentoTipo, m.DocumentoId });
    }
}

/// <summary>Tabla usuarios de Plataforma, leída aquí sin crearla ni migrarla.</summary>
internal sealed class UsuarioRefConfiguration : IEntityTypeConfiguration<UsuarioRef>
{
    public void Configure(EntityTypeBuilder<UsuarioRef> builder)
    {
        builder.ToTable("usuarios", t => t.ExcludeFromMigrations());
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Nombre).HasMaxLength(120);
    }
}

/// <summary>Tabla sucursales de Plataforma, leída aquí sin crearla ni migrarla.</summary>
internal sealed class SucursalRefConfiguration : IEntityTypeConfiguration<SucursalRef>
{
    public void Configure(EntityTypeBuilder<SucursalRef> builder)
    {
        builder.ToTable("sucursales", t => t.ExcludeFromMigrations());
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Nombre).HasMaxLength(100);
    }
}
