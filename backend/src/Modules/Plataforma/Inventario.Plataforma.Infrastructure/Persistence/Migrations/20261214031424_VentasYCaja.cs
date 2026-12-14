using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Inventario.Plataforma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VentasYCaja : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "configuraciones_empresa",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    permitir_stock_negativo = table.Column<bool>(type: "boolean", nullable: false),
                    actualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_configuraciones_empresa", x => x.tenant_id);
                    table.ForeignKey(
                        name: "fk_configuraciones_empresa_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_configuraciones_empresa_usuarios_actualizado_por",
                        column: x => x.actualizado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "consecutivos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tipo_documento = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    prefijo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    siguiente_numero = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_consecutivos", x => x.id);
                    table.CheckConstraint("ck_consecutivos_siguiente_numero", "siguiente_numero > 0");
                    table.CheckConstraint("ck_consecutivos_tipo_documento", "tipo_documento IN ('venta','orden_compra','devolucion','abono','conteo')");
                    table.ForeignKey(
                        name: "fk_consecutivos_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_consecutivos_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "valores_uvt",
                columns: table => new
                {
                    anio = table.Column<int>(type: "integer", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_valores_uvt", x => x.anio);
                    table.CheckConstraint("ck_valores_uvt_valor", "valor > 0");
                });

            migrationBuilder.InsertData(
                table: "permisos",
                columns: new[] { "id", "codigo", "descripcion", "modulo" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8002-000000000029"), "empresa.configurar", "Configurar las reglas del negocio (stock negativo, ventas)", "Plataforma" },
                    { new Guid("00000000-0000-7000-8002-000000000030"), "ventas.descuento_libre", "Dar descuentos sin el tope de porcentaje del vendedor", "Ventas" }
                });

            migrationBuilder.InsertData(
                table: "valores_uvt",
                columns: new[] { "anio", "actualizado_en", "valor" },
                values: new object[] { 2026, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 52374m });

            migrationBuilder.InsertData(
                table: "rol_permisos",
                columns: new[] { "permiso_id", "rol_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8002-000000000029"), new Guid("00000000-0000-7000-8003-000000000001") },
                    { new Guid("00000000-0000-7000-8002-000000000030"), new Guid("00000000-0000-7000-8003-000000000001") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_configuraciones_empresa_actualizado_por",
                table: "configuraciones_empresa",
                column: "actualizado_por");

            migrationBuilder.CreateIndex(
                name: "ix_consecutivos_sucursal_id",
                table: "consecutivos",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_consecutivos_tenant_id_sucursal_id_tipo_documento",
                table: "consecutivos",
                columns: new[] { "tenant_id", "sucursal_id", "tipo_documento" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            // --- Escrito a mano ---
            // Configuración y consecutivos son de cada empresa: Row Level Security como las demás tablas.
            foreach (var tabla in new[] { "configuraciones_empresa", "consecutivos" })
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    """);
            }

            // Un consecutivo nunca se borra (RN-17: sin saltos). La UVT es global: la API la lee y
            // el Super Admin la registra o corrige, pero no la borra.
            migrationBuilder.Sql("""
                REVOKE DELETE ON consecutivos, valores_uvt FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "configuraciones_empresa");

            migrationBuilder.DropTable(
                name: "consecutivos");

            migrationBuilder.DropTable(
                name: "valores_uvt");

            migrationBuilder.DeleteData(
                table: "rol_permisos",
                keyColumns: new[] { "permiso_id", "rol_id" },
                keyValues: new object[] { new Guid("00000000-0000-7000-8002-000000000029"), new Guid("00000000-0000-7000-8003-000000000001") });

            migrationBuilder.DeleteData(
                table: "rol_permisos",
                keyColumns: new[] { "permiso_id", "rol_id" },
                keyValues: new object[] { new Guid("00000000-0000-7000-8002-000000000030"), new Guid("00000000-0000-7000-8003-000000000001") });

            migrationBuilder.DeleteData(
                table: "permisos",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8002-000000000029"));

            migrationBuilder.DeleteData(
                table: "permisos",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8002-000000000030"));
        }
    }
}
