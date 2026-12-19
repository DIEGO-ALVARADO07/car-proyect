using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Caja.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Devoluciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_movimientos_caja_tipo",
                table: "movimientos_caja");

            migrationBuilder.AddCheckConstraint(
                name: "ck_movimientos_caja_tipo",
                table: "movimientos_caja",
                sql: "tipo IN ('venta','abono','gasto','ingreso_otro','retiro','anulacion','devolucion')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_movimientos_caja_tipo",
                table: "movimientos_caja");

            migrationBuilder.AddCheckConstraint(
                name: "ck_movimientos_caja_tipo",
                table: "movimientos_caja",
                sql: "tipo IN ('venta','abono','gasto','ingreso_otro','retiro','anulacion')");
        }
    }
}
