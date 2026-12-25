using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Cartera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IndicesPorFecha : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_abonos_tenant_id_fecha",
                table: "abonos",
                columns: new[] { "tenant_id", "fecha" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_abonos_tenant_id_fecha",
                table: "abonos");
        }
    }
}
