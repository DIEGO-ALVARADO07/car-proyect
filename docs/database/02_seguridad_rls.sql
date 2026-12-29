-- =============================================================================
--  Script 02: SEGURIDAD MULTITENANT (Row Level Security) — solo PostgreSQL
--  Ejecutar DESPUÉS de 01_schema.sql. No se necesita para graficar el modelo.
--
--  Cómo funciona
--   1. La API se conecta con el rol app_user (NO es dueño de las tablas).
--   2. En cada transacción la API ejecuta:
--        SET LOCAL app.tenant_id = '<uuid del tenant del JWT>';
--      y, solo para operaciones del Super Admin:
--        SET LOCAL app.bypass_rls = 'on';
--   3. Aunque un bug en el código olvide filtrar por tenant (EF Core named query
--      filter "Tenant"), PostgreSQL no devuelve ni deja escribir filas de otra
--      empresa.
-- =============================================================================

-- Rol de la aplicación (cambiar la contraseña por un secreto real del gestor de secretos)
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app_user') THEN
        CREATE ROLE app_user LOGIN PASSWORD 'CAMBIAR_EN_SECRETO';
    END IF;
END $$;

GRANT USAGE ON SCHEMA public TO app_user;
GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA public TO app_user;
-- Sin DELETE general: los documentos se anulan. Se concede DELETE solo donde aplica.
GRANT DELETE ON usuario_roles, usuario_sucursales, rol_permisos, producto_imagenes,
                compatibilidades_producto, producto_proveedores, proveedor_marcas, dispositivos_usuario,
                preferencias_notificacion, horarios_silencio, refresh_tokens,
                orden_compra_detalles, recepcion_detalles TO app_user;
-- Las líneas de una orden en borrador o de una recepción en revisión se reemplazan al editarlas.

-- Kardex, auditoría, libro de caja, líneas/pagos de la venta, bitácora de cobro y autorizaciones de los
-- clientes: solo inserción (inmutables).
-- La auditoría la escribe el interceptor de EF Core en la misma transacción de cada cambio.
REVOKE UPDATE ON movimientos_inventario, auditoria, movimientos_caja, venta_detalles, venta_pagos,
                 gestiones_cobro, autorizaciones_cliente FROM app_user;


-- Funciones de contexto -------------------------------------------------------
CREATE OR REPLACE FUNCTION app_tenant_actual() RETURNS uuid
LANGUAGE sql STABLE AS $$
    SELECT nullif(current_setting('app.tenant_id', true), '')::uuid
$$;

CREATE OR REPLACE FUNCTION app_es_bypass() RETURNS boolean
LANGUAGE sql STABLE AS $$
    SELECT coalesce(current_setting('app.bypass_rls', true), 'off') = 'on'
$$;


-- Política estándar: todas las tablas con tenant_id NOT NULL ------------------
DO $$
DECLARE
    t record;
BEGIN
    FOR t IN
        SELECT c.table_name
        FROM information_schema.columns c
        JOIN information_schema.tables tb
          ON tb.table_name = c.table_name AND tb.table_schema = c.table_schema
        WHERE c.table_schema = 'public'
          AND c.column_name = 'tenant_id'
          AND tb.table_type = 'BASE TABLE'
          AND c.table_name NOT IN ('usuarios','roles','dispositivos_usuario',
                                   'notificaciones','envios_notificacion','auditoria')
    LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t.table_name);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t.table_name);
        EXECUTE format('DROP POLICY IF EXISTS p_tenant ON %I', t.table_name);
        EXECUTE format(
            'CREATE POLICY p_tenant ON %I
                 USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                 WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual())',
            t.table_name);
    END LOOP;
END $$;


-- Tablas donde tenant_id puede ser NULL (registros de plataforma) -------------
-- usuarios: el Super Admin tiene tenant_id NULL y solo se ve con bypass.
-- roles: los roles base (tenant_id NULL) son visibles para todos, pero solo
--        el Super Admin los modifica.
DO $$
DECLARE
    t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['usuarios','dispositivos_usuario','notificaciones',
                             'envios_notificacion','auditoria']
    LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
        EXECUTE format('DROP POLICY IF EXISTS p_tenant ON %I', t);
        EXECUTE format(
            'CREATE POLICY p_tenant ON %I
                 USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                 WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual())', t);
    END LOOP;
