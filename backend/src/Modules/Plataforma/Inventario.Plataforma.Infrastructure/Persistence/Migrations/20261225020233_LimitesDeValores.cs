using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Plataforma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LimitesDeValores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "ck_usuarios_descuento_maximo",
                table: "usuarios",
                sql: "descuento_maximo_pct BETWEEN 0 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "ck_planes_precio",
                table: "planes",
                sql: "precio_mensual >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_usuarios_descuento_maximo",
                table: "usuarios");

            migrationBuilder.DropCheckConstraint(
                name: "ck_planes_precio",
                table: "planes");
        }
    }
}
