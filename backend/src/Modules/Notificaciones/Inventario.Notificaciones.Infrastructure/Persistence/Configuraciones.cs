using Inventario.Notificaciones.Domain;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Notificaciones.Infrastructure.Persistence;

// Las llaves foráneas a tenants y usuarios, la RLS y los permisos se crean a mano en la migración Inicial.

internal sealed class EventoNotificacionConfiguration : IEntityTypeConfiguration<EventoNotificacion>
{
    public void Configure(EntityTypeBuilder<EventoNotificacion> builder)
    {
        builder.ToTable("eventos_notificacion", t => t.HasCheckConstraint("ck_eventos_notificacion_destinatario",
            "destinatario_defecto IN ('dueno','vendedores','responsable','solicitante','cliente','todos')"));
        builder.HasKey(e => e.Codigo);
        builder.Property(e => e.Codigo).HasMaxLength(50);
        builder.Property(e => e.Nombre).HasMaxLength(120).IsRequired();
        builder.Property(e => e.Descripcion).HasMaxLength(300);
        builder.Property(e => e.DestinatarioDefecto).ComoTexto(20);
        builder.Ignore(e => e.AdmiteWhatsapp);

        // Catálogo global (matriz 3.12.1): lo crea la migración; la app solo lo lee.
        builder.HasData(EventoNotificacion.Catalogo.Select(e => new
        {
            e.Codigo, e.Nombre, e.Descripcion, e.DestinatarioDefecto, e.CanalInappDefecto, e.CanalPushDefecto, e.CanalWhatsappDefecto,
        }));
    }
}

internal sealed class ReglaNotificacionConfiguration : IEntityTypeConfiguration<ReglaNotificacion>
{
    public void Configure(EntityTypeBuilder<ReglaNotificacion> builder)
    {
        builder.ToTable("reglas_notificacion");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.EventoCodigo).HasMaxLength(50);
        builder.Property(r => r.Parametros).ComoJsonb().HasDefaultValueSql("'{}'::jsonb");
        builder.HasOne<EventoNotificacion>().WithMany().HasForeignKey(r => r.EventoCodigo).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.TenantId, r.EventoCodigo }).IsUnique();
    }
}

internal sealed class PreferenciaNotificacionConfiguration : IEntityTypeConfiguration<PreferenciaNotificacion>
{
    public void Configure(EntityTypeBuilder<PreferenciaNotificacion> builder)
    {
        builder.ToTable("preferencias_notificacion");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.EventoCodigo).HasMaxLength(50);
        builder.HasOne<EventoNotificacion>().WithMany().HasForeignKey(p => p.EventoCodigo).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.UsuarioId, p.EventoCodigo }).IsUnique();
    }
}

internal sealed class HorarioSilencioConfiguration : IEntityTypeConfiguration<HorarioSilencio>
{
    public void Configure(EntityTypeBuilder<HorarioSilencio> builder)
    {
        builder.ToTable("horarios_silencio", t => t.HasCheckConstraint("ck_horarios_silencio_horas", "desde <> hasta"));
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasIndex(s => s.UsuarioId).IsUnique();
    }
}

internal sealed class DispositivoUsuarioConfiguration : IEntityTypeConfiguration<DispositivoUsuario>
{
    public void Configure(EntityTypeBuilder<DispositivoUsuario> builder)
    {
        builder.ToTable("dispositivos_usuario", t =>
            t.HasCheckConstraint("ck_dispositivos_usuario_plataforma", "plataforma IN ('android','web','ios')"));
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.TokenFcm).HasMaxLength(DispositivoUsuario.MaxToken).IsRequired();
        builder.Property(d => d.Plataforma).ComoTexto(10);
        builder.Property(d => d.Descripcion).HasMaxLength(DispositivoUsuario.MaxDescripcion);
        builder.HasIndex(d => d.TokenFcm).IsUnique();
        builder.HasIndex(d => new { d.UsuarioId, d.Activo });
    }
}

internal sealed class NotificacionConfiguration : IEntityTypeConfiguration<Notificacion>
{
    public void Configure(EntityTypeBuilder<Notificacion> builder)
    {
        builder.ToTable("notificaciones");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.EventoCodigo).HasMaxLength(50);
        builder.Property(n => n.Titulo).HasMaxLength(Notificacion.MaxTitulo).IsRequired();
        builder.Property(n => n.Mensaje).HasMaxLength(Notificacion.MaxMensaje).IsRequired();
        builder.Property(n => n.EntidadTipo).HasMaxLength(30);
        builder.Property(n => n.Clave).HasMaxLength(Notificacion.MaxClave);
        builder.HasOne<EventoNotificacion>().WithMany().HasForeignKey(n => n.EventoCodigo).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(n => new { n.UsuarioId, n.Leida, n.CreadoEn }).IsDescending(false, false, true)
            .HasDatabaseName("ix_notificaciones_usuario");
        // Un aviso programado (con clave) llega una sola vez a cada usuario.
        builder.HasIndex(n => new { n.UsuarioId, n.EventoCodigo, n.Clave }).IsUnique().HasFilter("clave IS NOT NULL")
            .HasDatabaseName("ux_notificaciones_clave");
    }
}

