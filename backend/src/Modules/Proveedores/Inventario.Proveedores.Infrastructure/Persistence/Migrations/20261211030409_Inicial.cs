using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Proveedores.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Tabla proveedores con su código/alias único por empresa, llave foránea a tenants y
    /// Row Level Security. Se aplica después de las migraciones de Plataforma.
    /// </summary>
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "proveedores",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    nit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    contacto_nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    telefono = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    whatsapp = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ciudad = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    dias_credito = table.Column<int>(type: "integer", nullable: false),
                    notas = table.Column<string>(type: "text", nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_proveedores", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_proveedores_tenant_id_codigo",
                table: "proveedores",
                columns: new[] { "tenant_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_proveedores_tenant_id_nombre",
                table: "proveedores",
                columns: new[] { "tenant_id", "nombre" });

            // --- Escrito a mano (requiere las migraciones de Plataforma ya aplicadas) ---

            // Llave foránea a la tabla de otro módulo: el modelo de EF Core de este módulo no la conoce.
            migrationBuilder.AddForeignKey(
                name: "fk_proveedores_tenants_tenant_id",
                table: "proveedores",
                column: "tenant_id",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                ALTER TABLE proveedores ADD CONSTRAINT ck_proveedores_dias_credito
                    CHECK (dias_credito BETWEEN 0 AND 365);
                """);

            // Row Level Security: cada empresa ve y modifica solo sus proveedores.
            migrationBuilder.Sql("""
                ALTER TABLE proveedores ENABLE ROW LEVEL SECURITY;
                CREATE POLICY p_tenant ON proveedores
                    USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                    WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());

                -- El historial de migraciones del módulo: la API solo lo lee.
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_proveedores FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "proveedores");
        }
    }
}
