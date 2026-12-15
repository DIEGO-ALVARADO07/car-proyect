using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Caja.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Gastos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "categorias_gasto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categorias_gasto", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "gastos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    categoria_gasto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sesion_caja_id = table.Column<Guid>(type: "uuid", nullable: true),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    metodo_pago = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    registrado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gastos", x => x.id);
                    table.CheckConstraint("ck_gastos_estado", "estado IN ('registrado','anulado')");
                    table.CheckConstraint("ck_gastos_metodo_pago", "metodo_pago IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro')");
                    table.CheckConstraint("ck_gastos_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_gastos_categorias_gasto_categoria_gasto_id",
                        column: x => x.categoria_gasto_id,
                        principalTable: "categorias_gasto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gastos_sesiones_sesion_caja_id",
                        column: x => x.sesion_caja_id,
                        principalTable: "sesiones_caja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gastos_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gastos_usuarios_registrado_por",
                        column: x => x.registrado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_categorias_gasto_tenant_id_nombre",
                table: "categorias_gasto",
                columns: new[] { "tenant_id", "nombre" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gastos_categoria_gasto_id",
                table: "gastos",
                column: "categoria_gasto_id");

            migrationBuilder.CreateIndex(
                name: "ix_gastos_registrado_por",
                table: "gastos",
                column: "registrado_por");

            migrationBuilder.CreateIndex(
                name: "ix_gastos_sesion_caja_id",
                table: "gastos",
                column: "sesion_caja_id");

            migrationBuilder.CreateIndex(
                name: "ix_gastos_sucursal_id",
                table: "gastos",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_gastos_tenant_id_categoria_gasto_id",
                table: "gastos",
                columns: new[] { "tenant_id", "categoria_gasto_id" });

            migrationBuilder.CreateIndex(
                name: "ix_gastos_tenant_id_fecha",
                table: "gastos",
                columns: new[] { "tenant_id", "fecha" });

            // --- Escrito a mano ---
            foreach (var tabla in new[] { "categorias_gasto", "gastos" })
            {
                migrationBuilder.AddForeignKey(
                    name: $"fk_{tabla}_tenants_tenant_id", table: tabla, column: "tenant_id",
                    principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    """);
            }

            // Un gasto no se borra (se anula); una categoría tampoco (se desactiva).
            migrationBuilder.Sql("REVOKE DELETE ON categorias_gasto, gastos FROM inventario_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gastos");

            migrationBuilder.DropTable(
                name: "categorias_gasto");
        }
    }
}
