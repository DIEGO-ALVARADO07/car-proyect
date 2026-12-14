using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Plataforma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EsquemaAtributos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "esquema_atributos",
                table: "plantillas_industria",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.UpdateData(
                table: "plantillas_industria",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8001-000000000001"),
                column: "esquema_atributos",
                value: "[{\"clave\":\"referencia_oem\",\"etiqueta\":\"Referencia OEM\",\"tipo\":\"texto\"},{\"clave\":\"referencias_alternas\",\"etiqueta\":\"Referencias alternas\",\"tipo\":\"lista\"},{\"clave\":\"lado\",\"etiqueta\":\"Lado\",\"tipo\":\"opcion\",\"opciones\":[\"Izquierdo\",\"Derecho\",\"Delantero\",\"Trasero\",\"N/A\"]},{\"clave\":\"origen\",\"etiqueta\":\"Origen\",\"tipo\":\"opcion\",\"opciones\":[\"Original\",\"Homologado\",\"Genérico\"]},{\"clave\":\"garantia_meses\",\"etiqueta\":\"Garantía (meses)\",\"tipo\":\"numero\"}]");

            migrationBuilder.UpdateData(
                table: "plantillas_industria",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8001-000000000002"),
                column: "esquema_atributos",
                value: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "esquema_atributos",
                table: "plantillas_industria");
        }
    }
}
