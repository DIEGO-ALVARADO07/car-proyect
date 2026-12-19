using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Catalogo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AtributosYCompatibilidades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "atributos",
                table: "productos",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.CreateTable(
                name: "compatibilidades_producto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marca_vehiculo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    linea_modelo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    anio_desde = table.Column<short>(type: "smallint", nullable: true),
                    anio_hasta = table.Column<short>(type: "smallint", nullable: true),
                    motor = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    nota = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_compatibilidades_producto", x => x.id);
                    table.CheckConstraint("ck_compatibilidades_anios", "(anio_desde IS NULL OR anio_desde >= 1900) AND (anio_hasta IS NULL OR anio_hasta >= 1900) AND (anio_desde IS NULL OR anio_hasta IS NULL OR anio_desde <= anio_hasta)");
                    table.ForeignKey(
                        name: "fk_compatibilidades_producto_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_compatibilidades_producto_producto_id",
                table: "compatibilidades_producto",
                column: "producto_id");

            // --- Escrito a mano (requiere Plataforma ya migrada) ---

            migrationBuilder.AddForeignKey(
                name: "fk_compatibilidades_producto_tenants_tenant_id", table: "compatibilidades_producto",
                column: "tenant_id", principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);

            // El mismo vehículo una sola vez por producto, sin importar mayúsculas (la nota no cuenta).
            // Búsqueda por marca y línea del vehículo (RF-CAT-04).
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_compatibilidades_vehiculo ON compatibilidades_producto
                    (producto_id, upper(marca_vehiculo), upper(linea_modelo), anio_desde, anio_hasta, upper(motor))
                    NULLS NOT DISTINCT;
                CREATE INDEX ix_compatibilidades_busqueda ON compatibilidades_producto
                    (tenant_id, upper(marca_vehiculo), upper(linea_modelo));
                """);

            migrationBuilder.Sql("""
                ALTER TABLE compatibilidades_producto ENABLE ROW LEVEL SECURITY;
                CREATE POLICY p_tenant ON compatibilidades_producto
                    USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                    WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                """);

            // RF-CAT-04: parecido entre palabras (errores de tipeo) y comparación sin tildes.
            // Ambas extensiones son "trusted": las puede crear el dueño de la base sin ser superusuario.
            migrationBuilder.Sql("""
                CREATE EXTENSION IF NOT EXISTS pg_trgm;
                CREATE EXTENSION IF NOT EXISTS unaccent;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "compatibilidades_producto");

            migrationBuilder.DropColumn(
                name: "atributos",
                table: "productos");
        }
    }
}
