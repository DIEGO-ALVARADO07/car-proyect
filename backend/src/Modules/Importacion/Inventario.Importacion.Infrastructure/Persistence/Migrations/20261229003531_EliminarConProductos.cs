using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Importacion.Infrastructure.Persistence.Migrations
{
    /// <summary>D-44: eliminar una importación se lleva sus productos, y reactivarla los devuelve.</summary>
    /// <remarks>
    /// Los que nadie ha usado se borran y su copia completa queda en importacion_productos_eliminados. Los que ya
    /// tienen ventas, compras u otros movimientos quedan inactivos y sin stock, solo si el Dueño lo confirmó.
    /// </remarks>
    public partial class EliminarConProductos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE importacion_productos_eliminados (
                    producto_id     uuid    PRIMARY KEY,
                    tenant_id       uuid    NOT NULL REFERENCES tenants(id),
                    importacion_id  uuid    NOT NULL REFERENCES importaciones_inventario(id) ON DELETE CASCADE,
                    borrado         boolean NOT NULL,
                    datos           jsonb   NOT NULL
                );
                CREATE INDEX ix_importacion_productos_eliminados_importacion_id ON importacion_productos_eliminados (importacion_id);
                CREATE INDEX ix_importacion_productos_eliminados_tenant_id ON importacion_productos_eliminados (tenant_id);
                COMMENT ON TABLE importacion_productos_eliminados IS 'Copia de los productos que se fueron al eliminar su importación, para poder reactivarla. Se borra con ella a los 15 días (D-44).';
                ALTER TABLE importacion_productos_eliminados ENABLE ROW LEVEL SECURITY;
                CREATE POLICY p_tenant ON importacion_productos_eliminados
                    USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                    WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                -- Solo la usan las funciones de abajo.
                REVOKE ALL ON importacion_productos_eliminados FROM inventario_app;

                -- Borra productos sin uso y todo lo suyo. Interna: decide quien la llama, la API no puede.
                CREATE FUNCTION app_borrar_productos_sin_uso(p_productos uuid[]) RETURNS void
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                BEGIN
                    UPDATE importacion_filas SET producto_id = NULL WHERE producto_id = ANY(p_productos);
                    UPDATE importacion_filas SET producto_existente_id = NULL WHERE producto_existente_id = ANY(p_productos);
                    DELETE FROM movimientos_inventario WHERE producto_id = ANY(p_productos);
                    DELETE FROM existencias WHERE producto_id = ANY(p_productos);
                    DELETE FROM historial_precios WHERE producto_id = ANY(p_productos);
                    DELETE FROM productos WHERE id = ANY(p_productos);
                END $$;

                CREATE FUNCTION app_eliminar_productos_de_importacion(p_importacion uuid, p_usados boolean, p_usuario uuid)
                RETURNS TABLE (borrados int, inactivados int, conservados int)
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                #variable_conflict use_column
                DECLARE
                    creados uuid[] := ARRAY(SELECT c.producto_id FROM app_productos_de_importacion(p_importacion) c);
                    sin_uso uuid[];
                    usados uuid[];
                    nota text;
                BEGIN
                    -- Se reservan en el mismo orden que una venta (producto y luego existencia) y después se mira cuáles
                    -- están en uso: así cuenta la venta que terminó mientras se esperaba.
                    PERFORM 1 FROM productos p WHERE p.id = ANY(creados) ORDER BY p.id FOR UPDATE;
                    PERFORM 1 FROM existencias e WHERE e.producto_id = ANY(creados) ORDER BY e.id FOR UPDATE;
                    SELECT coalesce(array_agg(c.producto_id) FILTER (WHERE c.motivo IS NULL), '{}'),
                           coalesce(array_agg(c.producto_id) FILTER (WHERE c.motivo IS NOT NULL), '{}')
                      INTO sin_uso, usados FROM app_productos_de_importacion(p_importacion) c;

                    INSERT INTO importacion_productos_eliminados (producto_id, tenant_id, importacion_id, borrado, datos)
                    SELECT p.id, p.tenant_id, p_importacion, true, jsonb_build_object(
                               'producto', to_jsonb(p),
                               'filas', (SELECT jsonb_agg(f.id) FROM importacion_filas f WHERE f.producto_id = p.id),
                               'existencias', (SELECT jsonb_agg(to_jsonb(x)) FROM existencias x WHERE x.producto_id = p.id),
                               'movimientos', (SELECT jsonb_agg(to_jsonb(x)) FROM movimientos_inventario x WHERE x.producto_id = p.id),
                               'historial', (SELECT jsonb_agg(to_jsonb(x)) FROM historial_precios x WHERE x.producto_id = p.id),
                               'proveedores', (SELECT jsonb_agg(to_jsonb(x)) FROM producto_proveedores x WHERE x.producto_id = p.id),
                               'compatibilidades', (SELECT jsonb_agg(to_jsonb(x)) FROM compatibilidades_producto x WHERE x.producto_id = p.id))
                      FROM productos p WHERE p.id = ANY(sin_uso);
                    PERFORM app_borrar_productos_sin_uso(sin_uso);

                    IF NOT p_usados THEN
                        RETURN QUERY SELECT cardinality(sin_uso), 0, cardinality(usados);
                        RETURN;
                    END IF;

                    -- Las ventas y compras apuntan a estos: salen del inventario, pero su historia queda.
                    SELECT left('Se eliminó la importación ' || i.nombre_archivo, 200) INTO nota FROM importaciones_inventario i WHERE i.id = p_importacion;
                    INSERT INTO importacion_productos_eliminados (producto_id, tenant_id, importacion_id, borrado, datos)
                    SELECT p.id, p.tenant_id, p_importacion, false, jsonb_build_object(
                               'estado', p.estado,
                               'existencias', (SELECT jsonb_agg(jsonb_build_object('id', e.id, 'cantidad', e.cantidad))
                                                 FROM existencias e WHERE e.producto_id = p.id AND e.cantidad <> 0))
                      FROM productos p WHERE p.id = ANY(usados);
                    INSERT INTO movimientos_inventario (id, tenant_id, sucursal_id, producto_id, tipo, cantidad, costo_unitario,
                                                        saldo_resultante, documento_tipo, documento_id, motivo, usuario_id, fecha)
                    SELECT uuidv7(), e.tenant_id, e.sucursal_id, e.producto_id, 'ajuste_manual', -e.cantidad, p.costo_promedio,
                           0, 'importacion', p_importacion, nota, p_usuario, now()
                      FROM existencias e JOIN productos p ON p.id = e.producto_id
                     WHERE e.producto_id = ANY(usados) AND e.cantidad <> 0;
                    UPDATE existencias SET cantidad = 0, actualizado_en = now() WHERE producto_id = ANY(usados) AND cantidad <> 0;
                    INSERT INTO auditoria (id, tenant_id, usuario_id, accion, entidad, entidad_id, valores_anteriores, valores_nuevos, fecha)
                    SELECT uuidv7(), p.tenant_id, p_usuario, 'estado_inactivo', 'productos', p.id,
                           jsonb_build_object('estado', p.estado), jsonb_build_object('estado', 'inactivo', 'motivo', nota), now()
                      FROM productos p WHERE p.id = ANY(usados) AND p.estado <> 'inactivo';
                    UPDATE productos SET estado = 'inactivo', actualizado_en = now() WHERE id = ANY(usados) AND estado <> 'inactivo';
                    RETURN QUERY SELECT cardinality(sin_uso), cardinality(usados), 0;
                END $$;

                CREATE FUNCTION app_restaurar_productos_de_importacion(p_importacion uuid, p_usuario uuid)
                RETURNS TABLE (restaurados int, sin_restaurar int)
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                #variable_conflict use_column
                DECLARE
                    vuelven uuid[];
                    se_activan uuid[];
                    total int;
                    nota text;
                BEGIN
                    -- Solo el Super Admin reactiva.
                    IF NOT app_es_bypass() THEN
                        RAISE EXCEPTION 'Solo el Super Admin puede restaurar los productos de una importación' USING ERRCODE = '42501';
                    END IF;
                    SELECT count(*) INTO total FROM importacion_productos_eliminados r WHERE r.importacion_id = p_importacion;
                    SELECT left('Se reactivó la importación ' || i.nombre_archivo, 200) INTO nota FROM importaciones_inventario i WHERE i.id = p_importacion;

                    -- Los borrados vuelven con el mismo id, salvo que la empresa ya tenga otro producto con esa referencia.
                    vuelven := ARRAY(
                        SELECT r.producto_id FROM importacion_productos_eliminados r
                         WHERE r.importacion_id = p_importacion AND r.borrado
                           AND NOT EXISTS (SELECT 1 FROM productos p
                                            WHERE p.tenant_id = r.tenant_id AND p.referencia = r.datos -> 'producto' ->> 'referencia'));
                    INSERT INTO productos SELECT x.* FROM importacion_productos_eliminados r
                      CROSS JOIN LATERAL jsonb_populate_record(NULL::productos, r.datos -> 'producto') x WHERE r.producto_id = ANY(vuelven);
                    INSERT INTO existencias SELECT x.* FROM importacion_productos_eliminados r
                      CROSS JOIN LATERAL jsonb_populate_recordset(NULL::existencias, coalesce(nullif(r.datos -> 'existencias', 'null'), '[]')) x WHERE r.producto_id = ANY(vuelven);
                    INSERT INTO movimientos_inventario SELECT x.* FROM importacion_productos_eliminados r
                      CROSS JOIN LATERAL jsonb_populate_recordset(NULL::movimientos_inventario, coalesce(nullif(r.datos -> 'movimientos', 'null'), '[]')) x WHERE r.producto_id = ANY(vuelven);
                    INSERT INTO historial_precios SELECT x.* FROM importacion_productos_eliminados r
                      CROSS JOIN LATERAL jsonb_populate_recordset(NULL::historial_precios, coalesce(nullif(r.datos -> 'historial', 'null'), '[]')) x WHERE r.producto_id = ANY(vuelven);
                    INSERT INTO producto_proveedores SELECT x.* FROM importacion_productos_eliminados r
                      CROSS JOIN LATERAL jsonb_populate_recordset(NULL::producto_proveedores, coalesce(nullif(r.datos -> 'proveedores', 'null'), '[]')) x WHERE r.producto_id = ANY(vuelven);
                    INSERT INTO compatibilidades_producto SELECT x.* FROM importacion_productos_eliminados r
                      CROSS JOIN LATERAL jsonb_populate_recordset(NULL::compatibilidades_producto, coalesce(nullif(r.datos -> 'compatibilidades', 'null'), '[]')) x WHERE r.producto_id = ANY(vuelven);
                    UPDATE importacion_filas f SET producto_id = r.producto_id
                      FROM importacion_productos_eliminados r CROSS JOIN LATERAL jsonb_array_elements_text(r.datos -> 'filas') AS l (fila)
                     WHERE r.producto_id = ANY(vuelven) AND f.id = l.fila::uuid;

                    -- Los que estaban en uso vuelven a su estado y a su cantidad, si nadie los activó a mano mientras tanto.
                    se_activan := ARRAY(
                        SELECT p.id FROM importacion_productos_eliminados r JOIN productos p ON p.id = r.producto_id
                         WHERE r.importacion_id = p_importacion AND NOT r.borrado AND p.estado = 'inactivo' ORDER BY p.id FOR UPDATE OF p);
                    WITH devueltas AS (
                        UPDATE existencias e SET cantidad = e.cantidad + (l.guardada ->> 'cantidad')::numeric, actualizado_en = now()
                          FROM importacion_productos_eliminados r
                          CROSS JOIN LATERAL jsonb_array_elements(coalesce(nullif(r.datos -> 'existencias', 'null'), '[]')) AS l (guardada)
                         WHERE r.producto_id = ANY(se_activan) AND e.id = (l.guardada ->> 'id')::uuid
                        RETURNING e.tenant_id, e.sucursal_id, e.producto_id, e.cantidad AS saldo, (l.guardada ->> 'cantidad')::numeric AS cantidad)
                    INSERT INTO movimientos_inventario (id, tenant_id, sucursal_id, producto_id, tipo, cantidad, costo_unitario,
                                                        saldo_resultante, documento_tipo, documento_id, motivo, usuario_id, fecha)
                    SELECT uuidv7(), d.tenant_id, d.sucursal_id, d.producto_id, 'ajuste_manual', d.cantidad, p.costo_promedio,
                           d.saldo, 'importacion', p_importacion, nota, p_usuario, now()
                      FROM devueltas d JOIN productos p ON p.id = d.producto_id;
                    WITH activados AS (
                        UPDATE productos p SET actualizado_en = now(),
                               estado = CASE WHEN r.datos ->> 'estado' = 'inactivo' THEN 'inactivo'
                                             WHEN cardinality(p.campos_faltantes) = 0 THEN 'activo' ELSE 'pendiente' END
                          FROM importacion_productos_eliminados r WHERE r.producto_id = p.id AND p.id = ANY(se_activan)
                        RETURNING p.id, p.tenant_id, p.estado)
                    INSERT INTO auditoria (id, tenant_id, usuario_id, accion, entidad, entidad_id, valores_anteriores, valores_nuevos, fecha)
                    SELECT uuidv7(), a.tenant_id, p_usuario, 'estado_' || a.estado, 'productos', a.id,
                           jsonb_build_object('estado', 'inactivo'), jsonb_build_object('estado', a.estado, 'motivo', nota), now()
                      FROM activados a WHERE a.estado <> 'inactivo';

                    RETURN QUERY SELECT total - perdidos.n, perdidos.n FROM (
                        SELECT count(*)::int AS n FROM importacion_productos_eliminados r
                         WHERE r.importacion_id = p_importacion AND r.borrado AND r.producto_id <> ALL(vuelven)) perdidos;
                    DELETE FROM importacion_productos_eliminados WHERE importacion_id = p_importacion;
                END $$;

                REVOKE ALL ON FUNCTION app_borrar_productos_sin_uso(uuid[]) FROM PUBLIC;
                REVOKE ALL ON FUNCTION app_eliminar_productos_de_importacion(uuid, boolean, uuid) FROM PUBLIC;
                REVOKE ALL ON FUNCTION app_restaurar_productos_de_importacion(uuid, uuid) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION app_eliminar_productos_de_importacion(uuid, boolean, uuid) TO inventario_app;
                GRANT EXECUTE ON FUNCTION app_restaurar_productos_de_importacion(uuid, uuid) TO inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION app_restaurar_productos_de_importacion(uuid, uuid);
                DROP FUNCTION app_eliminar_productos_de_importacion(uuid, boolean, uuid);
                DROP FUNCTION app_borrar_productos_sin_uso(uuid[]);
                DROP TABLE importacion_productos_eliminados;
                """);
        }
    }
}
