using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Existencias.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConteosFisicos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "conteos_inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    alcance = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    filtro = table.Column<string>(type: "jsonb", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    creado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    asignado_a = table.Column<Guid>(type: "uuid", nullable: true),
                    aprobado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    aprobado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conteos_inventario", x => x.id);
                    table.CheckConstraint("ck_conteos_inventario_alcance", "alcance IN ('total','categoria','ubicacion','seleccion')");
                    table.CheckConstraint("ck_conteos_inventario_estado", "estado IN ('abierto','en_revision','aprobado','cancelado')");
                    table.ForeignKey(
                        name: "fk_conteos_inventario_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conteos_inventario_usuarios_aprobado_por",
                        column: x => x.aprobado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conteos_inventario_usuarios_asignado_a",
                        column: x => x.asignado_a,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conteos_inventario_usuarios_creado_por",
                        column: x => x.creado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "conteo_detalles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conteo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad_sistema = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    cantidad_contada = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    contado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    contado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    movimiento_ajuste_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conteo_detalles", x => x.id);
                    table.ForeignKey(
                        name: "fk_conteo_detalles_conteos_inventario_conteo_id",
                        column: x => x.conteo_id,
                        principalTable: "conteos_inventario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_conteo_detalles_movimientos_movimiento_ajuste_id",
                        column: x => x.movimiento_ajuste_id,
                        principalTable: "movimientos_inventario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conteo_detalles_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conteo_detalles_usuarios_contado_por",
                        column: x => x.contado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_conteo_detalles_contado_por",
                table: "conteo_detalles",
                column: "contado_por");

            migrationBuilder.CreateIndex(
                name: "ix_conteo_detalles_conteo_id_producto_id",
                table: "conteo_detalles",
                columns: new[] { "conteo_id", "producto_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_conteo_detalles_movimiento_ajuste_id",
                table: "conteo_detalles",
                column: "movimiento_ajuste_id");

            migrationBuilder.CreateIndex(
                name: "ix_conteo_detalles_producto_id",
                table: "conteo_detalles",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_conteos_inventario_aprobado_por",
                table: "conteos_inventario",
                column: "aprobado_por");

            migrationBuilder.CreateIndex(
                name: "ix_conteos_inventario_asignado_a",
                table: "conteos_inventario",
                column: "asignado_a");

            migrationBuilder.CreateIndex(
                name: "ix_conteos_inventario_creado_por",
                table: "conteos_inventario",
                column: "creado_por");

            migrationBuilder.CreateIndex(
                name: "ix_conteos_inventario_sucursal_id",
                table: "conteos_inventario",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_conteos_inventario_tenant_id_estado",
                table: "conteos_inventario",
                columns: new[] { "tenant_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_conteos_inventario_tenant_id_numero",
                table: "conteos_inventario",
                columns: new[] { "tenant_id", "numero" },
                unique: true);

            // Aislamiento por empresa. Un conteo se cancela, no se borra.
            foreach (var tabla in new[] { "conteos_inventario", "conteo_detalles" })
            {
                migrationBuilder.AddForeignKey(
                    name: $"fk_{tabla}_tenants_tenant_id", table: tabla, column: "tenant_id",
                    principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    REVOKE DELETE ON {tabla} FROM inventario_app;
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "conteo_detalles");

            migrationBuilder.DropTable(
                name: "conteos_inventario");
        }
    }
}
