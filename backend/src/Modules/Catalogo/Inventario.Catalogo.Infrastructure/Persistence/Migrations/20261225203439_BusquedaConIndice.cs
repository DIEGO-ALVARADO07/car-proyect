using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Catalogo.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// RF-CAT-04 y RNF-REN-01: la búsqueda de productos deja de armar y comparar el texto de todo el
    /// catálogo en cada consulta. Cada producto guarda su texto de búsqueda con un índice de trigramas.
    /// </summary>
    /// <remarks>
    /// Se escribe a mano porque el modelo de EF no conoce esta tabla: la mantienen los disparadores y
    /// solo se lee con <c>app_buscar_productos</c>. La API no tiene permiso sobre ella.
    /// </remarks>
    public partial class BusquedaConIndice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // btree_gin permite poner la empresa en el mismo índice que el texto. Es una extensión
            // "trusted", como pg_trgm: la crea el dueño de la base sin ser superusuario.
            migrationBuilder.Sql("""
                CREATE EXTENSION IF NOT EXISTS btree_gin;

                CREATE TABLE busqueda_productos (
                    producto_id uuid NOT NULL,
                    tenant_id   uuid NOT NULL,
                    texto       text NOT NULL,
                    CONSTRAINT pk_busqueda_productos PRIMARY KEY (producto_id),
                    CONSTRAINT fk_busqueda_productos_productos_producto_id
                        FOREIGN KEY (producto_id) REFERENCES productos (id) ON DELETE CASCADE,
                    CONSTRAINT fk_busqueda_productos_tenants_tenant_id
                        FOREIGN KEY (tenant_id) REFERENCES tenants (id) ON DELETE RESTRICT
                );

                -- La API no la toca directamente. La política queda por si algún día se le da permiso.
                REVOKE ALL ON busqueda_productos FROM inventario_app;
                ALTER TABLE busqueda_productos ENABLE ROW LEVEL SECURITY;
                CREATE POLICY p_tenant ON busqueda_productos
                    USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                    WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                """);

            // Texto de un grupo de productos: todo lo que se puede buscar, en mayúsculas, sin tildes y
            // sin palabras repetidas (un producto con diez vehículos de la misma marca la dice una vez).
            // Primero toma los candados y después lee: así, si otra transacción estaba cambiando el
            // mismo producto o el nombre de su marca, se espera y se lee el dato ya confirmado.
            migrationBuilder.Sql("""
                CREATE FUNCTION app_actualizar_busqueda_productos(ids uuid[]) RETURNS void
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                BEGIN
                    PERFORM 1 FROM marcas m
                      WHERE m.id IN (SELECT p.marca_id FROM productos p WHERE p.id = ANY(ids))
                      ORDER BY m.id FOR SHARE;
                    PERFORM 1 FROM categorias c
                      WHERE c.id IN (SELECT unnest(ARRAY[h.id, h.categoria_padre_id])
                                       FROM productos p JOIN categorias h ON h.id = p.categoria_id
                                      WHERE p.id = ANY(ids))
                      ORDER BY c.id FOR SHARE;
                    PERFORM 1 FROM busqueda_productos b
                      WHERE b.producto_id = ANY(ids) ORDER BY b.producto_id FOR UPDATE;

                    INSERT INTO busqueda_productos AS b (producto_id, tenant_id, texto)
                    SELECT p.id, p.tenant_id, coalesce(
                           (SELECT string_agg(w.palabra, ' ' ORDER BY w.orden)
                              FROM (SELECT x.palabra, min(x.n) AS orden
                                      FROM string_to_table(upper(unaccent(concat_ws(' ',
                                               p.referencia, p.nombre, m.nombre, c.nombre, cp.nombre,
                                               (SELECT string_agg(concat_ws(' ', cv.marca_vehiculo, cv.linea_modelo, cv.motor), ' ')
                                                  FROM compatibilidades_producto cv
                                                 WHERE cv.producto_id = p.id AND cv.tenant_id = p.tenant_id),
                                               (SELECT string_agg(pp.referencia_proveedor, ' ')
                                                  FROM producto_proveedores pp
                                                 WHERE pp.producto_id = p.id AND pp.tenant_id = p.tenant_id),
                                               (SELECT string_agg(a.value, ' ') FROM jsonb_each_text(p.atributos) a)
                                           ))), ' ') WITH ORDINALITY AS x (palabra, n)
                                     WHERE x.palabra <> ''
                                     GROUP BY x.palabra) w), '')
                      FROM productos p
                      LEFT JOIN marcas m ON m.id = p.marca_id
                      LEFT JOIN categorias c ON c.id = p.categoria_id
                      LEFT JOIN categorias cp ON cp.id = c.categoria_padre_id
                     WHERE p.id = ANY(ids)
                     ORDER BY p.id
                    ON CONFLICT (producto_id) DO UPDATE SET texto = EXCLUDED.texto
                     WHERE b.texto IS DISTINCT FROM EXCLUDED.texto;
                END $$;

                CREATE FUNCTION app_al_cambiar_busqueda() RETURNS trigger
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                DECLARE
                    ids uuid[];
                BEGIN
                    CASE TG_TABLE_NAME
                        WHEN 'productos' THEN
                            ids := ARRAY[NEW.id];
                        WHEN 'marcas' THEN
                            ids := ARRAY(SELECT p.id FROM productos p
                                          WHERE p.marca_id = NEW.id AND p.tenant_id = NEW.tenant_id);
                        WHEN 'categorias' THEN
                            ids := ARRAY(SELECT p.id FROM productos p JOIN categorias c ON c.id = p.categoria_id
                                          WHERE NEW.id IN (c.id, c.categoria_padre_id) AND p.tenant_id = NEW.tenant_id);
                        ELSE -- compatibilidades_producto y producto_proveedores
                            ids := ARRAY[OLD.producto_id, NEW.producto_id];
                    END CASE;
                    PERFORM app_actualizar_busqueda_productos(ids);
                    RETURN NULL;
                END $$;

                CREATE TRIGGER tr_productos_busqueda
                    AFTER INSERT OR UPDATE OF referencia, nombre, marca_id, categoria_id, atributos ON productos
                    FOR EACH ROW EXECUTE FUNCTION app_al_cambiar_busqueda();
                CREATE TRIGGER tr_compatibilidades_busqueda
                    AFTER INSERT OR DELETE OR UPDATE OF producto_id, marca_vehiculo, linea_modelo, motor ON compatibilidades_producto
                    FOR EACH ROW EXECUTE FUNCTION app_al_cambiar_busqueda();
                CREATE TRIGGER tr_producto_proveedores_busqueda
                    AFTER INSERT OR DELETE OR UPDATE OF producto_id, referencia_proveedor ON producto_proveedores
                    FOR EACH ROW EXECUTE FUNCTION app_al_cambiar_busqueda();
                CREATE TRIGGER tr_marcas_busqueda
                    AFTER UPDATE OF nombre ON marcas
                    FOR EACH ROW EXECUTE FUNCTION app_al_cambiar_busqueda();
                CREATE TRIGGER tr_categorias_busqueda
                    AFTER UPDATE OF nombre, categoria_padre_id ON categorias
                    FOR EACH ROW EXECUTE FUNCTION app_al_cambiar_busqueda();
                """);

            // Los productos que ya existen. El índice se crea después de llenar la tabla (es más rápido)
            // y sin lista de pendientes: si no, después de una importación grande cada búsqueda la recorrería.
            migrationBuilder.Sql("""
                SELECT app_actualizar_busqueda_productos(ARRAY(SELECT id FROM productos));

                CREATE INDEX ix_busqueda_productos_tenant_id_texto ON busqueda_productos
                    USING gin (tenant_id, texto gin_trgm_ops) WITH (fastupdate = off);
                ANALYZE busqueda_productos;
                """);

            // Por qué es una función SECURITY DEFINER: con Row Level Security PostgreSQL revisa primero
            // la política de cada fila y no puede usar el índice de texto. La función corre con el dueño
            // de la tabla y aplica ella misma el filtro de empresa, que toma de la sesión y no recibe
            // como dato. Solo devuelve identificadores: los productos se leen después con su política.
            //
            // El texto dinámico solo intercala números de posición; las palabras van como parámetro.
            // cpu_operator_cost: comparar parecido cuesta mucho más de lo que supone el planificador, que
            // sin esto prefiere revisar todo el catálogo. jit: compilar tardaría más que la consulta.
            migrationBuilder.Sql("""
                -- Carga pg_trgm en la sesión para que reconozca su parámetro al crear la función.
                SELECT word_similarity('A', 'A');

                CREATE FUNCTION app_buscar_productos(terminos text[], limite int)
                RETURNS TABLE (producto_id uuid, puntaje float8)
                LANGUAGE plpgsql STABLE SECURITY DEFINER
                SET search_path = public, pg_temp
                SET pg_trgm.word_similarity_threshold = 0.5
                SET cpu_operator_cost = 0.025
                SET jit = off
                AS $$
                DECLARE
                    exacta      text;
                    exactas     text[] := '{}';
                    parecidas   text[] := '{}';
                    puntos      text[] := '{}';
                    consulta    text;
                    encontrados int;
                    con_parecido boolean := false;
                BEGIN
                    IF coalesce(cardinality(terminos), 0) = 0 THEN RETURN; END IF;

                    FOR i IN 1 .. cardinality(terminos) LOOP
                        exacta := format('b.texto LIKE ''%%'' || $2[%s] || ''%%''', i);
                        -- Un año también coincide con los vehículos cuyo rango lo incluye.
                        IF terminos[i] ~ '^(19|20)[0-9]{2}$' THEN
                            exacta := exacta || format(
                                ' OR EXISTS (SELECT 1 FROM compatibilidades_producto cv'
                                ' WHERE cv.producto_id = b.producto_id AND cv.tenant_id = b.tenant_id'
                                ' AND (cv.anio_desde IS NULL OR cv.anio_desde <= $2[%1$s]::int)'
                                ' AND (cv.anio_hasta IS NULL OR cv.anio_hasta >= $2[%1$s]::int))', i);
                        END IF;
                        exactas := exactas || format('(%s)', exacta);

                        -- Las palabras de menos de 4 letras solo coinciden exactas (evita ruido).
                        IF length(terminos[i]) >= 4 THEN
                            con_parecido := true;
                            parecidas := parecidas || format('(%s OR b.texto %%> $2[%s])', exacta, i);
                            puntos := puntos || format('CASE WHEN %s THEN 1 ELSE word_similarity($2[%s], b.texto) END', exacta, i);
                        ELSE
                            parecidas := parecidas || format('(%s)', exacta);
                            puntos := puntos || '1'::text;
                        END IF;
                    END LOOP;

                    consulta := 'SELECT p.id, (%s + CASE WHEN p.referencia = ANY($2) THEN 10'
                        ' WHEN EXISTS (SELECT 1 FROM unnest($2) t WHERE p.referencia LIKE t || ''%%'') THEN 3'
                        ' ELSE 0 END)::float8 AS puntos'
                        ' FROM busqueda_productos b JOIN productos p ON p.id = b.producto_id'
                        ' WHERE b.tenant_id = $1 AND p.estado <> ''inactivo'' AND %s'
                        ' ORDER BY puntos DESC, p.referencia LIMIT $3';

                    -- 1. Los que contienen todas las palabras tal como se escribieron.
                    RETURN QUERY EXECUTE format(consulta, cardinality(terminos), array_to_string(exactas, ' AND '))
                        USING app_tenant_actual(), terminos, limite;
                    GET DIAGNOSTICS encontrados = ROW_COUNT;

                    -- 2. Si no llenan la lista, se completa con los parecidos (errores de tipeo).
                    IF encontrados < limite AND con_parecido THEN
                        RETURN QUERY EXECUTE format(consulta, array_to_string(puntos, ' + '),
                                array_to_string(parecidas, ' AND ') || ' AND NOT (' || array_to_string(exactas, ' AND ') || ')')
                            USING app_tenant_actual(), terminos, limite - encontrados;
                    END IF;
                END $$;

                -- Por defecto PostgreSQL deja ejecutar cualquier función nueva a todos.
                REVOKE ALL ON FUNCTION app_actualizar_busqueda_productos(uuid[]) FROM PUBLIC;
                REVOKE ALL ON FUNCTION app_al_cambiar_busqueda() FROM PUBLIC;
                REVOKE ALL ON FUNCTION app_buscar_productos(text[], int) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION app_buscar_productos(text[], int) TO inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER tr_productos_busqueda ON productos;
                DROP TRIGGER tr_compatibilidades_busqueda ON compatibilidades_producto;
                DROP TRIGGER tr_producto_proveedores_busqueda ON producto_proveedores;
                DROP TRIGGER tr_marcas_busqueda ON marcas;
                DROP TRIGGER tr_categorias_busqueda ON categorias;
                DROP FUNCTION app_buscar_productos(text[], int);
                DROP FUNCTION app_al_cambiar_busqueda();
                DROP FUNCTION app_actualizar_busqueda_productos(uuid[]);
                DROP TABLE busqueda_productos;
                DROP EXTENSION btree_gin;
                """);
        }
    }
}
