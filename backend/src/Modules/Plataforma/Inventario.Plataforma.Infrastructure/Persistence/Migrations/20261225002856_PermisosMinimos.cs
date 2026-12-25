using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Plataforma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PermisosMinimos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Escrito a mano. La API nunca cambia roles ni permisos (vienen de las migraciones) y nunca borra
            // estas filas (se inactivan o se revocan): si alguien lograra ejecutar SQL con su usuario, tampoco podría.
            // Cuando existan los roles propios de cada empresa, su migración devolverá lo que necesite.
            migrationBuilder.Sql("""
                REVOKE INSERT, UPDATE, DELETE ON roles, rol_permisos FROM inventario_app;
                REVOKE DELETE ON tenants, usuarios, sucursales, refresh_tokens, tokens_cuenta FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                GRANT INSERT, UPDATE, DELETE ON roles, rol_permisos TO inventario_app;
                GRANT DELETE ON tenants, usuarios, sucursales, refresh_tokens, tokens_cuenta TO inventario_app;
                """);
        }
    }
}
