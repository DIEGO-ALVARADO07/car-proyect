using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Plataforma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TasasUsura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tasas_usura",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    modalidad = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    vigencia_desde = table.Column<DateOnly>(type: "date", nullable: false),
                    vigencia_hasta = table.Column<DateOnly>(type: "date", nullable: false),
                    tasa_efectiva_anual_pct = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    fuente = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tasas_usura", x => x.id);
                    table.CheckConstraint("ck_tasas_usura_tasa", "tasa_efectiva_anual_pct > 0");
                    table.CheckConstraint("ck_tasas_usura_vigencia", "vigencia_hasta >= vigencia_desde");
                });

            migrationBuilder.CreateIndex(
                name: "ix_tasas_usura_modalidad_vigencia_desde",
                table: "tasas_usura",
                columns: new[] { "modalidad", "vigencia_desde" },
                unique: true);

            // --- Escrito a mano ---
            // La tasa de usura es global (sin empresa): la carga el Super Admin y no se borra (historia legal).
            migrationBuilder.Sql("REVOKE DELETE ON tasas_usura FROM inventario_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tasas_usura");
        }
    }
}
