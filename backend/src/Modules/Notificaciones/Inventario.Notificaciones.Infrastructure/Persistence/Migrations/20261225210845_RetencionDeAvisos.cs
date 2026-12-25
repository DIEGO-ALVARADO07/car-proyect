using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Notificaciones.Infrastructure.Persistence.Migrations
{
    /// <summary>D-40: borra los avisos de más de 6 meses y sus envíos por push o WhatsApp.</summary>
    /// <remarks>
    /// La API sigue sin permiso para borrar estas tablas: solo llama la función, que tiene el plazo escrito
    /// adentro. El gasto de WhatsApp de cada mes (uso_whatsapp_mensual) y la gestión de cobro no se tocan.
    /// </remarks>
    public partial class RetencionDeAvisos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION app_borrar_avisos_viejos(maximo int) RETURNS int
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                DECLARE
                    viejos uuid[];
                BEGIN
                    viejos := ARRAY(
                        SELECT n.id FROM notificaciones n
                         WHERE n.creado_en < now() - interval '6 months'
                           -- Lo que aún está en la cola no se pierde.
                           AND NOT EXISTS (SELECT 1 FROM envios_notificacion e
                                            WHERE e.notificacion_id = n.id AND e.estado = 'pendiente')
                           -- "Crédito vencido" avisa una vez por cuota y lo recuerda con este registro: si se
                           -- borra con el crédito abierto, se vuelve a avisar lo mismo.
                           AND NOT (n.clave IS NOT NULL AND n.entidad_tipo = 'credito'
                                    AND EXISTS (SELECT 1 FROM creditos c WHERE c.id = n.entidad_id AND c.estado = 'al_dia'))
                         ORDER BY n.creado_en LIMIT maximo FOR UPDATE OF n SKIP LOCKED);
                    DELETE FROM envios_notificacion WHERE notificacion_id = ANY(viejos);
                    DELETE FROM notificaciones WHERE id = ANY(viejos);
                    RETURN cardinality(viejos);
                END $$;

                REVOKE ALL ON FUNCTION app_borrar_avisos_viejos(int) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION app_borrar_avisos_viejos(int) TO inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION app_borrar_avisos_viejos(int);");
        }
    }
}
