using Inventario.Cartera.Domain;
using Inventario.SharedKernel.Domain;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Cartera.Infrastructure.Persistence;

// Las llaves foráneas a tenants, sesiones_caja y solicitudes_credito, la RLS y los permisos (la
// cartera no se borra) se crean a mano en la migración Inicial.

internal sealed class PoliticaCreditoConfiguration : IEntityTypeConfiguration<PoliticaCredito>
{
    public void Configure(EntityTypeBuilder<PoliticaCredito> builder)
    {
        builder.ToTable("politicas_credito", t =>
        {
            t.HasCheckConstraint("ck_politicas_credito_tipo_interes", "tipo_interes IN ('ninguno','simple_sobre_saldo','fijo_sobre_total')");
            t.HasCheckConstraint("ck_politicas_credito_tasa", "tasa_interes_mensual_pct >= 0 AND (tipo_interes <> 'ninguno' OR tasa_interes_mensual_pct = 0)");
            t.HasCheckConstraint("ck_politicas_credito_recargo_mora_tipo", "recargo_mora_tipo IN ('ninguno','valor_fijo','porcentaje_cuota')");
            t.HasCheckConstraint("ck_politicas_credito_recargo_mora_valor", "recargo_mora_valor >= 0");
            t.HasCheckConstraint("ck_politicas_credito_recargo_mora_periodicidad", "recargo_mora_periodicidad IN ('unico','mensual')");
            t.HasCheckConstraint("ck_politicas_credito_horas_validez", "horas_validez_solicitud BETWEEN 1 AND 168");
            t.HasCheckConstraint("ck_politicas_credito_dias_gracia", "dias_gracia BETWEEN 0 AND 90");
            t.HasCheckConstraint("ck_politicas_credito_recordar_mora", "recordar_mora_cada_dias >= 7");
        });
        builder.HasKey(p => p.TenantId);
        builder.Property(p => p.TenantId).ValueGeneratedNever();
        builder.Property(p => p.TipoInteres).ComoTexto(25);
        builder.Property(p => p.TasaInteresMensualPct).HasPrecision(6, 3);
        builder.Property(p => p.RecargoMoraTipo).ComoTexto(20);
        builder.Property(p => p.RecargoMoraValor).HasPrecision(14, 2);
        builder.Property(p => p.RecargoMoraPeriodicidad).ComoTexto(10);
        builder.Ignore(p => p.TasaEfectivaAnualPct);
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(p => p.ActualizadoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_politicas_credito_usuarios_actualizado_por");
    }
}

internal sealed class CreditoConfiguration : IEntityTypeConfiguration<Credito>
{
    public void Configure(EntityTypeBuilder<Credito> builder)
    {
        builder.ToTable("creditos", t =>
        {
            t.HasCheckConstraint("ck_creditos_tipo_interes", "tipo_interes IN ('ninguno','simple_sobre_saldo','fijo_sobre_total')");
            t.HasCheckConstraint("ck_creditos_recargo_mora_tipo", "recargo_mora_tipo IN ('ninguno','valor_fijo','porcentaje_cuota')");
            t.HasCheckConstraint("ck_creditos_recargo_mora_periodicidad", "recargo_mora_periodicidad IN ('unico','mensual')");
            t.HasCheckConstraint("ck_creditos_frecuencia", "frecuencia IN ('unica','semanal','quincenal','mensual')");
            t.HasCheckConstraint("ck_creditos_estado", "estado IN ('al_dia','pagado','anulado','incobrable')");
            t.HasCheckConstraint("ck_creditos_cuota_inicial", "cuota_inicial >= 0 AND cuota_inicial < valor_total");
            t.HasCheckConstraint("ck_creditos_saldo", "saldo >= 0 AND saldo <= valor_total - cuota_inicial + interes_total + recargos_total");
            t.HasCheckConstraint("ck_creditos_pagado", "estado <> 'pagado' OR saldo = 0");
            t.HasCheckConstraint("ck_creditos_fechas", "fecha_vencimiento_final > fecha_inicio");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.ValorTotal).HasPrecision(14, 2);
        builder.Property(c => c.CuotaInicial).HasPrecision(14, 2);
        builder.Property(c => c.TipoInteres).ComoTexto(25);
        builder.Property(c => c.TasaInteresMensualPct).HasPrecision(6, 3);
        builder.Property(c => c.TasaEfectivaAnualPct).HasPrecision(6, 3);
        builder.Property(c => c.RecargoMoraTipo).ComoTexto(20);
        builder.Property(c => c.RecargoMoraValor).HasPrecision(14, 2);
        builder.Property(c => c.RecargoMoraPeriodicidad).ComoTexto(10);
        builder.Property(c => c.InteresTotal).HasPrecision(14, 2);
        builder.Property(c => c.RecargosTotal).HasPrecision(14, 2);
        builder.Property(c => c.Saldo).HasPrecision(14, 2);
        builder.Property(c => c.Frecuencia).ComoTexto(15);
        builder.Property(c => c.Estado).ComoTexto(20);
        builder.Ignore(c => c.CapitalFinanciado);
        builder.Ignore(c => c.EstaActivo);

        builder.HasMany(c => c.Cuotas).WithOne().HasForeignKey(k => k.CreditoId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(c => c.Cuotas).HasField("_cuotas").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<VentaRef>().WithMany().HasForeignKey(c => c.VentaId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_creditos_ventas_venta_id");
        builder.HasOne<ClienteRef>().WithMany().HasForeignKey(c => c.ClienteId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_creditos_clientes_cliente_id");
        builder.HasOne<SucursalRef>().WithMany().HasForeignKey(c => c.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_creditos_sucursales_sucursal_id");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(c => c.ResponsableId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_creditos_usuarios_responsable_id");

        // Uno a uno con la venta y con la solicitud aprobada.
        builder.HasIndex(c => c.VentaId).IsUnique();
        builder.HasIndex(c => c.SolicitudCreditoId).IsUnique();
        builder.HasIndex(c => new { c.TenantId, c.Estado }).HasDatabaseName("ix_creditos_estado");
        builder.HasIndex(c => new { c.TenantId, c.ClienteId });
        builder.HasIndex(c => c.ResponsableId);
    }
}

internal sealed class CuotaCreditoConfiguration : IEntityTypeConfiguration<CuotaCredito>
{
    public void Configure(EntityTypeBuilder<CuotaCredito> builder)
    {
        builder.ToTable("credito_cuotas", t =>
        {
            // "vencida" no se guarda: se calcula con la fecha de hoy.
            t.HasCheckConstraint("ck_credito_cuotas_estado", "estado IN ('pendiente','parcial','pagada')");
            t.HasCheckConstraint("ck_credito_cuotas_valores",
                "valor_capital >= 0 AND valor_interes >= 0 AND valor_recargos >= 0 AND valor_pagado >= 0");
            t.HasCheckConstraint("ck_credito_cuotas_pagado", "valor_pagado <= valor_capital + valor_interes + valor_recargos");
            t.HasCheckConstraint("ck_credito_cuotas_numero", "numero > 0");
        });
        builder.HasKey(k => k.Id);
        builder.Property(k => k.Id).ValueGeneratedNever();
        builder.Property(k => k.ValorCapital).HasPrecision(14, 2);
        builder.Property(k => k.ValorInteres).HasPrecision(14, 2);
        builder.Property(k => k.ValorRecargos).HasPrecision(14, 2);
        builder.Property(k => k.ValorPagado).HasPrecision(14, 2);
        builder.Property(k => k.Estado).ComoTexto(20);
        builder.Ignore(k => k.Valor);
        builder.Ignore(k => k.Pendiente);
        builder.HasIndex(k => new { k.CreditoId, k.Numero }).IsUnique();
        builder.HasIndex(k => new { k.TenantId, k.FechaVencimiento });
    }
}

internal sealed class AbonoConfiguration : IEntityTypeConfiguration<Abono>
{
    public void Configure(EntityTypeBuilder<Abono> builder)
    {
        builder.ToTable("abonos", t =>
        {
            t.HasCheckConstraint("ck_abonos_valor", "valor > 0");
            t.HasCheckConstraint("ck_abonos_metodo_pago", $"metodo_pago IN {MetodosPago.Check}");
            t.HasCheckConstraint("ck_abonos_estado", "estado IN ('registrado','anulado')");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Numero).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Valor).HasPrecision(14, 2);
        builder.Property(a => a.SaldoDespues).HasPrecision(14, 2);
        builder.Property(a => a.MetodoPago).ComoTexto(20);
        builder.Property(a => a.Referencia).HasMaxLength(Abono.MaxReferencia);
        builder.Property(a => a.Estado).ComoTexto(20);
        builder.Property(a => a.Notas).HasMaxLength(Abono.MaxNotas);

        builder.HasOne<Credito>().WithMany().HasForeignKey(a => a.CreditoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SucursalRef>().WithMany().HasForeignKey(a => a.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_abonos_sucursales_sucursal_id");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(a => a.RegistradoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_abonos_usuarios_registrado_por");

        // RN-17: el número es consecutivo por empresa y sucursal.
        builder.HasIndex(a => new { a.TenantId, a.SucursalId, a.Numero }).IsUnique();
        builder.HasIndex(a => new { a.TenantId, a.Fecha });
        builder.HasIndex(a => a.CreditoId);
        builder.HasIndex(a => a.SesionCajaId);
    }
}

internal sealed class GestionCobroConfiguration : IEntityTypeConfiguration<GestionCobro>
{
    public void Configure(EntityTypeBuilder<GestionCobro> builder)
    {
        builder.ToTable("gestiones_cobro", t =>
        {
            t.HasCheckConstraint("ck_gestiones_cobro_canal", "canal IN ('llamada','whatsapp','presencial_tienda','email','otro')");
            t.HasCheckConstraint("ck_gestiones_cobro_resultado",
                "resultado IN ('contactado','no_contesta','promesa_pago','pago_realizado','rechaza','numero_errado')");
            t.HasCheckConstraint("ck_gestiones_cobro_promesa",
                "resultado <> 'promesa_pago' OR (fecha_promesa_pago IS NOT NULL AND valor_promesa > 0)");
            t.HasCheckConstraint("ck_gestiones_cobro_autor", "automatica OR usuario_id IS NOT NULL");
        });
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.Canal).ComoTexto(20);
        builder.Property(g => g.Resultado).ComoTexto(30);
        builder.Property(g => g.ValorPromesa).HasPrecision(14, 2);
        builder.Property(g => g.Nota).HasMaxLength(GestionCobro.MaxNota);

        builder.HasOne<Credito>().WithMany().HasForeignKey(g => g.CreditoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(g => g.UsuarioId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_gestiones_cobro_usuarios_usuario_id");
        builder.HasIndex(g => new { g.CreditoId, g.Fecha });
        builder.HasIndex(g => new { g.TenantId, g.FechaPromesaPago });
    }
}

internal sealed class CargoCreditoConfiguration : IEntityTypeConfiguration<CargoCredito>
{
    public void Configure(EntityTypeBuilder<CargoCredito> builder)
    {
        builder.ToTable("cargos_credito", t =>
        {
            t.HasCheckConstraint("ck_cargos_credito_tipo", "tipo IN ('recargo_mora','interes_mora','otro')");
            t.HasCheckConstraint("ck_cargos_credito_estado", "estado IN ('aplicado','condonado')");
            t.HasCheckConstraint("ck_cargos_credito_valor", "valor > 0");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Tipo).ComoTexto(20);
        builder.Property(c => c.Estado).ComoTexto(15);
        builder.Property(c => c.Valor).HasPrecision(14, 2);
        builder.Property(c => c.Motivo).HasMaxLength(CargoCredito.MaxMotivo);

        builder.HasOne<Credito>().WithMany().HasForeignKey(c => c.CreditoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CuotaCredito>().WithMany().HasForeignKey(c => c.CuotaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_cargos_credito_usuarios_usuario_id");
        builder.HasOne<UsuarioRef>().WithMany().HasForeignKey(c => c.CondonadoPor).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_cargos_credito_usuarios_condonado_por");
        // La tarea corre varias veces al día: un recargo por cuota y fecha.
        builder.HasIndex(c => new { c.CuotaId, c.Tipo, c.Fecha }).IsUnique().HasFilter("cuota_id IS NOT NULL");
        builder.HasIndex(c => c.CreditoId);
    }
}

internal sealed class RecordatorioCobroConfiguration : IEntityTypeConfiguration<RecordatorioCobro>
{
    public void Configure(EntityTypeBuilder<RecordatorioCobro> builder)
    {
        builder.ToTable("recordatorios_cobro", t =>
        {
            t.HasCheckConstraint("ck_recordatorios_cobro_tipo", "tipo IN ('preventivo','dia_vencimiento','mora')");
            t.HasCheckConstraint("ck_recordatorios_cobro_estado",
                "estado IN ('programado','enviado','entregado','leido','fallido','omitido')");
            t.HasCheckConstraint("ck_recordatorios_cobro_motivo",
                "motivo_omision IN ('sin_autorizacion','fuera_horario','festivo','ya_contactado_semana','tope_whatsapp','credito_pagado','sin_configurar')");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Tipo).ComoTexto(20);
        builder.Property(r => r.Estado).ComoTexto(15);
        builder.Property(r => r.MotivoOmision).ComoTexto(30);
        builder.Property(r => r.Destino).HasMaxLength(20);
        builder.Property(r => r.Mensaje).HasMaxLength(RecordatorioCobro.MaxMensaje);
        builder.Property(r => r.Error).HasMaxLength(RecordatorioCobro.MaxError);
        builder.Property(r => r.ProveedorMensajeId).HasMaxLength(200);
        builder.Property(r => r.CostoUsd).HasPrecision(10, 5);

        builder.HasOne<Credito>().WithMany().HasForeignKey(r => r.CreditoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CuotaCredito>().WithMany().HasForeignKey(r => r.CuotaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClienteRef>().WithMany().HasForeignKey(r => r.ClienteId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_recordatorios_cobro_clientes_cliente_id");
        builder.HasOne<GestionCobro>().WithOne().HasForeignKey<RecordatorioCobro>(r => r.GestionCobroId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.CreditoId, r.Tipo, r.Fecha }).IsUnique();
        builder.HasIndex(r => new { r.TenantId, r.Fecha });
        builder.HasIndex(r => r.ProveedorMensajeId).HasFilter("proveedor_mensaje_id IS NOT NULL");
    }
}

// ---------- Tablas de otros módulos, leídas aquí sin crearlas ni migrarlas ----------

internal sealed class ClienteRefConfiguration : IEntityTypeConfiguration<ClienteRef>
{
    public void Configure(EntityTypeBuilder<ClienteRef> builder)
    {
        builder.ToTable("clientes", t => t.ExcludeFromMigrations());
        builder.HasKey(c => c.Id);
        builder.Property(c => c.TipoDocumento).HasMaxLength(5);
        builder.Property(c => c.NumeroDocumento).HasMaxLength(20);
        builder.Property(c => c.Nombre).HasMaxLength(150);
        builder.Property(c => c.Telefono).HasMaxLength(20);
        builder.Property(c => c.Whatsapp).HasMaxLength(20);
        builder.Property(c => c.CupoCredito).HasPrecision(14, 2);
    }
}

internal sealed class VentaRefConfiguration : IEntityTypeConfiguration<VentaRef>
{
    public void Configure(EntityTypeBuilder<VentaRef> builder)
    {
        builder.ToTable("ventas", t => t.ExcludeFromMigrations());
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Numero).HasMaxLength(20);
    }
}

internal sealed class UsuarioRefConfiguration : IEntityTypeConfiguration<UsuarioRef>
{
    public void Configure(EntityTypeBuilder<UsuarioRef> builder)
    {
        builder.ToTable("usuarios", t => t.ExcludeFromMigrations());
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Nombre).HasMaxLength(120);
    }
}

internal sealed class SucursalRefConfiguration : IEntityTypeConfiguration<SucursalRef>
{
    public void Configure(EntityTypeBuilder<SucursalRef> builder)
    {
        builder.ToTable("sucursales", t => t.ExcludeFromMigrations());
        builder.HasKey(s => s.Id);
    }
}

internal sealed class EmpresaRefConfiguration : IEntityTypeConfiguration<EmpresaRef>
{
    public void Configure(EntityTypeBuilder<EmpresaRef> builder)
    {
        builder.ToTable("tenants", t => t.ExcludeFromMigrations());
        builder.HasKey(e => e.Id);
        builder.Property(e => e.NombreComercial).HasMaxLength(150);
        builder.Property(e => e.Nit).HasMaxLength(20);
        builder.Property(e => e.ZonaHoraria).HasMaxLength(50);
    }
}

internal sealed class FestivoRefConfiguration : IEntityTypeConfiguration<FestivoRef>
{
    public void Configure(EntityTypeBuilder<FestivoRef> builder)
    {
        builder.ToTable("festivos", t => t.ExcludeFromMigrations());
        builder.HasKey(f => new { f.Fecha, f.Pais });
        builder.Property(f => f.Pais).HasMaxLength(2).IsFixedLength();
    }
}

internal sealed class TasaUsuraRefConfiguration : IEntityTypeConfiguration<TasaUsuraRef>
{
    public void Configure(EntityTypeBuilder<TasaUsuraRef> builder)
    {
        builder.ToTable("tasas_usura", t => t.ExcludeFromMigrations());
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Modalidad).HasMaxLength(40);
        builder.Property(t => t.TasaEfectivaAnualPct).HasPrecision(6, 3);
    }
}
