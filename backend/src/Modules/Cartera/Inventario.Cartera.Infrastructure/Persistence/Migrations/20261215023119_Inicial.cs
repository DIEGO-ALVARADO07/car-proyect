using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Cartera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "creditos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    solicitud_credito_id = table.Column<Guid>(type: "uuid", nullable: true),
                    valor_total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    cuota_inicial = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    tipo_interes = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    tasa_interes_mensual_pct = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    tasa_efectiva_anual_pct = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    recargo_mora_tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recargo_mora_valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    recargo_mora_periodicidad = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    dias_gracia = table.Column<int>(type: "integer", nullable: false),
                    interes_total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    recargos_total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    saldo = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    numero_cuotas = table.Column<int>(type: "integer", nullable: false),
                    frecuencia = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    fecha_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_vencimiento_final = table.Column<DateOnly>(type: "date", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    responsable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    anulado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_creditos", x => x.id);
                    table.CheckConstraint("ck_creditos_cuota_inicial", "cuota_inicial >= 0 AND cuota_inicial < valor_total");
                    table.CheckConstraint("ck_creditos_estado", "estado IN ('al_dia','pagado','anulado','incobrable')");
                    table.CheckConstraint("ck_creditos_fechas", "fecha_vencimiento_final > fecha_inicio");
                    table.CheckConstraint("ck_creditos_frecuencia", "frecuencia IN ('unica','semanal','quincenal','mensual')");
                    table.CheckConstraint("ck_creditos_pagado", "estado <> 'pagado' OR saldo = 0");
                    table.CheckConstraint("ck_creditos_recargo_mora_periodicidad", "recargo_mora_periodicidad IN ('unico','mensual')");
                    table.CheckConstraint("ck_creditos_recargo_mora_tipo", "recargo_mora_tipo IN ('ninguno','valor_fijo','porcentaje_cuota')");
                    table.CheckConstraint("ck_creditos_saldo", "saldo >= 0 AND saldo <= valor_total - cuota_inicial + interes_total + recargos_total");
                    table.CheckConstraint("ck_creditos_tipo_interes", "tipo_interes IN ('ninguno','simple_sobre_saldo','fijo_sobre_total')");
                    table.ForeignKey(
                        name: "fk_creditos_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_creditos_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_creditos_usuarios_responsable_id",
                        column: x => x.responsable_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_creditos_ventas_venta_id",
                        column: x => x.venta_id,
                        principalTable: "ventas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "politicas_credito",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requiere_aprobacion_primer_credito = table.Column<bool>(type: "boolean", nullable: false),
                    bloquear_si_mora = table.Column<bool>(type: "boolean", nullable: false),
                    horas_validez_solicitud = table.Column<int>(type: "integer", nullable: false),
                    tipo_interes = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    tasa_interes_mensual_pct = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    recargo_mora_tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recargo_mora_valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    recargo_mora_periodicidad = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    dias_gracia = table.Column<int>(type: "integer", nullable: false),
                    recordatorio_whatsapp_activo = table.Column<bool>(type: "boolean", nullable: false),
                    dias_recordatorio_previo = table.Column<int>(type: "integer", nullable: false),
                    recordar_dia_vencimiento = table.Column<bool>(type: "boolean", nullable: false),
                    recordar_mora_cada_dias = table.Column<int>(type: "integer", nullable: false),
                    actualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_politicas_credito", x => x.tenant_id);
                    table.CheckConstraint("ck_politicas_credito_dias_gracia", "dias_gracia BETWEEN 0 AND 90");
                    table.CheckConstraint("ck_politicas_credito_horas_validez", "horas_validez_solicitud BETWEEN 1 AND 168");
                    table.CheckConstraint("ck_politicas_credito_recargo_mora_periodicidad", "recargo_mora_periodicidad IN ('unico','mensual')");
                    table.CheckConstraint("ck_politicas_credito_recargo_mora_tipo", "recargo_mora_tipo IN ('ninguno','valor_fijo','porcentaje_cuota')");
                    table.CheckConstraint("ck_politicas_credito_recargo_mora_valor", "recargo_mora_valor >= 0");
                    table.CheckConstraint("ck_politicas_credito_recordar_mora", "recordar_mora_cada_dias >= 7");
                    table.CheckConstraint("ck_politicas_credito_tasa", "tasa_interes_mensual_pct >= 0 AND (tipo_interes <> 'ninguno' OR tasa_interes_mensual_pct = 0)");
                    table.CheckConstraint("ck_politicas_credito_tipo_interes", "tipo_interes IN ('ninguno','simple_sobre_saldo','fijo_sobre_total')");
                    table.ForeignKey(
                        name: "fk_politicas_credito_usuarios_actualizado_por",
                        column: x => x.actualizado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "abonos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credito_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    metodo_pago = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    sesion_caja_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registrado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notas = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_abonos", x => x.id);
                    table.CheckConstraint("ck_abonos_estado", "estado IN ('registrado','anulado')");
                    table.CheckConstraint("ck_abonos_metodo_pago", "metodo_pago IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro')");
                    table.CheckConstraint("ck_abonos_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_abonos_creditos_credito_id",
                        column: x => x.credito_id,
                        principalTable: "creditos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_abonos_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_abonos_usuarios_registrado_por",
                        column: x => x.registrado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credito_cuotas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credito_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    fecha_vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    valor_capital = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    valor_interes = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    valor_recargos = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    valor_pagado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credito_cuotas", x => x.id);
                    table.CheckConstraint("ck_credito_cuotas_estado", "estado IN ('pendiente','parcial','pagada')");
                    table.CheckConstraint("ck_credito_cuotas_numero", "numero > 0");
                    table.CheckConstraint("ck_credito_cuotas_pagado", "valor_pagado <= valor_capital + valor_interes + valor_recargos");
                    table.CheckConstraint("ck_credito_cuotas_valores", "valor_capital >= 0 AND valor_interes >= 0 AND valor_recargos >= 0 AND valor_pagado >= 0");
                    table.ForeignKey(
                        name: "fk_credito_cuotas_creditos_credito_id",
                        column: x => x.credito_id,
                        principalTable: "creditos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gestiones_cobro",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credito_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    canal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resultado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    fecha_promesa_pago = table.Column<DateOnly>(type: "date", nullable: true),
                    valor_promesa = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    nota = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    automatica = table.Column<bool>(type: "boolean", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gestiones_cobro", x => x.id);
                    table.CheckConstraint("ck_gestiones_cobro_autor", "automatica OR usuario_id IS NOT NULL");
                    table.CheckConstraint("ck_gestiones_cobro_canal", "canal IN ('llamada','whatsapp','presencial_tienda','email','otro')");
                    table.CheckConstraint("ck_gestiones_cobro_promesa", "resultado <> 'promesa_pago' OR (fecha_promesa_pago IS NOT NULL AND valor_promesa > 0)");
                    table.CheckConstraint("ck_gestiones_cobro_resultado", "resultado IN ('contactado','no_contesta','promesa_pago','pago_realizado','rechaza','numero_errado')");
                    table.ForeignKey(
                        name: "fk_gestiones_cobro_creditos_credito_id",
                        column: x => x.credito_id,
                        principalTable: "creditos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gestiones_cobro_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_abonos_credito_id",
                table: "abonos",
                column: "credito_id");

            migrationBuilder.CreateIndex(
                name: "ix_abonos_registrado_por",
                table: "abonos",
                column: "registrado_por");

            migrationBuilder.CreateIndex(
                name: "ix_abonos_sesion_caja_id",
                table: "abonos",
                column: "sesion_caja_id");

            migrationBuilder.CreateIndex(
                name: "ix_abonos_sucursal_id",
                table: "abonos",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_abonos_tenant_id_sucursal_id_numero",
                table: "abonos",
                columns: new[] { "tenant_id", "sucursal_id", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_credito_cuotas_credito_id_numero",
                table: "credito_cuotas",
                columns: new[] { "credito_id", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_credito_cuotas_tenant_id_fecha_vencimiento",
                table: "credito_cuotas",
                columns: new[] { "tenant_id", "fecha_vencimiento" });

            migrationBuilder.CreateIndex(
                name: "ix_creditos_cliente_id",
                table: "creditos",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "ix_creditos_estado",
                table: "creditos",
                columns: new[] { "tenant_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_creditos_responsable_id",
                table: "creditos",
                column: "responsable_id");

            migrationBuilder.CreateIndex(
                name: "ix_creditos_solicitud_credito_id",
                table: "creditos",
                column: "solicitud_credito_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_creditos_sucursal_id",
                table: "creditos",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_creditos_tenant_id_cliente_id",
                table: "creditos",
                columns: new[] { "tenant_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "ix_creditos_venta_id",
                table: "creditos",
                column: "venta_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gestiones_cobro_credito_id_fecha",
                table: "gestiones_cobro",
                columns: new[] { "credito_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_gestiones_cobro_tenant_id_fecha_promesa_pago",
                table: "gestiones_cobro",
                columns: new[] { "tenant_id", "fecha_promesa_pago" });

            migrationBuilder.CreateIndex(
                name: "ix_gestiones_cobro_usuario_id",
                table: "gestiones_cobro",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_politicas_credito_actualizado_por",
                table: "politicas_credito",
                column: "actualizado_por");

            // --- Escrito a mano (requiere Plataforma, Caja y Ventas ya migrados) ---
            foreach (var tabla in new[] { "politicas_credito", "creditos", "credito_cuotas", "abonos", "gestiones_cobro" })
            {
                migrationBuilder.AddForeignKey(
                    name: $"fk_{tabla}_tenants_tenant_id", table: tabla, column: "tenant_id",
                    principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    """);
            }
            migrationBuilder.AddForeignKey(
                name: "fk_creditos_solicitudes_credito_solicitud_credito_id", table: "creditos", column: "solicitud_credito_id",
                principalTable: "solicitudes_credito", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "fk_abonos_sesiones_caja_sesion_caja_id", table: "abonos", column: "sesion_caja_id",
                principalTable: "sesiones_caja", principalColumn: "id", onDelete: ReferentialAction.Restrict);

            // La cartera es historia: los créditos se anulan o se pagan, no se borran. La bitácora de
            // cobro no se edita ni se borra.
            migrationBuilder.Sql("""
                REVOKE DELETE ON politicas_credito, creditos, credito_cuotas, abonos FROM inventario_app;
                REVOKE UPDATE, DELETE ON gestiones_cobro FROM inventario_app;
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_cartera FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "abonos");

            migrationBuilder.DropTable(
                name: "credito_cuotas");

            migrationBuilder.DropTable(
                name: "gestiones_cobro");

            migrationBuilder.DropTable(
                name: "politicas_credito");

            migrationBuilder.DropTable(
                name: "creditos");
        }
    }
}