internal sealed class EnvioNotificacionConfiguration : IEntityTypeConfiguration<EnvioNotificacion>
{
    public void Configure(EntityTypeBuilder<EnvioNotificacion> builder)
    {
        builder.ToTable("envios_notificacion", t =>
        {
            t.HasCheckConstraint("ck_envios_notificacion_canal", "canal IN ('push','whatsapp')");
            t.HasCheckConstraint("ck_envios_notificacion_estado", "estado IN ('pendiente','enviado','entregado','leido','fallido','omitido')");
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Canal).ComoTexto(10);
        builder.Property(e => e.Estado).ComoTexto(15);
        builder.Property(e => e.Destino).HasMaxLength(DispositivoUsuario.MaxToken).IsRequired();
        builder.Property(e => e.ProveedorMensajeId).HasMaxLength(200);
        builder.Property(e => e.Error).HasMaxLength(EnvioNotificacion.MaxError);
        builder.Property(e => e.CostoUsd).HasPrecision(10, 5);
        builder.Property(e => e.Intentos).HasColumnType("smallint");
        builder.HasOne<Notificacion>().WithMany().HasForeignKey(e => e.NotificacionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DispositivoUsuario>().WithMany().HasForeignKey(e => e.DispositivoId).OnDelete(DeleteBehavior.Restrict);
        // El despachador busca los pendientes que ya pueden salir.
        builder.HasIndex(e => new { e.Estado, e.ProgramadoPara }).HasDatabaseName("ix_envios_notificacion_cola");
        builder.HasIndex(e => new { e.TenantId, e.CreadoEn });
        builder.HasIndex(e => e.ProveedorMensajeId).HasFilter("proveedor_mensaje_id IS NOT NULL");
    }
}

internal sealed class UsoWhatsappMensualConfiguration : IEntityTypeConfiguration<UsoWhatsappMensual>
{
    public void Configure(EntityTypeBuilder<UsoWhatsappMensual> builder)
    {
        builder.ToTable("uso_whatsapp_mensual", t => t.HasCheckConstraint("ck_uso_whatsapp_mensual_periodo", "extract(day from periodo) = 1"));
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.CostoUsd).HasPrecision(12, 5);
        builder.HasIndex(u => new { u.TenantId, u.Periodo }).IsUnique();
    }
}

// ---------- Tablas de Plataforma, leídas aquí sin crearlas ni migrarlas ----------

internal sealed class UsuarioRefConfiguration : IEntityTypeConfiguration<UsuarioRef>
{
    public void Configure(EntityTypeBuilder<UsuarioRef> builder)
    {
        builder.ToTable("usuarios", t => t.ExcludeFromMigrations());
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Nombre).HasMaxLength(150);
        builder.Property(u => u.Telefono).HasMaxLength(20);
        builder.Property(u => u.Estado).HasMaxLength(20);
    }
}

internal sealed class UsuarioRolRefConfiguration : IEntityTypeConfiguration<UsuarioRolRef>
{
    public void Configure(EntityTypeBuilder<UsuarioRolRef> builder)
    {
        builder.ToTable("usuario_roles", t => t.ExcludeFromMigrations());
        builder.HasKey(ur => new { ur.UsuarioId, ur.RolId });
    }
}

internal sealed class RolRefConfiguration : IEntityTypeConfiguration<RolRef>
{
    public void Configure(EntityTypeBuilder<RolRef> builder)
    {
        builder.ToTable("roles", t => t.ExcludeFromMigrations());
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Codigo).HasMaxLength(50);
    }
}

internal sealed class EmpresaRefConfiguration : IEntityTypeConfiguration<EmpresaRef>
{
    public void Configure(EntityTypeBuilder<EmpresaRef> builder)
    {
        builder.ToTable("tenants", t => t.ExcludeFromMigrations());
        builder.HasKey(e => e.Id);
        builder.Property(e => e.NombreComercial).HasMaxLength(150);
        builder.Property(e => e.ZonaHoraria).HasMaxLength(50);
        builder.Property(e => e.Estado).HasMaxLength(20);
    }
}

internal sealed class PlanRefConfiguration : IEntityTypeConfiguration<PlanRef>
{
    public void Configure(EntityTypeBuilder<PlanRef> builder)
    {
        builder.ToTable("planes", t => t.ExcludeFromMigrations());
        builder.HasKey(p => p.Id);
    }
}
