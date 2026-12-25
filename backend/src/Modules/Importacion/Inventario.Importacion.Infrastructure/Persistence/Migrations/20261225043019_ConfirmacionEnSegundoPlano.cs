using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Importacion.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConfirmacionEnSegundoPlano : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "confirmada_ip",
                table: "importaciones_inventario",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "confirmada_por",
                table: "importaciones_inventario",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_importaciones_inventario_en_cola",
                table: "importaciones_inventario",
                column: "creado_en",
                filter: "estado = 'procesando'");

            // Escrita a mano: usuarios es de Plataforma.
            migrationBuilder.AddForeignKey(
                name: "fk_importaciones_inventario_usuarios_confirmada_por", table: "importaciones_inventario",
                column: "confirmada_por", principalTable: "usuarios", principalColumn: "id", onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "fk_importaciones_inventario_usuarios_confirmada_por", table: "importaciones_inventario");

            migrationBuilder.DropIndex(
                name: "ix_importaciones_inventario_en_cola",
                table: "importaciones_inventario");

            migrationBuilder.DropColumn(
                name: "confirmada_ip",
                table: "importaciones_inventario");

            migrationBuilder.DropColumn(
                name: "confirmada_por",
                table: "importaciones_inventario");
        }
    }
}
