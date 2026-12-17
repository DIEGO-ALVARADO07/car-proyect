using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Cartera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecordatoriosCobro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recordatorios_cobro",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credito_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cuota_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    mensaje = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    estado = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    motivo_omision = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    proveedor_mensaje_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    costo_usd = table.Column<decimal>(type: "numeric(10,5)", precision: 10, scale: 5, nullable: true),
                    enviado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    gestion_cobro_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recordatorios_cobro", x => x.id);
                    table.CheckConstraint("ck_recordatorios_cobro_estado", "estado IN ('programado','enviado','entregado','leido','fallido','omitido')");
                    table.CheckConstraint("ck_recordatorios_cobro_motivo", "motivo_omision IN ('sin_autorizacion','fuera_horario','festivo','ya_contactado_semana','tope_whatsapp','credito_pagado','sin_configurar')");
                    table.CheckConstraint("ck_recordatorios_cobro_tipo", "tipo IN ('preventivo','dia_vencimiento','mora')");
                    table.ForeignKey(
                        name: "fk_recordatorios_cobro_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recordatorios_cobro_credito_cuotas_cuota_id",
                        column: x => x.cuota_id,
                        principalTable: "credito_cuotas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recordatorios_cobro_creditos_credito_id",
                        column: x => x.credito_id,
                        principalTable: "creditos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recordatorios_cobro_gestiones_cobro_gestion_cobro_id",
                        column: x => x.gestion_cobro_id,
                        principalTable: "gestiones_cobro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_recordatorios_cobro_cliente_id",
                table: "recordatorios_cobro",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "ix_recordatorios_cobro_credito_id_tipo_fecha",
                table: "recordatorios_cobro",
                columns: new[] { "credito_id", "tipo", "fecha" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_recordatorios_cobro_cuota_id",
                table: "recordatorios_cobro",
                column: "cuota_id");

            migrationBuilder.CreateIndex(
                name: "ix_recordatorios_cobro_gestion_cobro_id",
                table: "recordatorios_cobro",
                column: "gestion_cobro_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_recordatorios_cobro_proveedor_mensaje_id",
                table: "recordatorios_cobro",
                column: "proveedor_mensaje_id",
                filter: "proveedor_mensaje_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_recordatorios_cobro_tenant_id_fecha",
                table: "recordatorios_cobro",
                columns: new[] { "tenant_id", "fecha" });

            // Aislamiento por empresa (igual que las demás tablas del módulo). El recordatorio es
            // historia del cobro: la aplicación no lo borra.
            migrationBuilder.AddForeignKey(
                name: "fk_recordatorios_cobro_tenants_tenant_id", table: "recordatorios_cobro", column: "tenant_id",
                principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                ALTER TABLE recordatorios_cobro ENABLE ROW LEVEL SECURITY;
                CREATE POLICY p_tenant ON recordatorios_cobro
                    USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                    WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                REVOKE DELETE ON recordatorios_cobro FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recordatorios_cobro");
        }
    }
}
