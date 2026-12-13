using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Catalogo.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Categorías, marcas, productos e historial de precios, con llaves foráneas a Plataforma,
    /// nombres únicos sin distinguir mayúsculas y Row Level Security. Va después de Plataforma.
    /// </summary>
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "categorias",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    categoria_padre_id = table.Column<Guid>(type: "uuid", nullable: true),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categorias", x => x.id);
                    table.ForeignKey(
                        name: "fk_categorias_categorias_categoria_padre_id",
                        column: x => x.categoria_padre_id,
                        principalTable: "categorias",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "marcas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marcas", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "productos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    descripcion = table.Column<string>(type: "text", nullable: true),
                    categoria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    marca_id = table.Column<Guid>(type: "uuid", nullable: true),
                    unidad_medida = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    costo_promedio = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    precio_venta = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    stock_minimo = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    stock_maximo = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    ubicacion = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    campos_faltantes = table.Column<string[]>(type: "text[]", nullable: false),
                    creado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_productos", x => x.id);
                    table.CheckConstraint("ck_productos_costo", "costo_promedio IS NULL OR costo_promedio >= 0");
                    table.CheckConstraint("ck_productos_estado", "estado IN ('activo','pendiente','inactivo')");
                    table.CheckConstraint("ck_productos_precio", "precio_venta IS NULL OR precio_venta > 0");
                    table.CheckConstraint("ck_productos_stock", "stock_minimo >= 0 AND (stock_maximo IS NULL OR stock_maximo >= stock_minimo)");
                    table.ForeignKey(
                        name: "fk_productos_categorias_categoria_id",
                        column: x => x.categoria_id,
                        principalTable: "categorias",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_productos_marcas_marca_id",
                        column: x => x.marca_id,
                        principalTable: "marcas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "historial_precios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    precio_anterior = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    precio_nuevo = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    costo_anterior = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    costo_nuevo = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    origen = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_historial_precios", x => x.id);
                    table.CheckConstraint("ck_historial_precios_origen", "origen IN ('manual','importacion','recepcion','ajuste')");
                    table.ForeignKey(
                        name: "fk_historial_precios_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_categorias_categoria_padre_id",
                table: "categorias",
                column: "categoria_padre_id");

            migrationBuilder.CreateIndex(
                name: "ix_historial_precios_producto_id_fecha",
                table: "historial_precios",
                columns: new[] { "producto_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_productos_categoria_id",
                table: "productos",
                column: "categoria_id");

            migrationBuilder.CreateIndex(
                name: "ix_productos_marca_id",
                table: "productos",
                column: "marca_id");

            migrationBuilder.CreateIndex(
                name: "ix_productos_tenant_id_estado",
                table: "productos",
                columns: new[] { "tenant_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_productos_tenant_id_nombre",
                table: "productos",
                columns: new[] { "tenant_id", "nombre" });

            migrationBuilder.CreateIndex(
                name: "ix_productos_tenant_id_referencia",
                table: "productos",
                columns: new[] { "tenant_id", "referencia" },
                unique: true);

            // --- Escrito a mano (requiere las migraciones de Plataforma ya aplicadas) ---

            // Llaves foráneas a tablas de Plataforma: el modelo de este módulo no las conoce.
            foreach (var tabla in new[] { "categorias", "marcas", "productos", "historial_precios" })
            {
                migrationBuilder.AddForeignKey(
                    name: $"fk_{tabla}_tenants_tenant_id", table: tabla, column: "tenant_id",
                    principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            }
            migrationBuilder.AddForeignKey(
                name: "fk_productos_usuarios_creado_por", table: "productos", column: "creado_por",
                principalTable: "usuarios", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "fk_historial_precios_usuarios_usuario_id", table: "historial_precios", column: "usuario_id",
                principalTable: "usuarios", principalColumn: "id", onDelete: ReferentialAction.Restrict);

            // Nombres únicos sin distinguir mayúsculas ("Bosch" = "BOSCH"). En categorías, entre
            // hermanas: dos principales tampoco se repiten (NULLS NOT DISTINCT).
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_marcas_nombre ON marcas (tenant_id, upper(nombre));
                CREATE UNIQUE INDEX ux_categorias_nombre ON categorias (tenant_id, categoria_padre_id, upper(nombre))
                    NULLS NOT DISTINCT;
                """);

            // Row Level Security: cada empresa ve y modifica solo su catálogo.
            foreach (var tabla in new[] { "categorias", "marcas", "productos", "historial_precios" })
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    """);
            }

            migrationBuilder.Sql("""
                -- RF-CAT-07: el historial de precios es inmutable para la API (solo se agregan filas).
                REVOKE UPDATE, DELETE ON historial_precios FROM inventario_app;
                -- El historial de migraciones del módulo: la API solo lo lee.
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_catalogo FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "historial_precios");

            migrationBuilder.DropTable(
                name: "productos");

            migrationBuilder.DropTable(
                name: "categorias");

            migrationBuilder.DropTable(
                name: "marcas");
        }
    }
}
