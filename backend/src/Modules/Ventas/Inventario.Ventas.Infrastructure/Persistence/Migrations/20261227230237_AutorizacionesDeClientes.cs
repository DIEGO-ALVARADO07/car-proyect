using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Ventas.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AutorizacionesDeClientes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "autoriza_email",
                table: "clientes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "autoriza_llamada",
                table: "clientes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "autorizaciones_cliente",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    origen = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    datos = table.Column<bool>(type: "boolean", nullable: false),
                    whatsapp = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    llamada = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    correo = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    texto = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_autorizaciones_cliente", x => x.id);
                    table.CheckConstraint("ck_autorizaciones_cliente_origen", "origen IN ('ficha','venta','whatsapp','anterior')");
                    table.ForeignKey(
                        name: "fk_autorizaciones_cliente_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_autorizaciones_cliente_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_autorizaciones_cliente_cliente_id_fecha",
                table: "autorizaciones_cliente",
                columns: new[] { "cliente_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_autorizaciones_cliente_usuario_id",
                table: "autorizaciones_cliente",
                column: "usuario_id");

            // Aislamiento por empresa. Es la prueba de la autorización (Ley 1581): no se edita ni se borra.
            migrationBuilder.AddForeignKey(
                name: "fk_autorizaciones_cliente_tenants_tenant_id", table: "autorizaciones_cliente", column: "tenant_id",
                principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                ALTER TABLE autorizaciones_cliente ENABLE ROW LEVEL SECURITY;
                CREATE POLICY p_tenant ON autorizaciones_cliente
                    USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                    WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                REVOKE UPDATE, DELETE ON autorizaciones_cliente FROM inventario_app;

                -- Las autorizaciones que ya estaban dadas entran al historial con la fecha que se tenía.
                INSERT INTO autorizaciones_cliente (id, tenant_id, cliente_id, fecha, origen, usuario_id, datos, whatsapp, texto)
                SELECT uuidv7(), c.tenant_id, c.id, coalesce(c.fecha_autorizacion, c.creado_en), 'anterior', NULL, true,
                       CASE WHEN c.autoriza_whatsapp THEN c.whatsapp END,
                       'Autorización registrada antes de guardar el historial: no quedó quién la registró ni el texto mostrado.'
                  FROM clientes c
                 WHERE c.autoriza_datos;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "autorizaciones_cliente");

            migrationBuilder.DropColumn(
                name: "autoriza_email",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "autoriza_llamada",
                table: "clientes");
        }
    }
}
