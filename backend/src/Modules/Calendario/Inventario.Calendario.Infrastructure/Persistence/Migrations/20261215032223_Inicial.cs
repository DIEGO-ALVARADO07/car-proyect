using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Calendario.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "obligaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    categoria_gasto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recepcion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    monto_estimado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    tipo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    frecuencia = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    dia_vencimiento = table.Column<int>(type: "integer", nullable: true),
                    fecha_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_fin = table.Column<DateOnly>(type: "date", nullable: true),
                    dias_aviso = table.Column<int>(type: "integer", nullable: false),
                    notificar_whatsapp = table.Column<bool>(type: "boolean", nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_obligaciones", x => x.id);
                    table.CheckConstraint("ck_obligaciones_aviso", "dias_aviso BETWEEN 0 AND 60");
                    table.CheckConstraint("ck_obligaciones_dia", "dia_vencimiento IS NULL OR dia_vencimiento BETWEEN 1 AND 31");
                    table.CheckConstraint("ck_obligaciones_fechas", "fecha_fin IS NULL OR fecha_fin >= fecha_inicio");
                    table.CheckConstraint("ck_obligaciones_frecuencia", "frecuencia IS NULL OR frecuencia IN ('semanal','quincenal','mensual','bimestral','trimestral','anual')");
                    table.CheckConstraint("ck_obligaciones_monto", "monto_estimado > 0");
                    table.CheckConstraint("ck_obligaciones_recurrente", "tipo = 'unica' OR frecuencia IS NOT NULL");
                    table.CheckConstraint("ck_obligaciones_tipo", "tipo IN ('unica','recurrente')");
                    table.ForeignKey(
                        name: "fk_obligaciones_categorias_gasto_categoria_gasto_id",
                        column: x => x.categoria_gasto_id,
                        principalTable: "categorias_gasto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_obligaciones_proveedores_proveedor_id",
                        column: x => x.proveedor_id,
                        principalTable: "proveedores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "obligacion_pagos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    obligacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha_original = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    monto = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    estado = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    pagado_en = table.Column<DateOnly>(type: "date", nullable: true),
                    monto_pagado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    gasto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_obligacion_pagos", x => x.id);
                    table.CheckConstraint("ck_obligacion_pagos_estado", "estado IN ('pendiente','pagado','omitido')");
                    table.CheckConstraint("ck_obligacion_pagos_monto", "monto > 0 AND (monto_pagado IS NULL OR monto_pagado > 0)");
                    table.CheckConstraint("ck_obligacion_pagos_pagado", "estado <> 'pagado' OR (gasto_id IS NOT NULL AND pagado_en IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_obligacion_pagos_obligaciones_obligacion_id",
                        column: x => x.obligacion_id,
                        principalTable: "obligaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_obligacion_pagos_gasto_id",
                table: "obligacion_pagos",
                column: "gasto_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_obligacion_pagos_obligacion_id_fecha_original",
                table: "obligacion_pagos",
                columns: new[] { "obligacion_id", "fecha_original" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_obligacion_pagos_venc",
                table: "obligacion_pagos",
                columns: new[] { "tenant_id", "estado", "fecha_vencimiento" });

            migrationBuilder.CreateIndex(
                name: "ix_obligaciones_categoria_gasto_id",
                table: "obligaciones",
                column: "categoria_gasto_id");

            migrationBuilder.CreateIndex(
                name: "ix_obligaciones_proveedor_id",
                table: "obligaciones",
                column: "proveedor_id");

            migrationBuilder.CreateIndex(
                name: "ix_obligaciones_recepcion_id",
                table: "obligaciones",
                column: "recepcion_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_obligaciones_tenant_id_activa",
                table: "obligaciones",
                columns: new[] { "tenant_id", "activa" });

            // --- Escrito a mano (requiere Plataforma, Proveedores, Caja y Compras ya migrados) ---
            foreach (var tabla in new[] { "obligaciones", "obligacion_pagos" })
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
                name: "fk_obligaciones_sucursales_sucursal_id", table: "obligaciones", column: "sucursal_id",
                principalTable: "sucursales", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "fk_obligaciones_usuarios_creado_por", table: "obligaciones", column: "creado_por",
                principalTable: "usuarios", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "fk_obligaciones_recepciones_recepcion_id", table: "obligaciones", column: "recepcion_id",
                principalTable: "recepciones", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "fk_obligacion_pagos_gastos_gasto_id", table: "obligacion_pagos", column: "gasto_id",
                principalTable: "gastos", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "fk_obligacion_pagos_usuarios_actualizado_por", table: "obligacion_pagos", column: "actualizado_por",
                principalTable: "usuarios", principalColumn: "id", onDelete: ReferentialAction.Restrict);

            // Las obligaciones se desactivan y las ocurrencias quedan como historia de los pagos.
            migrationBuilder.Sql("""
                REVOKE DELETE ON obligaciones, obligacion_pagos FROM inventario_app;
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_calendario FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "obligacion_pagos");

            migrationBuilder.DropTable(
                name: "obligaciones");
        }
    }
}
