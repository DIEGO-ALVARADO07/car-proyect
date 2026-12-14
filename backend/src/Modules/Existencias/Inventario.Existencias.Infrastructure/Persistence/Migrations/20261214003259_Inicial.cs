using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Existencias.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "existencias",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_existencias", x => x.id);
                    table.ForeignKey(
                        name: "fk_existencias_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_existencias_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movimientos_inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    costo_unitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    saldo_resultante = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    documento_tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    documento_id = table.Column<Guid>(type: "uuid", nullable: true),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_movimientos_inventario", x => x.id);
                    table.CheckConstraint("ck_movimientos_inventario_cantidad", "cantidad <> 0");
                    table.CheckConstraint("ck_movimientos_inventario_tipo", "tipo IN ('carga_inicial','venta','anulacion_venta','devolucion','compra','ajuste_conteo','ajuste_manual','traslado_salida','traslado_entrada')");
                    table.ForeignKey(
                        name: "fk_movimientos_inventario_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_movimientos_inventario_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_existencias_producto_id_sucursal_id",
                table: "existencias",
                columns: new[] { "producto_id", "sucursal_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_existencias_sucursal_id",
                table: "existencias",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_existencias_tenant_id_sucursal_id",
                table: "existencias",
                columns: new[] { "tenant_id", "sucursal_id" });

            migrationBuilder.CreateIndex(
                name: "ix_kardex_producto",
                table: "movimientos_inventario",
                columns: new[] { "tenant_id", "producto_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_inventario_documento_tipo_documento_id",
                table: "movimientos_inventario",
                columns: new[] { "documento_tipo", "documento_id" });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_inventario_producto_id",
                table: "movimientos_inventario",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_inventario_sucursal_id",
                table: "movimientos_inventario",
                column: "sucursal_id");

            // --- Escrito a mano (requiere Plataforma y Catálogo ya migrados) ---

            foreach (var tabla in new[] { "existencias", "movimientos_inventario" })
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
                name: "fk_movimientos_inventario_usuarios_usuario_id", table: "movimientos_inventario",
                column: "usuario_id", principalTable: "usuarios", principalColumn: "id", onDelete: ReferentialAction.Restrict);

            // RN-04: el kardex no se edita ni se borra (se corrige con otro movimiento). La existencia
            // se actualiza, pero no se borra. El historial de migraciones solo lo toca el administrador.
            migrationBuilder.Sql("""
                REVOKE UPDATE, DELETE ON movimientos_inventario FROM inventario_app;
                REVOKE DELETE ON existencias FROM inventario_app;
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_inventario FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "existencias");

            migrationBuilder.DropTable(
                name: "movimientos_inventario");
        }
    }
}
