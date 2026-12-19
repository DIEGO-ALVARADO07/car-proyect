using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Ventas.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "clientes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo_documento = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    numero_documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    telefono = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    whatsapp = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ciudad = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    cupo_credito = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    credito_habilitado = table.Column<bool>(type: "boolean", nullable: false),
                    autoriza_datos = table.Column<bool>(type: "boolean", nullable: false),
                    autoriza_whatsapp = table.Column<bool>(type: "boolean", nullable: false),
                    fecha_autorizacion = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notas = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clientes", x => x.id);
                    table.CheckConstraint("ck_clientes_cupo_credito", "cupo_credito >= 0");
                    table.CheckConstraint("ck_clientes_tipo_documento", "tipo_documento IN ('cc','ce','nit','pas','ppt','ti','otro')");
                });

            migrationBuilder.CreateTable(
                name: "ventas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vendedor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sesion_caja_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    descuento_total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    costo_total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    motivo_anulacion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    anulada_por = table.Column<Guid>(type: "uuid", nullable: true),
                    anulada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    requiere_factura_electronica = table.Column<bool>(type: "boolean", nullable: false),
                    estado_facturacion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    numero_factura_externa = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    facturada_por = table.Column<Guid>(type: "uuid", nullable: true),
                    facturada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notas = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ventas", x => x.id);
                    table.CheckConstraint("ck_ventas_anulacion", "estado = 'registrada' OR (motivo_anulacion IS NOT NULL AND anulada_en IS NOT NULL)");
                    table.CheckConstraint("ck_ventas_credito_con_cliente", "tipo = 'contado' OR cliente_id IS NOT NULL");
                    table.CheckConstraint("ck_ventas_estado", "estado IN ('registrada','anulada')");
                    table.CheckConstraint("ck_ventas_estado_facturacion", "estado_facturacion IN ('por_facturar','facturada')");
                    table.CheckConstraint("ck_ventas_tipo", "tipo IN ('contado','credito')");
                    table.CheckConstraint("ck_ventas_total", "total >= 0 AND total = subtotal - descuento_total");
                    table.ForeignKey(
                        name: "fk_ventas_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ventas_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ventas_usuarios_anulada_por",
                        column: x => x.anulada_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ventas_usuarios_facturada_por",
                        column: x => x.facturada_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ventas_usuarios_vendedor_id",
                        column: x => x.vendedor_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "venta_detalles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    precio_unitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    costo_unitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_venta_detalles", x => x.id);
                    table.CheckConstraint("ck_venta_detalles_cantidad", "cantidad > 0");
                    table.CheckConstraint("ck_venta_detalles_valores", "precio_unitario >= 0 AND descuento >= 0 AND costo_unitario >= 0 AND subtotal >= 0");
                    table.ForeignKey(
                        name: "fk_venta_detalles_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_venta_detalles_ventas_venta_id",
                        column: x => x.venta_id,
                        principalTable: "ventas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "venta_pagos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    metodo_pago = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_venta_pagos", x => x.id);
                    table.CheckConstraint("ck_venta_pagos_metodo_pago", "metodo_pago IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro')");
                    table.CheckConstraint("ck_venta_pagos_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_venta_pagos_ventas_venta_id",
                        column: x => x.venta_id,
                        principalTable: "ventas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_clientes_tenant_id_nombre",
                table: "clientes",
                columns: new[] { "tenant_id", "nombre" });

            migrationBuilder.CreateIndex(
                name: "ix_clientes_tenant_id_tipo_documento_numero_documento",
                table: "clientes",
                columns: new[] { "tenant_id", "tipo_documento", "numero_documento" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_venta_detalles_producto_id",
                table: "venta_detalles",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_venta_detalles_tenant_id_producto_id",
                table: "venta_detalles",
                columns: new[] { "tenant_id", "producto_id" });

            migrationBuilder.CreateIndex(
                name: "ix_venta_detalles_venta_id",
                table: "venta_detalles",
                column: "venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_venta_pagos_venta_id",
                table: "venta_pagos",
                column: "venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_ventas_anulada_por",
                table: "ventas",
                column: "anulada_por");

            migrationBuilder.CreateIndex(
                name: "ix_ventas_cliente_id",
                table: "ventas",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "ix_ventas_facturacion",
                table: "ventas",
                columns: new[] { "tenant_id", "estado_facturacion" });

            migrationBuilder.CreateIndex(
                name: "ix_ventas_facturada_por",
                table: "ventas",
                column: "facturada_por");

            migrationBuilder.CreateIndex(
                name: "ix_ventas_fecha",
                table: "ventas",
                columns: new[] { "tenant_id", "sucursal_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_ventas_sesion_caja_id",
                table: "ventas",
                column: "sesion_caja_id");

            migrationBuilder.CreateIndex(
                name: "ix_ventas_sucursal_id",
                table: "ventas",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_ventas_tenant_id_sucursal_id_numero",
                table: "ventas",
                columns: new[] { "tenant_id", "sucursal_id", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ventas_vendedor_id_fecha",
                table: "ventas",
                columns: new[] { "vendedor_id", "fecha" });

            // --- Escrito a mano (requiere Plataforma, Catálogo y Caja ya migrados) ---
            foreach (var tabla in new[] { "clientes", "ventas", "venta_detalles", "venta_pagos" })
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
                name: "fk_ventas_sesiones_caja_sesion_caja_id", table: "ventas", column: "sesion_caja_id",
                principalTable: "sesiones_caja", principalColumn: "id", onDelete: ReferentialAction.Restrict);

            // Una venta no se borra: se anula y conserva su número (RN-17). Sus líneas y pagos son
            // la copia del momento (RN-05): no se editan. El cliente no se borra (tiene historia).
            migrationBuilder.Sql("""
                REVOKE DELETE ON clientes, ventas FROM inventario_app;
                REVOKE UPDATE, DELETE ON venta_detalles, venta_pagos FROM inventario_app;
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_ventas FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "venta_detalles");

            migrationBuilder.DropTable(
                name: "venta_pagos");

            migrationBuilder.DropTable(
                name: "ventas");

            migrationBuilder.DropTable(
                name: "clientes");
        }
    }
}
