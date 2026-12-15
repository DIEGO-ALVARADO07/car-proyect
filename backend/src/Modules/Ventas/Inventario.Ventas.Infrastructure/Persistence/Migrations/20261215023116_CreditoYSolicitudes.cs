using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Ventas.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreditoYSolicitudes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "credito_habilitado_en",
                table: "clientes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "credito_habilitado_por",
                table: "clientes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "solicitudes_credito",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    solicitado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    carrito = table.Column<string>(type: "jsonb", nullable: false),
                    total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    cuota_inicial = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    numero_cuotas = table.Column<int>(type: "integer", nullable: false),
                    frecuencia = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    fecha_primer_vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    estado = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    resuelto_por = table.Column<Guid>(type: "uuid", nullable: true),
                    resuelto_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo_rechazo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_solicitudes_credito", x => x.id);
                    table.CheckConstraint("ck_solicitudes_credito_aprobada", "estado <> 'aprobada' OR venta_id IS NOT NULL");
                    table.CheckConstraint("ck_solicitudes_credito_estado", "estado IN ('pendiente','aprobada','rechazada','vencida','cancelada')");
                    table.CheckConstraint("ck_solicitudes_credito_frecuencia", "frecuencia IN ('unica','semanal','quincenal','mensual')");
                    table.CheckConstraint("ck_solicitudes_credito_rechazada", "estado <> 'rechazada' OR motivo_rechazo IS NOT NULL");
                    table.CheckConstraint("ck_solicitudes_credito_valores", "cuota_inicial >= 0 AND cuota_inicial < total");
                    table.ForeignKey(
                        name: "fk_solicitudes_credito_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_solicitudes_credito_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_solicitudes_credito_usuarios_resuelto_por",
                        column: x => x.resuelto_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_solicitudes_credito_usuarios_solicitado_por",
                        column: x => x.solicitado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_solicitudes_credito_ventas_venta_id",
                        column: x => x.venta_id,
                        principalTable: "ventas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_clientes_credito_habilitado_por",
                table: "clientes",
                column: "credito_habilitado_por");

            migrationBuilder.CreateIndex(
                name: "ix_solicitudes_credito_resuelto_por",
                table: "solicitudes_credito",
                column: "resuelto_por");

            migrationBuilder.CreateIndex(
                name: "ix_solicitudes_credito_solicitado_por",
                table: "solicitudes_credito",
                column: "solicitado_por");

            migrationBuilder.CreateIndex(
                name: "ix_solicitudes_credito_sucursal_id",
                table: "solicitudes_credito",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_solicitudes_credito_venta_id",
                table: "solicitudes_credito",
                column: "venta_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_solicitudes_pendientes",
                table: "solicitudes_credito",
                columns: new[] { "tenant_id", "estado", "creado_en" });

            migrationBuilder.CreateIndex(
                name: "ux_solicitudes_credito_pendiente_por_cliente",
                table: "solicitudes_credito",
                column: "cliente_id",
                unique: true,
                filter: "estado = 'pendiente'");

            migrationBuilder.AddForeignKey(
                name: "fk_clientes_usuarios_credito_habilitado_por",
                table: "clientes",
                column: "credito_habilitado_por",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // --- Escrito a mano ---
            migrationBuilder.AddForeignKey(
                name: "fk_solicitudes_credito_tenants_tenant_id", table: "solicitudes_credito", column: "tenant_id",
                principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            foreach (var tabla in new[] { "solicitudes_credito" })
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    """);
            }

            // La solicitud no se borra: queda como historia de la decisión del Dueño.
            migrationBuilder.Sql("REVOKE DELETE ON solicitudes_credito FROM inventario_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_clientes_usuarios_credito_habilitado_por",
                table: "clientes");

            migrationBuilder.DropTable(
                name: "solicitudes_credito");

            migrationBuilder.DropIndex(
                name: "ix_clientes_credito_habilitado_por",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "credito_habilitado_en",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "credito_habilitado_por",
                table: "clientes");
        }
    }
}
