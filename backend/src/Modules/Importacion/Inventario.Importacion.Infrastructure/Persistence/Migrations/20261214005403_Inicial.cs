using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Importacion.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "importaciones_inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre_archivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    total_filas = table.Column<int>(type: "integer", nullable: false),
                    filas_ok = table.Column<int>(type: "integer", nullable: false),
                    filas_pendientes = table.Column<int>(type: "integer", nullable: false),
                    filas_duplicadas = table.Column<int>(type: "integer", nullable: false),
                    filas_error = table.Column<int>(type: "integer", nullable: false),
                    productos_creados = table.Column<int>(type: "integer", nullable: false),
                    productos_actualizados = table.Column<int>(type: "integer", nullable: false),
                    filas_omitidas = table.Column<int>(type: "integer", nullable: false),
                    filas_fallidas = table.Column<int>(type: "integer", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    procesada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    columnas_reconocidas = table.Column<string[]>(type: "text[]", nullable: false),
                    proveedores_no_encontrados = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_importaciones_inventario", x => x.id);
                    table.CheckConstraint("ck_importaciones_inventario_estado", "estado IN ('vista_previa','procesando','procesada','cancelada')");
                    table.ForeignKey(
                        name: "fk_importaciones_inventario_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "importacion_filas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    importacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_fila = table.Column<int>(type: "integer", nullable: false),
                    datos_originales = table.Column<string>(type: "jsonb", nullable: false),
                    datos = table.Column<string>(type: "jsonb", nullable: false),
                    resultado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    errores = table.Column<string>(type: "jsonb", nullable: false),
                    accion_duplicado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    producto_existente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    procesada = table.Column<bool>(type: "boolean", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    estado_producto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    error_proceso = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_importacion_filas", x => x.id);
                    table.CheckConstraint("ck_importacion_filas_accion", "accion_duplicado IN ('omitir','actualizar','crear_nuevo')");
                    table.CheckConstraint("ck_importacion_filas_resultado", "resultado IN ('ok','pendiente','duplicada','error')");
                    table.ForeignKey(
                        name: "fk_importacion_filas_importaciones_inventario_importacion_id",
                        column: x => x.importacion_id,
                        principalTable: "importaciones_inventario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_importacion_filas_importacion_id_numero_fila",
                table: "importacion_filas",
                columns: new[] { "importacion_id", "numero_fila" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_importacion_filas_importacion_id_resultado",
                table: "importacion_filas",
                columns: new[] { "importacion_id", "resultado" });

            migrationBuilder.CreateIndex(
                name: "ix_importaciones_inventario_sucursal_id",
                table: "importaciones_inventario",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_importaciones_inventario_tenant_id_creado_en",
                table: "importaciones_inventario",
                columns: new[] { "tenant_id", "creado_en" });

            // --- Escrito a mano (requiere Plataforma y Catálogo ya migrados) ---

            foreach (var tabla in new[] { "importaciones_inventario", "importacion_filas" })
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
                name: "fk_importaciones_inventario_usuarios_usuario_id", table: "importaciones_inventario",
                column: "usuario_id", principalTable: "usuarios", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "fk_importacion_filas_productos_producto_id", table: "importacion_filas",
                column: "producto_id", principalTable: "productos", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "fk_importacion_filas_productos_producto_existente_id", table: "importacion_filas",
                column: "producto_existente_id", principalTable: "productos", principalColumn: "id", onDelete: ReferentialAction.Restrict);

            // Las importaciones quedan como constancia de lo que se cargó: no se borran.
            migrationBuilder.Sql("""
                REVOKE DELETE ON importaciones_inventario, importacion_filas FROM inventario_app;
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_importacion FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "importacion_filas");

            migrationBuilder.DropTable(
                name: "importaciones_inventario");
        }
    }
}
