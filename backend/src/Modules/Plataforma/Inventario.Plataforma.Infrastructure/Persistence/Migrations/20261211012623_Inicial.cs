using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Inventario.Plataforma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "planes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    precio_mensual = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    max_usuarios = table.Column<int>(type: "integer", nullable: true),
                    max_sucursales = table.Column<int>(type: "integer", nullable: true),
                    max_productos = table.Column<int>(type: "integer", nullable: true),
                    max_whatsapp_mes = table.Column<int>(type: "integer", nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_planes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "plantillas_industria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    descripcion = table.Column<string>(type: "text", nullable: true),
                    usa_compatibilidad = table.Column<bool>(type: "boolean", nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plantillas_industria", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre_comercial = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    razon_social = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    nit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plantilla_industria_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    email_contacto = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    telefono_contacto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    zona_horaria = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    moneda = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    fecha_vencimiento_plan = table.Column<DateOnly>(type: "date", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenants", x => x.id);
                    table.CheckConstraint("ck_tenants_estado", "estado IN ('activo','suspendido','cancelado')");
                    table.ForeignKey(
                        name: "fk_tenants_planes_plan_id",
                        column: x => x.plan_id,
                        principalTable: "planes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tenants_plantillas_industria_plantilla_industria_id",
                        column: x => x.plantilla_industria_id,
                        principalTable: "plantillas_industria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sucursales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ciudad = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    telefono = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    es_principal = table.Column<bool>(type: "boolean", nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sucursales", x => x.id);
                    table.ForeignKey(
                        name: "fk_sucursales_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "planes",
                columns: new[] { "id", "activo", "codigo", "creado_en", "max_productos", "max_sucursales", "max_usuarios", "max_whatsapp_mes", "nombre", "precio_mensual" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-000000000001"), true, "BASICO", new DateTimeOffset(new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 3000, 1, 3, 60, "Básico", 0m },
                    { new Guid("00000000-0000-7000-8000-000000000002"), true, "PRO", new DateTimeOffset(new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 20000, 3, 10, 300, "Pro", 0m }
                });

            migrationBuilder.InsertData(
                table: "plantillas_industria",
                columns: new[] { "id", "activa", "codigo", "creado_en", "descripcion", "nombre", "usa_compatibilidad" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8001-000000000001"), true, "REPUESTOS_AUTO", new DateTimeOffset(new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Almacenes de repuestos para carro y moto", "Repuestos automotrices", true },
                    { new Guid("00000000-0000-7000-8001-000000000002"), true, "GENERICO", new DateTimeOffset(new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Plantilla base sin atributos especiales", "Comercio general", false }
                });

            migrationBuilder.CreateIndex(
                name: "ix_planes_codigo",
                table: "planes",
                column: "codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_plantillas_industria_codigo",
                table: "plantillas_industria",
                column: "codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sucursales_tenant_id_nombre",
                table: "sucursales",
                columns: new[] { "tenant_id", "nombre" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_sucursales_principal",
                table: "sucursales",
                column: "tenant_id",
                unique: true,
                filter: "es_principal");

            migrationBuilder.CreateIndex(
                name: "ix_tenants_plan_id",
                table: "tenants",
                column: "plan_id");

            migrationBuilder.CreateIndex(
                name: "ix_tenants_plantilla_industria_id",
                table: "tenants",
                column: "plantilla_industria_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sucursales");

            migrationBuilder.DropTable(
                name: "tenants");

            migrationBuilder.DropTable(
                name: "planes");

            migrationBuilder.DropTable(
                name: "plantillas_industria");
        }
    }
}
