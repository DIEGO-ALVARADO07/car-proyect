using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Inventario.Plataforma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Seguridad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "permisos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    modulo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_permisos", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "roles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    codigo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    descripcion = table.Column<string>(type: "text", nullable: true),
                    es_sistema = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roles", x => x.id);
                    table.ForeignKey(
                        name: "fk_roles_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "usuarios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    telefono = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    password_hash = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    es_super_admin = table.Column<bool>(type: "boolean", nullable: false),
                    descuento_maximo_pct = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    intentos_fallidos = table.Column<int>(type: "integer", nullable: false),
                    bloqueado_hasta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ultimo_acceso = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuarios", x => x.id);
                    table.CheckConstraint("ck_usuarios_estado", "estado IN ('invitado','activo','bloqueado','inactivo')");
                    table.CheckConstraint("ck_usuarios_tenant", "es_super_admin OR tenant_id IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_usuarios_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rol_permisos",
                columns: table => new
                {
                    permiso_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rol_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rol_permisos", x => new { x.rol_id, x.permiso_id });
                    table.ForeignKey(
                        name: "fk_rol_permisos_permisos_permiso_id",
                        column: x => x.permiso_id,
                        principalTable: "permisos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rol_permisos_roles_rol_id",
                        column: x => x.rol_id,
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "refresh_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    expira_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revocado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reemplazado_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_refresh_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_refresh_tokens_refresh_tokens_reemplazado_por_id",
                        column: x => x.reemplazado_por_id,
                        principalTable: "refresh_tokens",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_refresh_tokens_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "usuario_roles",
                columns: table => new
                {
                    rol_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuario_roles", x => new { x.usuario_id, x.rol_id });
                    table.ForeignKey(
                        name: "fk_usuario_roles_roles_rol_id",
                        column: x => x.rol_id,
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_usuario_roles_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "permisos",
                columns: new[] { "id", "codigo", "descripcion", "modulo" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8002-000000000001"), "usuarios.gestionar", "Crear, editar y bloquear usuarios del negocio", "Plataforma" },
                    { new Guid("00000000-0000-7000-8002-000000000002"), "sucursales.gestionar", "Crear y editar sucursales", "Plataforma" },
                    { new Guid("00000000-0000-7000-8002-000000000003"), "productos.ver", "Consultar productos, precio y stock", "Catalogo" },
                    { new Guid("00000000-0000-7000-8002-000000000004"), "productos.gestionar", "Crear y editar productos y precios", "Catalogo" },
                    { new Guid("00000000-0000-7000-8002-000000000005"), "productos.ver_costos", "Ver costos y márgenes", "Catalogo" },
                    { new Guid("00000000-0000-7000-8002-000000000006"), "inventario.importar", "Importar Excel y completar pendientes", "Importacion" },
                    { new Guid("00000000-0000-7000-8002-000000000007"), "proveedores.gestionar", "Crear y editar proveedores", "Proveedores" },
                    { new Guid("00000000-0000-7000-8002-000000000008"), "inventario.contar", "Registrar cantidades en conteos asignados", "Inventario" },
                    { new Guid("00000000-0000-7000-8002-000000000009"), "inventario.ajustar", "Aprobar conteos y hacer ajustes", "Inventario" },
                    { new Guid("00000000-0000-7000-8002-000000000010"), "ventas.registrar", "Registrar ventas de contado y crédito", "Ventas" },
                    { new Guid("00000000-0000-7000-8002-000000000011"), "ventas.anular", "Anular ventas y registrar devoluciones", "Ventas" },
                    { new Guid("00000000-0000-7000-8002-000000000012"), "ventas.facturacion", "Marcar ventas como facturadas", "Ventas" },
                    { new Guid("00000000-0000-7000-8002-000000000013"), "cartera.ver", "Consultar créditos y saldos", "Cartera" },
                    { new Guid("00000000-0000-7000-8002-000000000014"), "cartera.abonar", "Registrar abonos y gestiones de cobro", "Cartera" },
                    { new Guid("00000000-0000-7000-8002-000000000015"), "cartera.gestionar", "Cupos, anulación y castigo de créditos", "Cartera" },
                    { new Guid("00000000-0000-7000-8002-000000000016"), "caja.operar", "Abrir y cerrar su propia caja", "Caja" },
                    { new Guid("00000000-0000-7000-8002-000000000017"), "caja.supervisar", "Ver todas las cajas y aprobar diferencias", "Caja" },
                    { new Guid("00000000-0000-7000-8002-000000000018"), "gastos.registrar", "Registrar gastos", "Finanzas" },
                    { new Guid("00000000-0000-7000-8002-000000000019"), "finanzas.ver", "Ver flujo de caja, márgenes y utilidad", "Finanzas" },
                    { new Guid("00000000-0000-7000-8002-000000000020"), "compras.gestionar", "Faltantes, órdenes de compra, recepción y export", "Compras" },
                    { new Guid("00000000-0000-7000-8002-000000000021"), "calendario.gestionar", "Crear y ajustar obligaciones de pago", "Calendario" },
                    { new Guid("00000000-0000-7000-8002-000000000022"), "calendario.ver", "Ver el calendario de pagos", "Calendario" },
                    { new Guid("00000000-0000-7000-8002-000000000023"), "reportes.ver", "Dashboards y exportaciones", "Reportes" },
                    { new Guid("00000000-0000-7000-8002-000000000024"), "notificaciones.configurar", "Reglas de notificación del negocio", "Notificaciones" },
                    { new Guid("00000000-0000-7000-8002-000000000025"), "auditoria.ver", "Consultar la bitácora de auditoría", "Auditoria" },
                    { new Guid("00000000-0000-7000-8002-000000000026"), "cartera.aprobar", "Aprobar o rechazar el primer crédito de un cliente y habilitarlo", "Cartera" },
                    { new Guid("00000000-0000-7000-8002-000000000027"), "cartera.politicas", "Configurar intereses, recargos, aprobación y recordatorios de crédito", "Cartera" },
                    { new Guid("00000000-0000-7000-8002-000000000028"), "cartera.condonar", "Condonar recargos por mora", "Cartera" }
                });

            migrationBuilder.InsertData(
                table: "roles",
                columns: new[] { "id", "codigo", "creado_en", "descripcion", "es_sistema", "nombre", "tenant_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8003-000000000001"), "DUENO", new DateTimeOffset(new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Acceso total a su negocio", true, "Dueño", null },
                    { new Guid("00000000-0000-7000-8003-000000000002"), "VENDEDOR", new DateTimeOffset(new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Vende, consulta stock, maneja su caja; no ve costos", true, "Vendedor", null }
                });

            migrationBuilder.InsertData(
                table: "rol_permisos",
                columns: new[] { "permiso_id", "rol_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8002-000000000001"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000002"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000003"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000004"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000005"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000006"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000007"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000008"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000009"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000010"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000011"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000012"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000013"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000014"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000015"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000016"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000017"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000018"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000019"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000020"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000021"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000022"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000023"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000024"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000025"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000026"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000027"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000028"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000003"), new Guid("00000000-0000-7000-8003-000000000002") },
                    { new Guid("00000000-0000-7000-8002-000000000008"), new Guid("00000000-0000-7000-8003-000000000002") },
                    { new Guid("00000000-0000-7000-8002-000000000010"), new Guid("00000000-0000-7000-8003-000000000002") },
                    { new Guid("00000000-0000-7000-8002-000000000013"), new Guid("00000000-0000-7000-8003-000000000002") },
                    { new Guid("00000000-0000-7000-8002-000000000014"), new Guid("00000000-0000-7000-8003-000000000002") },
                    { new Guid("00000000-0000-7000-8002-000000000016"), new Guid("00000000-0000-7000-8003-000000000002") },
                    { new Guid("00000000-0000-7000-8002-000000000018"), new Guid("00000000-0000-7000-8003-000000000002") },
                    { new Guid("00000000-0000-7000-8002-000000000022"), new Guid("00000000-0000-7000-8003-000000000002") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_permisos_codigo",
                table: "permisos",
                column: "codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_reemplazado_por_id",
                table: "refresh_tokens",
                column: "reemplazado_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_token_hash",
                table: "refresh_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_usuario_id_revocado_en",
                table: "refresh_tokens",
                columns: new[] { "usuario_id", "revocado_en" });

            migrationBuilder.CreateIndex(
                name: "ix_rol_permisos_permiso_id",
                table: "rol_permisos",
                column: "permiso_id");

            migrationBuilder.CreateIndex(
                name: "ix_roles_tenant_id_codigo",
                table: "roles",
                columns: new[] { "tenant_id", "codigo" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_usuario_roles_rol_id",
                table: "usuario_roles",
                column: "rol_id");

            migrationBuilder.CreateIndex(
                name: "ix_usuarios_email",
                table: "usuarios",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_usuarios_tenant_id",
                table: "usuarios",
                column: "tenant_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "refresh_tokens");

            migrationBuilder.DropTable(
                name: "rol_permisos");

            migrationBuilder.DropTable(
                name: "usuario_roles");

            migrationBuilder.DropTable(
                name: "permisos");

            migrationBuilder.DropTable(
                name: "roles");

            migrationBuilder.DropTable(
                name: "usuarios");
        }
    }
}
