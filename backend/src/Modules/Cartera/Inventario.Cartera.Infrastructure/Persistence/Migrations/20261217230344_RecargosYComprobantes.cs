using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Cartera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecargosYComprobantes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "saldo_despues",
                table: "abonos",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cargos_credito",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credito_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cuota_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    automatico = table.Column<bool>(type: "boolean", nullable: false),
                    estado = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    condonado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    condonado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cargos_credito", x => x.id);
                    table.CheckConstraint("ck_cargos_credito_estado", "estado IN ('aplicado','condonado')");
                    table.CheckConstraint("ck_cargos_credito_tipo", "tipo IN ('recargo_mora','interes_mora','otro')");
                    table.CheckConstraint("ck_cargos_credito_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_cargos_credito_creditos_credito_id",
                        column: x => x.credito_id,
                        principalTable: "creditos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cargos_credito_cuota_credito_cuota_id",
                        column: x => x.cuota_id,
                        principalTable: "credito_cuotas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cargos_credito_usuarios_condonado_por",
                        column: x => x.condonado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cargos_credito_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cargos_credito_condonado_por",
                table: "cargos_credito",
                column: "condonado_por");

            migrationBuilder.CreateIndex(
                name: "ix_cargos_credito_credito_id",
                table: "cargos_credito",
                column: "credito_id");

            migrationBuilder.CreateIndex(
                name: "ix_cargos_credito_cuota_id_tipo_fecha",
                table: "cargos_credito",
                columns: new[] { "cuota_id", "tipo", "fecha" },
                unique: true,
                filter: "cuota_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_cargos_credito_usuario_id",
                table: "cargos_credito",
                column: "usuario_id");

            // Aislamiento por empresa. Los cargos son historia del crédito: se condonan, no se borran.
            migrationBuilder.AddForeignKey(
                name: "fk_cargos_credito_tenants_tenant_id", table: "cargos_credito", column: "tenant_id",
                principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                ALTER TABLE cargos_credito ENABLE ROW LEVEL SECURITY;
                CREATE POLICY p_tenant ON cargos_credito
                    USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                    WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                REVOKE DELETE ON cargos_credito FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cargos_credito");

            migrationBuilder.DropColumn(
                name: "saldo_despues",
                table: "abonos");
        }
    }
}
