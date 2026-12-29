using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Importacion.Infrastructure.Persistence.Migrations
{
    /// <summary>D-44: eliminar una importación (con 15 días para reactivarla) y deshacer una que ya se guardó.</summary>
    /// <remarks>
    /// La API sigue sin permiso para borrar importaciones, kardex, existencias ni historial de precios: solo
    /// llama estas funciones, que tienen adentro la regla de qué se puede borrar.
    /// </remarks>
    public partial class EliminarYDeshacer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "eliminada_en",
                table: "importaciones_inventario",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "eliminada_por",
                table: "importaciones_inventario",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_importaciones_inventario_eliminada_en",
                table: "importaciones_inventario",
                column: "eliminada_en",
                filter: "eliminada_en IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_importacion_filas_producto_existente_id",
                table: "importacion_filas",
                column: "producto_existente_id",
                filter: "producto_existente_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_importacion_filas_producto_id",
                table: "importacion_filas",
                column: "producto_id",
                filter: "producto_id IS NOT NULL");

            // Escrita a mano: usuarios es de Plataforma.
            migrationBuilder.AddForeignKey(
                name: "fk_importaciones_inventario_usuarios_eliminada_por", table: "importaciones_inventario",
                column: "eliminada_por", principalTable: "usuarios", principalColumn: "id", onDelete: ReferentialAction.Restrict);

            // En plpgsql: las tablas de ventas y compras se crean después de esta migración en una base nueva.
            migrationBuilder.Sql("""
                CREATE FUNCTION app_productos_de_importacion(p_importacion uuid)
                RETURNS TABLE (producto_id uuid, referencia varchar, nombre varchar, motivo text, editado boolean)
                LANGUAGE plpgsql STABLE SET search_path = public, pg_temp AS $$
                #variable_conflict use_column
                BEGIN
                    RETURN QUERY
                    WITH en_solicitudes AS (
                        -- El carrito de una solicitud de crédito es texto: no hay llave que proteja al producto.
                        SELECT DISTINCT (l.linea ->> 'productoId')::uuid AS id
                          FROM solicitudes_credito s CROSS JOIN LATERAL jsonb_array_elements(s.carrito -> 'lineas') AS l (linea)
                         WHERE s.tenant_id = (SELECT x.tenant_id FROM importaciones_inventario x WHERE x.id = p_importacion))
                    SELECT p.id, p.referencia, p.nombre,
                           CASE
                               WHEN EXISTS (SELECT 1 FROM venta_detalles d WHERE d.producto_id = p.id)
                                 OR EXISTS (SELECT 1 FROM devolucion_detalles d WHERE d.producto_id = p.id) THEN 'ventas'
                               WHEN EXISTS (SELECT 1 FROM en_solicitudes s WHERE s.id = p.id) THEN 'solicitudes'
                               WHEN EXISTS (SELECT 1 FROM orden_compra_detalles d WHERE d.producto_id = p.id)
                                 OR EXISTS (SELECT 1 FROM recepcion_detalles d WHERE d.producto_id = p.id) THEN 'compras'
                               WHEN EXISTS (SELECT 1 FROM conteo_detalles d WHERE d.producto_id = p.id) THEN 'conteos'
                               WHEN EXISTS (SELECT 1 FROM movimientos_inventario m
                                             WHERE m.producto_id = p.id
                                               AND (m.documento_tipo IS DISTINCT FROM 'importacion' OR m.documento_id IS DISTINCT FROM i.id)) THEN 'movimientos'
                               WHEN EXISTS (SELECT 1 FROM importacion_filas o
                                             WHERE o.producto_id = p.id AND o.importacion_id <> i.id) THEN 'otra_importacion'
                           END,
                           coalesce(p.actualizado_en > i.procesada_en, false)
                      FROM importaciones_inventario i
                      JOIN importacion_filas f ON f.importacion_id = i.id
                      JOIN productos p ON p.id = f.producto_id AND p.tenant_id = i.tenant_id
                     WHERE i.id = p_importacion AND i.estado = 'procesada' AND i.eliminada_en IS NULL
                       AND (app_es_bypass() OR i.tenant_id = app_tenant_actual())
                       -- Los que solo actualizó ya existían antes: no son de esta importación.
                       AND f.procesada AND f.accion_duplicado IS DISTINCT FROM 'actualizar';
                END $$;

                CREATE FUNCTION app_retirar_productos_de_importacion(p_importacion uuid) RETURNS int
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                DECLARE
                    tomados uuid[];
                    existencias_tomadas uuid[];
                    sobran uuid[];
                BEGIN
                    -- Se reservan para que nadie los venda ni los compre mientras se borran. SKIP LOCKED: si alguien
                    -- los está usando en este instante, se conservan en vez de esperar (y sin bloqueos cruzados).
                    tomados := ARRAY(
                        SELECT p.id FROM productos p
                         WHERE p.id IN (SELECT c.producto_id FROM app_productos_de_importacion(p_importacion) c WHERE c.motivo IS NULL)
                           FOR UPDATE SKIP LOCKED);
                    existencias_tomadas := ARRAY(
                        SELECT e.id FROM existencias e WHERE e.producto_id = ANY(tomados) FOR UPDATE SKIP LOCKED);

                    -- Con la reserva hecha se vuelve a mirar: una venta pudo terminar justo antes.
                    sobran := ARRAY(
                        SELECT c.producto_id FROM app_productos_de_importacion(p_importacion) c
                         WHERE c.motivo IS NULL AND c.producto_id = ANY(tomados)
                        EXCEPT
                        SELECT e.producto_id FROM existencias e
                         WHERE e.producto_id = ANY(tomados) AND e.id <> ALL(existencias_tomadas));

                    UPDATE importacion_filas SET producto_id = NULL WHERE producto_id = ANY(sobran);
                    UPDATE importacion_filas SET producto_existente_id = NULL WHERE producto_existente_id = ANY(sobran);
                    DELETE FROM movimientos_inventario WHERE producto_id = ANY(sobran);
                    DELETE FROM existencias WHERE producto_id = ANY(sobran);
                    DELETE FROM historial_precios WHERE producto_id = ANY(sobran);
                    DELETE FROM productos WHERE id = ANY(sobran);
                    RETURN cardinality(sobran);
                END $$;

                CREATE FUNCTION app_borrar_importaciones_eliminadas(maximo int) RETURNS int
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                DECLARE
                    viejas uuid[];
                BEGIN
                    -- De a pocas: cada una puede traer 20.000 filas.
                    viejas := ARRAY(
                        SELECT i.id FROM importaciones_inventario i
                         WHERE i.eliminada_en < now() - interval '15 days'
                         ORDER BY i.eliminada_en LIMIT least(maximo, 10) FOR UPDATE SKIP LOCKED);
                    DELETE FROM importacion_filas WHERE importacion_id = ANY(viejas);
                    DELETE FROM importaciones_inventario WHERE id = ANY(viejas);
                    RETURN cardinality(viejas);
                END $$;

                REVOKE ALL ON FUNCTION app_productos_de_importacion(uuid) FROM PUBLIC;
                REVOKE ALL ON FUNCTION app_retirar_productos_de_importacion(uuid) FROM PUBLIC;
                REVOKE ALL ON FUNCTION app_borrar_importaciones_eliminadas(int) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION app_productos_de_importacion(uuid) TO inventario_app;
                GRANT EXECUTE ON FUNCTION app_retirar_productos_de_importacion(uuid) TO inventario_app;
                GRANT EXECUTE ON FUNCTION app_borrar_importaciones_eliminadas(int) TO inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION app_borrar_importaciones_eliminadas(int);
                DROP FUNCTION app_retirar_productos_de_importacion(uuid);
                DROP FUNCTION app_productos_de_importacion(uuid);
                """);
            migrationBuilder.DropForeignKey(name: "fk_importaciones_inventario_usuarios_eliminada_por", table: "importaciones_inventario");

            migrationBuilder.DropIndex(
                name: "ix_importaciones_inventario_eliminada_en",
                table: "importaciones_inventario");

            migrationBuilder.DropIndex(
                name: "ix_importacion_filas_producto_existente_id",
                table: "importacion_filas");

            migrationBuilder.DropIndex(
                name: "ix_importacion_filas_producto_id",
                table: "importacion_filas");

            migrationBuilder.DropColumn(
                name: "eliminada_en",
                table: "importaciones_inventario");

            migrationBuilder.DropColumn(
                name: "eliminada_por",
                table: "importaciones_inventario");
        }
    }
}
