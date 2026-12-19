using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Catalogo.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// RF-PRV-03/05, RN-25: proveedores de cada producto (principal y alternos, con costo y referencia)
    /// y marcas que maneja cada proveedor. Requiere las migraciones de Proveedores.
    /// </summary>
    public partial class ProveedoresDeProductos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "producto_proveedores",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    referencia_proveedor = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    costo = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    es_principal = table.Column<bool>(type: "boolean", nullable: false),
                    tiempo_entrega_dias = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_producto_proveedores", x => x.id);
                    table.CheckConstraint("ck_producto_proveedores_costo", "costo IS NULL OR costo >= 0");
                    table.CheckConstraint("ck_producto_proveedores_entrega", "tiempo_entrega_dias IS NULL OR tiempo_entrega_dias BETWEEN 0 AND 365");
                    table.ForeignKey(
                        name: "fk_producto_proveedores_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_producto_proveedores_proveedor_ref_proveedor_id",
                        column: x => x.proveedor_id,
                        principalTable: "proveedores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proveedor_marcas",
                columns: table => new
                {
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marca_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_proveedor_marcas", x => new { x.proveedor_id, x.marca_id });
                    table.ForeignKey(
                        name: "fk_proveedor_marcas_marcas_marca_id",
                        column: x => x.marca_id,
                        principalTable: "marcas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proveedor_marcas_proveedor_ref_proveedor_id",
                        column: x => x.proveedor_id,
                        principalTable: "proveedores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_producto_proveedores_producto_id_proveedor_id",
                table: "producto_proveedores",
                columns: new[] { "producto_id", "proveedor_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_producto_proveedores_proveedor_id",
                table: "producto_proveedores",
                column: "proveedor_id");

            migrationBuilder.CreateIndex(
                name: "ix_producto_proveedores_tenant_id_proveedor_id",
                table: "producto_proveedores",
                columns: new[] { "tenant_id", "proveedor_id" });

            migrationBuilder.CreateIndex(
                name: "ix_proveedor_marcas_marca_id",
                table: "proveedor_marcas",
                column: "marca_id");

            migrationBuilder.CreateIndex(
                name: "ix_proveedor_marcas_tenant_id_marca_id",
                table: "proveedor_marcas",
                columns: new[] { "tenant_id", "marca_id" });

            // --- Escrito a mano (requiere Plataforma y Proveedores ya migrados) ---

            foreach (var tabla in new[] { "producto_proveedores", "proveedor_marcas" })
            {
                migrationBuilder.AddForeignKey(
                    name: $"fk_{tabla}_tenants_tenant_id", table: tabla, column: "tenant_id",
                    principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            }

            // Un solo proveedor principal por producto. Diferible: al cambiar de principal se
            // desmarca el anterior y se marca el nuevo en la misma transacción.
            migrationBuilder.Sql("""
                ALTER TABLE producto_proveedores ADD CONSTRAINT ex_producto_proveedores_un_principal
                    EXCLUDE USING btree (producto_id WITH =) WHERE (es_principal)
                    DEFERRABLE INITIALLY DEFERRED;
                """);

            foreach (var tabla in new[] { "producto_proveedores", "proveedor_marcas" })
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "producto_proveedores");

            migrationBuilder.DropTable(
                name: "proveedor_marcas");
        }
    }
}