END $$;

ALTER TABLE roles ENABLE ROW LEVEL SECURITY;
ALTER TABLE roles FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS p_roles_lectura ON roles;
DROP POLICY IF EXISTS p_roles_escritura ON roles;
CREATE POLICY p_roles_lectura ON roles FOR SELECT
    USING (app_es_bypass() OR tenant_id IS NULL OR tenant_id = app_tenant_actual());
CREATE POLICY p_roles_escritura ON roles FOR ALL
    USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
    WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());

-- El login busca el usuario por email ANTES de conocer el tenant: la API lo hace
-- con una función SECURITY DEFINER que solo devuelve lo mínimo para autenticar.
CREATE OR REPLACE FUNCTION app_buscar_usuario_login(p_email text)
RETURNS TABLE (id uuid, tenant_id uuid, password_hash varchar, estado varchar, es_super_admin boolean)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public AS $$
    SELECT u.id, u.tenant_id, u.password_hash, u.estado, u.es_super_admin
    FROM usuarios u
    WHERE lower(u.email) = lower(p_email)
$$;
REVOKE ALL ON FUNCTION app_buscar_usuario_login(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION app_buscar_usuario_login(text) TO app_user;

-- busqueda_productos: la API no la lee ni la escribe. La mantienen los disparadores del Catálogo y se
-- consulta con app_buscar_productos (SECURITY DEFINER), que solo mira la empresa de la sesión. Es la
-- única forma de usar el índice de texto: con RLS, PostgreSQL revisa antes la política de cada fila.
-- Las migraciones no usan FORCE ROW LEVEL SECURITY: esa función necesita que el dueño lea la tabla.
REVOKE ALL ON busqueda_productos FROM app_user;

-- tenants: cada empresa solo ve su propio registro
ALTER TABLE tenants ENABLE ROW LEVEL SECURITY;
ALTER TABLE tenants FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS p_tenant ON tenants;
CREATE POLICY p_tenant ON tenants
    USING      (app_es_bypass() OR id = app_tenant_actual())
    WITH CHECK (app_es_bypass());

-- Tablas globales de solo lectura para la app (catálogos de plataforma).
-- El panel Super Admin las administra con un rol aparte (app_admin), con su
-- propia cadena de conexión, que no se expone en la API pública.
REVOKE INSERT, UPDATE ON planes, plantillas_industria, permisos,
                         eventos_notificacion, plantillas_whatsapp,
                         festivos FROM app_user;
-- valores_uvt y tasas_usura: el Super Admin las registra desde la API (INSERT/UPDATE), pero nunca
-- se borran (son la historia de los topes legales que se aplicaron).

-- Nota: rol_permisos, usuario_roles, usuario_sucursales, refresh_tokens y tokens_cuenta no
-- tienen tenant_id; se acceden siempre a través de usuarios/roles (ya filtrados).

-- Registros viejos (D-40): app_user no tiene DELETE sobre auditoria, notificaciones, envios_notificacion,
-- refresh_tokens ni tokens_cuenta. Solo llama app_borrar_auditoria_vieja, app_borrar_avisos_viejos y
-- app_borrar_accesos_vencidos (SECURITY DEFINER, con el plazo escrito adentro). Las crean las migraciones.

-- Importaciones (D-44): tampoco tiene DELETE sobre importaciones_inventario, importacion_filas, movimientos_inventario,
-- existencias ni historial_precios, y no ve importacion_productos_eliminados. Llama estas funciones:
--   app_productos_de_importacion            productos que creó una importación y cuáles están en uso. Una tabla nueva
--                                           que apunte a productos se agrega ahí.
--   app_retirar_productos_de_importacion    deshacer: borra los que nadie ha usado.
--   app_eliminar_productos_de_importacion   eliminar: los borra con copia y, si se pide, inactiva los ya usados.
--   app_restaurar_productos_de_importacion  reactivar: devuelve lo anterior. Solo con la sesión del Super Admin.
--   app_borrar_importaciones_eliminadas     borra las eliminadas hace más de 15 días, con su copia.
-- Todas revisan que la importación sea de la empresa de la sesión.
