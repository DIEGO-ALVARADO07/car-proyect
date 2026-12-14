using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Caja.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cajas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cajas", x => x.id);
                    table.ForeignKey(
                        name: "fk_cajas_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cajas_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sesiones_caja",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    caja_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    abierta_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    monto_apertura = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    cerrada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cerrada_por = table.Column<Guid>(type: "uuid", nullable: true),
                    efectivo_esperado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    efectivo_contado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    diferencia = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    justificacion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sesiones_caja", x => x.id);
                    table.CheckConstraint("ck_sesiones_caja_cierre", "estado = 'abierta' OR (cerrada_en IS NOT NULL AND efectivo_contado IS NOT NULL AND efectivo_esperado IS NOT NULL)");
                    table.CheckConstraint("ck_sesiones_caja_estado", "estado IN ('abierta','cerrada')");
                    table.CheckConstraint("ck_sesiones_caja_monto_apertura", "monto_apertura >= 0");
                    table.ForeignKey(
                        name: "fk_sesiones_caja_cajas_caja_id",
                        column: x => x.caja_id,
                        principalTable: "cajas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sesiones_caja_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sesiones_caja_usuarios_cerrada_por",
                        column: x => x.cerrada_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sesiones_caja_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movimientos_caja",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sesion_caja_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    metodo_pago = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    documento_tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    documento_id = table.Column<Guid>(type: "uuid", nullable: true),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_movimientos_caja", x => x.id);
                    table.CheckConstraint("ck_movimientos_caja_metodo_pago", "metodo_pago IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro')");
                    table.CheckConstraint("ck_movimientos_caja_tipo", "tipo IN ('venta','abono','gasto','ingreso_otro','retiro','anulacion')");
                    table.CheckConstraint("ck_movimientos_caja_valor", "valor <> 0");
                    table.ForeignKey(
                        name: "fk_movimientos_caja_sesiones_sesion_caja_id",
                        column: x => x.sesion_caja_id,
                        principalTable: "sesiones_caja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_movimientos_caja_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cajas_sucursal_id_usuario_id",
                table: "cajas",
                columns: new[] { "sucursal_id", "usuario_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cajas_tenant_id_sucursal_id",
                table: "cajas",
                columns: new[] { "tenant_id", "sucursal_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cajas_usuario_id",
                table: "cajas",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_caja_documento_tipo_documento_id",
                table: "movimientos_caja",
                columns: new[] { "documento_tipo", "documento_id" });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_caja_sesion_caja_id_fecha",
                table: "movimientos_caja",
                columns: new[] { "sesion_caja_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_caja_usuario_id",
                table: "movimientos_caja",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_sesiones_caja_cerrada_por",
                table: "sesiones_caja",
                column: "cerrada_por");

            migrationBuilder.CreateIndex(
                name: "ix_sesiones_caja_sucursal_id",
                table: "sesiones_caja",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_sesiones_caja_tenant_id_abierta_en",
                table: "sesiones_caja",
                columns: new[] { "tenant_id", "abierta_en" });

            migrationBuilder.CreateIndex(
                name: "ux_sesion_abierta_por_caja",
                table: "sesiones_caja",
                column: "caja_id",
                unique: true,
                filter: "estado = 'abierta'");

            migrationBuilder.CreateIndex(
                name: "ux_sesion_abierta_por_usuario",
                table: "sesiones_caja",
                column: "usuario_id",
                unique: true,
                filter: "estado = 'abierta'");

            // --- Escrito a mano (requiere Plataforma ya migrada) ---
            foreach (var tabla in new[] { "cajas", "sesiones_caja", "movimientos_caja" })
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

            // El libro de caja no se edita ni se borra (un error se corrige con otro movimiento);
            // cajas y sesiones cambian de estado, pero no se borran.
            migrationBuilder.Sql("""
                REVOKE UPDATE, DELETE ON movimientos_caja FROM inventario_app;
                REVOKE DELETE ON cajas, sesiones_caja FROM inventario_app;
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_caja FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "movimientos_caja");

            migrationBuilder.DropTable(
                name: "sesiones_caja");

            migrationBuilder.DropTable(
                name: "cajas");
        }
    }
}
