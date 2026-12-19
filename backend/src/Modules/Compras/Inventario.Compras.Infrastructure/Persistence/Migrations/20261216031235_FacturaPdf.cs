using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Compras.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FacturaPdf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "advertencias_lectura",
                table: "recepciones",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "archivo_clave",
                table: "recepciones",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "archivo_nombre",
                table: "recepciones",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "archivo_sha256",
                table: "recepciones",
                type: "character(64)",
                fixedLength: true,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "archivo_tamano",
                table: "recepciones",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "total_factura",
                table: "recepciones",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_recepciones_archivo",
                table: "recepciones",
                columns: new[] { "tenant_id", "proveedor_id", "archivo_sha256" },
                unique: true,
                filter: "archivo_sha256 IS NOT NULL AND estado <> 'descartada'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recepciones_archivo",
                table: "recepciones",
                sql: "origen <> 'factura_pdf' OR (archivo_clave IS NOT NULL AND archivo_sha256 IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recepciones_total_factura",
                table: "recepciones",
                sql: "total_factura IS NULL OR total_factura >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_recepciones_archivo",
                table: "recepciones");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recepciones_archivo",
                table: "recepciones");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recepciones_total_factura",
                table: "recepciones");

            migrationBuilder.DropColumn(
                name: "advertencias_lectura",
                table: "recepciones");

            migrationBuilder.DropColumn(
                name: "archivo_clave",
                table: "recepciones");

            migrationBuilder.DropColumn(
                name: "archivo_nombre",
                table: "recepciones");

            migrationBuilder.DropColumn(
                name: "archivo_sha256",
                table: "recepciones");

            migrationBuilder.DropColumn(
                name: "archivo_tamano",
                table: "recepciones");

            migrationBuilder.DropColumn(
                name: "total_factura",
                table: "recepciones");
        }
    }
}
