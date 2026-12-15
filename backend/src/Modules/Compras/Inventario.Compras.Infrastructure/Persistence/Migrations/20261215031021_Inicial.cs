using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Compras.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ordenes_compra",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_esperada = table.Column<DateOnly>(type: "date", nullable: true),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    total_estimado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    notas = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    creado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    enviada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ordenes_compra", x => x.id);
                    table.CheckConstraint("ck_ordenes_compra_estado", "estado IN ('borrador','enviada','parcial','recibida','cancelada')");
                    table.CheckConstraint("ck_ordenes_compra_total", "total_estimado >= 0");
                    table.ForeignKey(
                        name: "fk_ordenes_compra_proveedores_proveedor_id",
                        column: x => x.proveedor_id,
                        principalTable: "proveedores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ordenes_compra_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ordenes_compra_usuarios_creado_por",
                        column: x => x.creado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "orden_compra_detalles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden_compra_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    referencia_proveedor = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    cantidad_pedida = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    cantidad_recibida = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    costo_unitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_orden_compra_detalles", x => x.id);
                    table.CheckConstraint("ck_orden_compra_detalles_cantidades", "cantidad_pedida > 0 AND cantidad_recibida >= 0");
                    table.CheckConstraint("ck_orden_compra_detalles_costo", "costo_unitario IS NULL OR costo_unitario >= 0");
                    table.ForeignKey(
                        name: "fk_orden_compra_detalles_ordenes_compra_orden_compra_id",
                        column: x => x.orden_compra_id,
                        principalTable: "ordenes_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_orden_compra_detalles_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "recepciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden_compra_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origen = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    estado = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    numero_factura_proveedor = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    fecha_factura = table.Column<DateOnly>(type: "date", nullable: true),
                    total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    dias_credito = table.Column<int>(type: "integer", nullable: true),
                    fecha_vencimiento_pago = table.Column<DateOnly>(type: "date", nullable: true),
                    recibido_por = table.Column<Guid>(type: "uuid", nullable: false),
                    confirmado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    confirmado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    descartada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notas = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recepciones", x => x.id);
                    table.CheckConstraint("ck_recepciones_confirmada", "estado <> 'confirmada' OR (confirmado_por IS NOT NULL AND confirmado_en IS NOT NULL AND fecha_vencimiento_pago IS NOT NULL)");
                    table.CheckConstraint("ck_recepciones_estado", "estado IN ('en_revision','confirmada','descartada')");
                    table.CheckConstraint("ck_recepciones_origen", "origen IN ('manual','factura_pdf')");
                    table.CheckConstraint("ck_recepciones_total", "total >= 0");
                    table.ForeignKey(
                        name: "fk_recepciones_ordenes_compra_orden_compra_id",
                        column: x => x.orden_compra_id,
                        principalTable: "ordenes_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recepciones_proveedores_proveedor_id",
                        column: x => x.proveedor_id,
                        principalTable: "proveedores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recepciones_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recepciones_usuarios_confirmado_por",
                        column: x => x.confirmado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recepciones_usuarios_recibido_por",
                        column: x => x.recibido_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "recepcion_detalles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recepcion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden_compra_detalle_id = table.Column<Guid>(type: "uuid", nullable: true),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    linea = table.Column<int>(type: "integer", nullable: false),
                    referencia_proveedor = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    descripcion_factura = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    incluida = table.Column<bool>(type: "boolean", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    costo_unitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    precio_venta_anterior = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    precio_venta_nuevo = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recepcion_detalles", x => x.id);
                    table.CheckConstraint("ck_recepcion_detalles_cantidad", "cantidad > 0");
                    table.CheckConstraint("ck_recepcion_detalles_costo", "costo_unitario >= 0");
                    table.CheckConstraint("ck_recepcion_detalles_precio", "precio_venta_nuevo IS NULL OR precio_venta_nuevo > 0");
                    table.ForeignKey(
                        name: "fk_recepcion_detalles_orden_compra_detalles_orden_compra_detal",
                        column: x => x.orden_compra_detalle_id,
                        principalTable: "orden_compra_detalles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recepcion_detalles_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recepcion_detalles_recepciones_recepcion_id",
                        column: x => x.recepcion_id,
                        principalTable: "recepciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_orden_compra_detalles_orden_compra_id_producto_id",
                table: "orden_compra_detalles",
                columns: new[] { "orden_compra_id", "producto_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_orden_compra_detalles_producto_id",
                table: "orden_compra_detalles",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_ordenes_compra_creado_por",
                table: "ordenes_compra",
                column: "creado_por");

            migrationBuilder.CreateIndex(
                name: "ix_ordenes_compra_proveedor_id",
                table: "ordenes_compra",
                column: "proveedor_id");

            migrationBuilder.CreateIndex(
                name: "ix_ordenes_compra_sucursal_id",
                table: "ordenes_compra",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_ordenes_compra_tenant_id_proveedor_id_estado",
                table: "ordenes_compra",
                columns: new[] { "tenant_id", "proveedor_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_ordenes_compra_tenant_id_sucursal_id_numero",
                table: "ordenes_compra",
                columns: new[] { "tenant_id", "sucursal_id", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_recepcion_detalles_orden_compra_detalle_id",
                table: "recepcion_detalles",
                column: "orden_compra_detalle_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepcion_detalles_producto_id",
                table: "recepcion_detalles",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepcion_detalles_recepcion_id",
                table: "recepcion_detalles",
                column: "recepcion_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_confirmado_por",
                table: "recepciones",
                column: "confirmado_por");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_orden_compra_id",
                table: "recepciones",
                column: "orden_compra_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_proveedor_id",
                table: "recepciones",
                column: "proveedor_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_recibido_por",
                table: "recepciones",
                column: "recibido_por");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_sucursal_id",
                table: "recepciones",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_tenant_id_estado_fecha",
                table: "recepciones",
                columns: new[] { "tenant_id", "estado", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_tenant_id_fecha_vencimiento_pago",
                table: "recepciones",
                columns: new[] { "tenant_id", "fecha_vencimiento_pago" });

            migrationBuilder.CreateIndex(
                name: "ux_recepciones_factura",
                table: "recepciones",
                columns: new[] { "tenant_id", "proveedor_id", "numero_factura_proveedor" },
                unique: true,
                filter: "numero_factura_proveedor IS NOT NULL AND estado <> 'descartada'");

            // --- Escrito a mano (requiere Plataforma, Proveedores, Catálogo y Existencias ya migrados) ---
            foreach (var tabla in new[] { "ordenes_compra", "orden_compra_detalles", "recepciones", "recepcion_detalles" })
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

            // Órdenes y recepciones no se borran: se cancelan o se descartan. Las líneas sí se
            // reemplazan mientras la orden está en borrador o la recepción en revisión.
            migrationBuilder.Sql("""
                REVOKE DELETE ON ordenes_compra, recepciones FROM inventario_app;
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_compras FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recepcion_detalles");

            migrationBuilder.DropTable(
                name: "orden_compra_detalles");

            migrationBuilder.DropTable(
                name: "recepciones");

            migrationBuilder.DropTable(
                name: "ordenes_compra");
        }
    }
}
