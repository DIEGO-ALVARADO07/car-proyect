using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Notificaciones.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EstadoEntrega : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_envios_notificacion_proveedor_mensaje_id",
                table: "envios_notificacion",
                column: "proveedor_mensaje_id",
                filter: "proveedor_mensaje_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_envios_notificacion_proveedor_mensaje_id",
                table: "envios_notificacion");
        }
    }
}
