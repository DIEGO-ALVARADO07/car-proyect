using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Caja.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IndicesPorFecha : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_movimientos_caja_tenant_id_fecha",
                table: "movimientos_caja",
                columns: new[] { "tenant_id", "fecha" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_movimientos_caja_tenant_id_fecha",
                table: "movimientos_caja");
        }
    }
}
