using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Ventas.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IndicesPorFecha : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_venta_detalles_tenant_id_producto_id",
                table: "venta_detalles");

            migrationBuilder.CreateIndex(
                name: "ix_ventas_tenant_id_fecha",
                table: "ventas",
                columns: new[] { "tenant_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_devoluciones_sesion_caja_id",
                table: "devoluciones",
                column: "sesion_caja_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_devolucion_detalles_valores",
                table: "devolucion_detalles",
                sql: "valor >= 0 AND costo_unitario >= 0");

            // La caja de la que salió el reembolso es de otro módulo: la llave se crea a mano, como la de ventas.
            migrationBuilder.AddForeignKey(
                name: "fk_devoluciones_sesiones_caja_sesion_caja_id", table: "devoluciones", column: "sesion_caja_id",
                principalTable: "sesiones_caja", principalColumn: "id", onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "fk_devoluciones_sesiones_caja_sesion_caja_id", table: "devoluciones");

            migrationBuilder.DropIndex(
                name: "ix_ventas_tenant_id_fecha",
                table: "ventas");

            migrationBuilder.DropIndex(
                name: "ix_devoluciones_sesion_caja_id",
                table: "devoluciones");

            migrationBuilder.DropCheckConstraint(
                name: "ck_devolucion_detalles_valores",
                table: "devolucion_detalles");

            migrationBuilder.CreateIndex(
                name: "ix_venta_detalles_tenant_id_producto_id",
                table: "venta_detalles",
                columns: new[] { "tenant_id", "producto_id" });
        }
    }
}
