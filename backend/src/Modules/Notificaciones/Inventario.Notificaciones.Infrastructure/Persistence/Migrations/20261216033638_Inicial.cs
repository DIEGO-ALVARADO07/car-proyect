using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Inventario.Notificaciones.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dispositivos_usuario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_fcm = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    plataforma = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    ultimo_uso = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dispositivos_usuario", x => x.id);
                    table.CheckConstraint("ck_dispositivos_usuario_plataforma", "plataforma IN ('android','web','ios')");
                });

            migrationBuilder.CreateTable(
                name: "eventos_notificacion",
                columns: table => new
                {
                    codigo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    destinatario_defecto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    canal_inapp_defecto = table.Column<bool>(type: "boolean", nullable: false),
                    canal_push_defecto = table.Column<bool>(type: "boolean", nullable: false),
                    canal_whatsapp_defecto = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_eventos_notificacion", x => x.codigo);
                    table.CheckConstraint("ck_eventos_notificacion_destinatario", "destinatario_defecto IN ('dueno','vendedores','responsable','solicitante','cliente','todos')");
                });

            migrationBuilder.CreateTable(
                name: "horarios_silencio",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    desde = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    hasta = table.Column<TimeOnly>(type: "time without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_horarios_silencio", x => x.id);
                    table.CheckConstraint("ck_horarios_silencio_horas", "desde <> hasta");
                });

            migrationBuilder.CreateTable(
                name: "uso_whatsapp_mensual",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    periodo = table.Column<DateOnly>(type: "date", nullable: false),
                    mensajes_enviados = table.Column<int>(type: "integer", nullable: false),
                    costo_usd = table.Column<decimal>(type: "numeric(12,5)", precision: 12, scale: 5, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_uso_whatsapp_mensual", x => x.id);
                    table.CheckConstraint("ck_uso_whatsapp_mensual_periodo", "extract(day from periodo) = 1");
                });

            migrationBuilder.CreateTable(
                name: "notificaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    evento_codigo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    titulo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    mensaje = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    entidad_tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    entidad_id = table.Column<Guid>(type: "uuid", nullable: true),
                    clave = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    leida = table.Column<bool>(type: "boolean", nullable: false),
                    leida_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notificaciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_notificaciones_eventos_notificacion_evento_codigo",
                        column: x => x.evento_codigo,
                        principalTable: "eventos_notificacion",
                        principalColumn: "codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "preferencias_notificacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    evento_codigo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    recibir_push = table.Column<bool>(type: "boolean", nullable: false),
                    recibir_whatsapp = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_preferencias_notificacion", x => x.id);
                    table.ForeignKey(
                        name: "fk_preferencias_notificacion_eventos_notificacion_evento_codigo",
                        column: x => x.evento_codigo,
                        principalTable: "eventos_notificacion",
                        principalColumn: "codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reglas_notificacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    evento_codigo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    canal_inapp = table.Column<bool>(type: "boolean", nullable: false),
                    canal_push = table.Column<bool>(type: "boolean", nullable: false),
                    canal_whatsapp = table.Column<bool>(type: "boolean", nullable: false),
                    parametros = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    activa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reglas_notificacion", x => x.id);
                    table.ForeignKey(
                        name: "fk_reglas_notificacion_eventos_notificacion_evento_codigo",
                        column: x => x.evento_codigo,
                        principalTable: "eventos_notificacion",
                        principalColumn: "codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "envios_notificacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notificacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    canal = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    destino = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    dispositivo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proveedor_mensaje_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    estado = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    intentos = table.Column<short>(type: "smallint", nullable: false),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    costo_usd = table.Column<decimal>(type: "numeric(10,5)", precision: 10, scale: 5, nullable: true),
                    programado_para = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    enviado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_envios_notificacion", x => x.id);
                    table.CheckConstraint("ck_envios_notificacion_canal", "canal IN ('push','whatsapp')");
                    table.CheckConstraint("ck_envios_notificacion_estado", "estado IN ('pendiente','enviado','entregado','leido','fallido','omitido')");
                    table.ForeignKey(
                        name: "fk_envios_notificacion_dispositivos_usuario_dispositivo_id",
                        column: x => x.dispositivo_id,
                        principalTable: "dispositivos_usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_envios_notificacion_notificaciones_notificacion_id",
                        column: x => x.notificacion_id,
                        principalTable: "notificaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "eventos_notificacion",
                columns: new[] { "codigo", "canal_inapp_defecto", "canal_push_defecto", "canal_whatsapp_defecto", "descripcion", "destinatario_defecto", "nombre" },
                values: new object[,]
                {
                    { "CALENDARIO_MODIFICADO", true, true, false, null, "vendedores", "Cambio en fecha de pago o recibo" },
                    { "CIERRE_CAJA_DIFERENCIA", true, true, false, null, "dueno", "Cierre de caja con diferencia" },
                    { "CREDITO_NUEVO", true, true, false, null, "dueno", "Nueva venta a crédito" },
                    { "CREDITO_POR_APROBAR", true, true, false, "El Dueño aprueba o rechaza desde la notificación", "dueno", "Primer crédito de un cliente por aprobar" },
                    { "CREDITO_SOLICITUD_RESUELTA", true, true, false, "Le llega al vendedor que la pidió", "solicitante", "Solicitud de crédito aprobada o rechazada" },
                    { "CREDITO_VENCIDO", true, true, false, "Para hacer seguimiento de cobro", "responsable", "Crédito de cliente vencido" },
                    { "DIA_SIN_GANANCIA", true, false, true, "Utilidad <= 0 o margen bajo el umbral", "dueno", "Día sin ganancia" },
                    { "IMPORTACION_PENDIENTES", true, true, false, null, "dueno", "Productos pendientes por completar" },
                    { "PAGO_PROXIMO", true, true, true, "N días antes (días de aviso de la obligación)", "dueno", "Pago del negocio próximo a vencer" },
                    { "PAGO_VENCIDO", true, true, true, null, "dueno", "Pago del negocio vencido" },
                    { "PRODUCTO_MODIFICADO", true, true, false, "Precio, nombre o estado", "vendedores", "Cambio en un producto" },
                    { "RECORDATORIO_PAGO_CLIENTE", false, false, true, "WhatsApp al cliente final; sin link de pago; respeta Ley 2300", "cliente", "Recordatorio informativo de pago al cliente" },
                    { "RESUMEN_PERIODICO", true, false, true, "Semanal y/o mensual", "dueno", "Resumen económico periódico" },
                    { "STOCK_BAJO", true, true, false, "Agrupado, máximo uno cada X horas", "dueno", "Productos bajo stock mínimo" },
                    { "TOPE_WHATSAPP", true, true, false, "Al 80 % y al 100 % del tope del plan (RF-NOT-06)", "dueno", "Tope mensual de WhatsApp" },
                    { "VENTA_ANULADA", true, true, false, null, "dueno", "Venta anulada o devolución" },
                    { "VENTA_REGISTRADA", true, true, false, "Vendedor, total y forma de pago", "dueno", "Venta realizada" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_dispositivos_usuario_token_fcm",
                table: "dispositivos_usuario",
                column: "token_fcm",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dispositivos_usuario_usuario_id_activo",
                table: "dispositivos_usuario",
                columns: new[] { "usuario_id", "activo" });

            migrationBuilder.CreateIndex(
                name: "ix_envios_notificacion_cola",
                table: "envios_notificacion",
                columns: new[] { "estado", "programado_para" });

            migrationBuilder.CreateIndex(
                name: "ix_envios_notificacion_dispositivo_id",
                table: "envios_notificacion",
                column: "dispositivo_id");

            migrationBuilder.CreateIndex(
                name: "ix_envios_notificacion_notificacion_id",
                table: "envios_notificacion",
                column: "notificacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_envios_notificacion_tenant_id_creado_en",
                table: "envios_notificacion",
                columns: new[] { "tenant_id", "creado_en" });

            migrationBuilder.CreateIndex(
                name: "ix_horarios_silencio_usuario_id",
                table: "horarios_silencio",
                column: "usuario_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notificaciones_evento_codigo",
                table: "notificaciones",
                column: "evento_codigo");

            migrationBuilder.CreateIndex(
                name: "ix_notificaciones_usuario",
                table: "notificaciones",
                columns: new[] { "usuario_id", "leida", "creado_en" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ux_notificaciones_clave",
                table: "notificaciones",
                columns: new[] { "usuario_id", "evento_codigo", "clave" },
                unique: true,
                filter: "clave IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_preferencias_notificacion_evento_codigo",
                table: "preferencias_notificacion",
                column: "evento_codigo");

            migrationBuilder.CreateIndex(
                name: "ix_preferencias_notificacion_usuario_id_evento_codigo",
                table: "preferencias_notificacion",
                columns: new[] { "usuario_id", "evento_codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reglas_notificacion_evento_codigo",
                table: "reglas_notificacion",
                column: "evento_codigo");

            migrationBuilder.CreateIndex(
                name: "ix_reglas_notificacion_tenant_id_evento_codigo",
                table: "reglas_notificacion",
                columns: new[] { "tenant_id", "evento_codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_uso_whatsapp_mensual_tenant_id_periodo",
                table: "uso_whatsapp_mensual",
                columns: new[] { "tenant_id", "periodo" },
                unique: true);

            // --- Escrito a mano (requiere Plataforma ya migrada: tenants, usuarios y funciones de RLS) ---
            foreach (var tabla in new[]
            {
                "reglas_notificacion", "preferencias_notificacion", "horarios_silencio", "dispositivos_usuario",
                "notificaciones", "envios_notificacion", "uso_whatsapp_mensual",
            })
            {
                migrationBuilder.AddForeignKey(
                    name: $"fk_{tabla}_tenants_tenant_id", table: tabla, column: "tenant_id",
                    principalTable: "tenants", principalColumn: "id", onDelete: ReferentialAction.Restrict);
                // dispositivos, notificaciones y envíos pueden ser de la plataforma (tenant_id NULL, Super Admin):
                // esas filas solo se ven con el acceso de sistema.
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    """);
            }
            foreach (var tabla in new[] { "preferencias_notificacion", "horarios_silencio", "dispositivos_usuario", "notificaciones" })
            {
                migrationBuilder.AddForeignKey(
                    name: $"fk_{tabla}_usuarios_usuario_id", table: tabla, column: "usuario_id",
                    principalTable: "usuarios", principalColumn: "id", onDelete: ReferentialAction.Restrict);
            }

            // El catálogo de eventos es global y de solo lectura para la app; la campanita, los envíos y el uso
            // de WhatsApp son historia (no se borran).
            migrationBuilder.Sql("""
                REVOKE INSERT, UPDATE, DELETE ON eventos_notificacion FROM inventario_app;
                REVOKE DELETE ON notificaciones, envios_notificacion, uso_whatsapp_mensual, reglas_notificacion FROM inventario_app;
                REVOKE INSERT, UPDATE, DELETE ON __ef_migraciones_notificaciones FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "envios_notificacion");

            migrationBuilder.DropTable(
                name: "horarios_silencio");

            migrationBuilder.DropTable(
                name: "preferencias_notificacion");

            migrationBuilder.DropTable(
                name: "reglas_notificacion");

            migrationBuilder.DropTable(
                name: "uso_whatsapp_mensual");

            migrationBuilder.DropTable(
                name: "dispositivos_usuario");

            migrationBuilder.DropTable(
                name: "notificaciones");

            migrationBuilder.DropTable(
                name: "eventos_notificacion");
        }
    }
}
