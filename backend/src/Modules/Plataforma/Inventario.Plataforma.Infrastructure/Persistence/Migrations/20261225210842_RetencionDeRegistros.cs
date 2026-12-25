using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Plataforma.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// D-40: borra los accesos vencidos (30 días) y la auditoría vieja (5 años).
    /// </summary>
    /// <remarks>
    /// La API sigue sin permiso para borrar estas tablas: solo puede llamar funciones con el plazo escrito
    /// adentro y con la hora de la base. Aunque alguien tome la API, no puede borrar la auditoría reciente.
    /// </remarks>
    public partial class RetencionDeRegistros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                -- La auditoría se escribe en orden de fecha: un índice BRIN pesa muy poco y evita leerla
                -- completa cada día para buscar lo de hace cinco años.
                CREATE INDEX ix_auditoria_fecha_antigua ON auditoria USING brin (fecha);

                CREATE FUNCTION app_borrar_auditoria_vieja(maximo int) RETURNS int
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                DECLARE
                    borrados int;
                BEGIN
                    DELETE FROM auditoria WHERE id IN (
                        SELECT a.id FROM auditoria a WHERE a.fecha < now() - interval '5 years'
                         LIMIT maximo FOR UPDATE SKIP LOCKED);
                    GET DIAGNOSTICS borrados = ROW_COUNT;
                    RETURN borrados;
                END $$;

                -- Sesiones (refresh_tokens) y enlaces de invitación o recuperación (tokens_cuenta).
                CREATE FUNCTION app_borrar_accesos_vencidos(maximo int) RETURNS int
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                DECLARE
                    limite   timestamptz := now() - interval '30 days';
                    sesiones uuid[];
                    enlaces  int;
                BEGIN
                    sesiones := ARRAY(
                        SELECT t.id FROM refresh_tokens t WHERE t.expira_en < limite
                         ORDER BY t.expira_en LIMIT maximo FOR UPDATE SKIP LOCKED);
                    -- Cada sesión apunta a la que la reemplazó: si queda una que apunta a una borrada, se suelta.
                    UPDATE refresh_tokens SET reemplazado_por_id = NULL
                     WHERE reemplazado_por_id = ANY(sesiones) AND id <> ALL(sesiones);
                    DELETE FROM refresh_tokens WHERE id = ANY(sesiones);

                    DELETE FROM tokens_cuenta WHERE id IN (
                        SELECT t.id FROM tokens_cuenta t WHERE t.expira_en < limite
                         LIMIT maximo FOR UPDATE SKIP LOCKED);
                    GET DIAGNOSTICS enlaces = ROW_COUNT;
                    RETURN cardinality(sesiones) + enlaces;
                END $$;

                REVOKE ALL ON FUNCTION app_borrar_auditoria_vieja(int) FROM PUBLIC;
                REVOKE ALL ON FUNCTION app_borrar_accesos_vencidos(int) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION app_borrar_auditoria_vieja(int) TO inventario_app;
                GRANT EXECUTE ON FUNCTION app_borrar_accesos_vencidos(int) TO inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION app_borrar_auditoria_vieja(int);
                DROP FUNCTION app_borrar_accesos_vencidos(int);
                DROP INDEX ix_auditoria_fecha_antigua;
                """);
        }
    }
}
