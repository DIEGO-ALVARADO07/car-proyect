using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Ventas.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Devoluciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "devoluciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    costo_devuelto = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    reintegra_stock = table.Column<bool>(type: "boolean", nullable: false),
                    aplicado_credito = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    reembolsado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    metodo_reembolso = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    sesion_caja_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_devoluciones", x => x.id);
                    table.CheckConstraint("ck_devoluciones_metodo_reembolso", "metodo_reembolso IS NULL OR metodo_reembolso IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro')");
                    table.CheckConstraint("ck_devoluciones_valores", "total > 0 AND aplicado_credito >= 0 AND reembolsado >= 0 AND costo_devuelto >= 0");
                    table.ForeignKey(
                        name: "fk_devoluciones_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_devoluciones_ventas_venta_id",
                        column: x => x.venta_id,
                        principalTable: "ventas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "devolucion_detalles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    devolucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    venta_detalle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    costo_unitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_devolucion_detalles", x => x.id);
                    table.CheckConstraint("ck_devolucion_detalles_cantidad", "cantidad > 0");
                    table.ForeignKey(
                        name: "fk_devolucion_detalles_devoluciones_devolucion_id",
                        column: x => x.devolucion_id,
                        principalTable: "devoluciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_devolucion_detalles_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_devolucion_detalles_venta_detalle_venta_detalle_id",
                        column: x => x.venta_detalle_id,
                        principalTable: "venta_detalles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_detalles_devolucion_id",
                table: "devolucion_detalles",
                column: "devolucion_id");

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_detalles_producto_id",
                table: "devolucion_detalles",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_detalles_venta_detalle_id",
                table: "devolucion_detalles",
                column: "venta_detalle_id");

            migrationBuilder.CreateIndex(
                name: "ix_devoluciones_tenant_id_fecha",
                table: "devoluciones",
                columns: new[] { "tenant_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_devoluciones_tenant_id_numero",
                table: "devoluciones",
                columns: new[] { "tenant_id", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_devoluciones_usuario_id",
                table: "devoluciones",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_devoluciones_venta_id",
                table: "devoluciones",
                column: "venta_id");

            // Aislamiento por empresa. Una devolución es un documento: no se edita ni se borra.
            foreach (var tabla in new[] { "devoluciones", "devolucion_detalles" })
            {
                migrationBuilder.AddForeignKey(
                    name: $"fk_{tabla}_tenants_tenant_id", table: tabla, column: "tenant_id",
                    principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    REVOKE UPDATE, DELETE ON {tabla} FROM inventario_app;
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "devolucion_detalles");

            migrationBuilder.DropTable(
                name: "devoluciones");
        }
    }
}
