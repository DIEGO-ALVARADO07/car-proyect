-- =============================================================================
--  Plataforma SaaS de Inventario, Ventas, Cartera y Caja (multitenant)
--  Script 01: ESQUEMA (tablas, llaves, restricciones, índices)
--  Motor objetivo : PostgreSQL 18+ (compatible con 16/17)
--  Versión modelo : 0.1  ·  Fecha: 2026-12-08
--
--  Convenciones
--   * Nombres en español, snake_case, tablas en plural.
--   * PK: uuid generado por la aplicación (UUIDv7, ordenable en el tiempo:
--     Guid.CreateVersion7() en .NET). No depende de funciones del motor, por eso
--     el script se puede importar en otras herramientas de modelado.
--   * Toda tabla de negocio lleva tenant_id -> tenants(id). El aislamiento entre
--     empresas se refuerza con Row Level Security (script 02).
--   * Dinero: numeric(14,2) (COP). Cantidades: numeric(12,3) (permite vender por
--     metro, litro o kilo en otras industrias).
--   * Estados como varchar + CHECK (más portable que ENUM).
--   * Documentos transaccionales (ventas, abonos, movimientos) NUNCA se borran:
--     se anulan. Los maestros (productos, proveedores, usuarios...) tampoco se
--     borran: pasan a inactivos y conservan su historia.
--   * Este archivo describe el modelo. Lo que se ejecuta son las migraciones de
--     EF Core de cada módulo, que además crean los índices de las llaves foráneas.
--     Las tablas que dicen "Todavía no se crea" en su comentario están previstas,
--     pero no existen en la base de datos.
--   * Las marcas "-- @modulo:" agrupan las tablas por módulo (las usa el
--     generador del diagrama MER).
--
--  Para graficarlo en otra herramienta: importe SOLO este archivo
--  (dbdiagram.io -> Import -> PostgreSQL, DBeaver -> ER Diagram, pgModeler,
--  DataGrip, draw.io -> Arrange -> Insert -> Advanced -> SQL).
-- =============================================================================


-- @modulo: Plataforma y seguridad
-- -----------------------------------------------------------------------------

CREATE TABLE planes (
    id                      uuid            PRIMARY KEY,
    codigo                  varchar(30)     NOT NULL UNIQUE,
    nombre                  varchar(80)     NOT NULL,
    precio_mensual          numeric(14,2)   NOT NULL DEFAULT 0 CHECK (precio_mensual >= 0),
    max_usuarios            integer,
    max_sucursales          integer,
    max_productos           integer,
    max_whatsapp_mes        integer,
    activo                  boolean         NOT NULL DEFAULT true,
    creado_en               timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON TABLE planes IS 'Planes comerciales del SaaS (Básico, Pro...) con sus límites. Un límite vacío = sin límite.';

CREATE TABLE plantillas_industria (
    id                      uuid            PRIMARY KEY,
    codigo                  varchar(40)     NOT NULL UNIQUE,
    nombre                  varchar(100)    NOT NULL,
    descripcion             text,
    esquema_atributos       jsonb           NOT NULL DEFAULT '[]'::jsonb,
    usa_compatibilidad      boolean         NOT NULL DEFAULT false,
    activa                  boolean         NOT NULL DEFAULT true,
    creado_en               timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON TABLE plantillas_industria IS 'Define los atributos extra del producto por tipo de negocio (repuestos, ferretería, farmacia...).';

CREATE TABLE tenants (
    id                      uuid            PRIMARY KEY,
    nombre_comercial        varchar(150)    NOT NULL,
    razon_social            varchar(200),
    nit                     varchar(20),
    plan_id                 uuid            NOT NULL REFERENCES planes(id),
    plantilla_industria_id  uuid            NOT NULL REFERENCES plantillas_industria(id),
    estado                  varchar(20)     NOT NULL DEFAULT 'activo'
                            CHECK (estado IN ('activo','suspendido','cancelado')),
    email_contacto          varchar(150),
    telefono_contacto       varchar(20),
    zona_horaria            varchar(50)     NOT NULL DEFAULT 'America/Bogota',
    moneda                  char(3)         NOT NULL DEFAULT 'COP',
    fecha_vencimiento_plan  date,
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    actualizado_en          timestamptz
);
COMMENT ON TABLE tenants IS 'Cada empresa cliente del SaaS.';
COMMENT ON TABLE tenants IS 'Solo el Super Admin la modifica (RLS). Las reglas que decide el Dueño van en configuraciones_empresa.';

CREATE TABLE sucursales (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    nombre                  varchar(100)    NOT NULL,
    direccion               varchar(200),
    ciudad                  varchar(80),
    telefono                varchar(20),
    es_principal            boolean         NOT NULL DEFAULT false,
    activa                  boolean         NOT NULL DEFAULT true,
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    UNIQUE (tenant_id, nombre)
);

CREATE TABLE usuarios (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            REFERENCES tenants(id),
    nombre                  varchar(120)    NOT NULL,
    email                   varchar(150)    NOT NULL UNIQUE,
    telefono                varchar(20),
    password_hash           varchar(255),
    es_super_admin          boolean         NOT NULL DEFAULT false,
    descuento_maximo_pct    numeric(5,2)    NOT NULL DEFAULT 0 CHECK (descuento_maximo_pct BETWEEN 0 AND 100),
    estado                  varchar(20)     NOT NULL DEFAULT 'activo'
                            CHECK (estado IN ('invitado','activo','bloqueado','inactivo')),
    intentos_fallidos       integer         NOT NULL DEFAULT 0,
    bloqueado_hasta         timestamptz,
    ultimo_acceso           timestamptz,
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    actualizado_en          timestamptz,
    CHECK (es_super_admin OR tenant_id IS NOT NULL)
);
COMMENT ON COLUMN usuarios.tenant_id IS 'NULL solo para el Super Admin de la plataforma.';
COMMENT ON COLUMN usuarios.telefono IS 'Celular; es el número al que llegan los avisos por WhatsApp (sin indicativo se asume +57).';

CREATE TABLE roles (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            REFERENCES tenants(id),
    codigo                  varchar(40)     NOT NULL,
    nombre                  varchar(80)     NOT NULL,
    descripcion             text,
    es_sistema              boolean         NOT NULL DEFAULT false,
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    UNIQUE (tenant_id, codigo)
);
COMMENT ON TABLE roles IS 'tenant_id NULL = rol base del sistema (DUENO, VENDEDOR). Un tenant puede crear roles propios (ej. BODEGUERO).';

CREATE TABLE permisos (
    id                      uuid            PRIMARY KEY,
    codigo                  varchar(80)     NOT NULL UNIQUE,
    modulo                  varchar(40)     NOT NULL,
    descripcion             varchar(200)    NOT NULL
);

CREATE TABLE rol_permisos (
    rol_id                  uuid            NOT NULL REFERENCES roles(id),
    permiso_id              uuid            NOT NULL REFERENCES permisos(id),
    PRIMARY KEY (rol_id, permiso_id)
);

CREATE TABLE usuario_roles (
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    rol_id                  uuid            NOT NULL REFERENCES roles(id),
    PRIMARY KEY (usuario_id, rol_id)
);

CREATE TABLE usuario_sucursales (
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    PRIMARY KEY (usuario_id, sucursal_id)
);
COMMENT ON TABLE usuario_sucursales IS 'Sucursales donde trabaja el usuario; sin filas = todas. La caja solo se abre en ellas.';

CREATE TABLE tokens_cuenta (
    id                      uuid            PRIMARY KEY,
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
    tipo                    varchar(20)     NOT NULL CHECK (tipo IN ('invitacion','recuperacion')),
    token_hash              varchar(128)    NOT NULL UNIQUE,
    expira_en               timestamptz     NOT NULL,
    usado_en                timestamptz,
    creado_en               timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON TABLE tokens_cuenta IS 'Enlaces de un solo uso que se envían por correo: invitación (72 h, crear la contraseña) y recuperación (1 h). Solo se guarda el hash SHA-256; uno nuevo del mismo tipo anula los anteriores.';
CREATE INDEX ix_tokens_cuenta_usuario ON tokens_cuenta (usuario_id, tipo);

CREATE TABLE refresh_tokens (
    id                      uuid            PRIMARY KEY,
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    token_hash              varchar(128)    NOT NULL UNIQUE,
    expira_en               timestamptz     NOT NULL,
    revocado_en             timestamptz,
    reemplazado_por_id      uuid            REFERENCES refresh_tokens(id),
    ip                      varchar(45),
    user_agent              varchar(300),
    creado_en               timestamptz     NOT NULL DEFAULT now()
);

CREATE TABLE consecutivos (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            REFERENCES sucursales(id),
    tipo_documento          varchar(30)     NOT NULL
                            CHECK (tipo_documento IN ('venta','orden_compra','devolucion','abono','conteo')),
    prefijo                 varchar(10)     NOT NULL DEFAULT '',
    siguiente_numero        bigint          NOT NULL DEFAULT 1 CHECK (siguiente_numero > 0),
    UNIQUE NULLS NOT DISTINCT (tenant_id, sucursal_id, tipo_documento)
);
COMMENT ON TABLE consecutivos IS 'Numeración legible por empresa/sucursal (V-000123). Se toma con INSERT ... ON CONFLICT DO UPDATE dentro de la transacción del documento: la fila queda bloqueada y, si el documento falla, el número se devuelve (RN-17, sin saltos).';

CREATE TABLE configuraciones_empresa (
    tenant_id               uuid            PRIMARY KEY REFERENCES tenants(id),
    permitir_stock_negativo boolean         NOT NULL DEFAULT false,
    actualizado_por         uuid            REFERENCES usuarios(id),
    actualizado_en          timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON TABLE configuraciones_empresa IS 'Reglas del negocio que decide el Dueño (RF-INV-09...). Sin fila = valores por defecto.';

CREATE TABLE festivos (
    fecha                   date            NOT NULL,
    pais                    char(2)         NOT NULL DEFAULT 'CO',
    nombre                  varchar(100)    NOT NULL,
    PRIMARY KEY (fecha, pais)
);
COMMENT ON TABLE festivos IS 'Catálogo global de festivos. Lo carga el Super Admin cada año. Se usa para no enviar recordatorios de cobro (Ley 2300).';

CREATE TABLE tasas_usura (
    id                      uuid            PRIMARY KEY,
    modalidad               varchar(40)     NOT NULL DEFAULT 'consumo_ordinario',
    vigencia_desde          date            NOT NULL,
    vigencia_hasta          date            NOT NULL,
    tasa_efectiva_anual_pct numeric(6,3)    NOT NULL CHECK (tasa_efectiva_anual_pct > 0),
    fuente                  varchar(200),
    actualizado_en          timestamptz     NOT NULL DEFAULT now(),
    UNIQUE (modalidad, vigencia_desde),
    CHECK (vigencia_hasta >= vigencia_desde)
);
COMMENT ON TABLE tasas_usura IS 'Tope legal (efectivo anual) que certifica la Superintendencia Financiera por periodo. Lo carga el Super Admin; los periodos no se cruzan. Ni la política ni la tasa real de un plan pueden superarla (RF-CAR-22).';

CREATE TABLE valores_uvt (
    anio                    integer         PRIMARY KEY,
    valor                   numeric(14,2)   NOT NULL CHECK (valor > 0),
    actualizado_en          timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON TABLE valores_uvt IS 'UVT de cada año (DIAN), global. Venta >= 5 UVT => requiere factura electrónica (RF-VEN-17).';


-- @modulo: Catálogo
-- -----------------------------------------------------------------------------

CREATE TABLE categorias (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    categoria_padre_id      uuid            REFERENCES categorias(id),
    nombre                  varchar(100)    NOT NULL,
    activa                  boolean         NOT NULL DEFAULT true,
    UNIQUE (tenant_id, categoria_padre_id, nombre)
);

CREATE TABLE marcas (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    nombre                  varchar(100)    NOT NULL,
    UNIQUE (tenant_id, nombre)
);
COMMENT ON TABLE marcas IS 'Marca del producto/repuesto (Bosch, NGK, Gates...).';

CREATE TABLE productos (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    referencia              varchar(60)     NOT NULL,
    nombre                  varchar(200),
    descripcion             text,
    categoria_id            uuid            REFERENCES categorias(id),
    marca_id                uuid            REFERENCES marcas(id),
    unidad_medida           varchar(10)     NOT NULL DEFAULT 'UND',
    costo_promedio          numeric(14,2),
    precio_venta            numeric(14,2),
    stock_minimo            numeric(12,3)   NOT NULL DEFAULT 0,
    stock_maximo            numeric(12,3),
    ubicacion               varchar(60),
    atributos               jsonb           NOT NULL DEFAULT '{}'::jsonb,
    estado                  varchar(20)     NOT NULL DEFAULT 'activo'
                            CHECK (estado IN ('activo','pendiente','inactivo')),
    campos_faltantes        text[]          NOT NULL DEFAULT '{}',
    creado_por              uuid            REFERENCES usuarios(id),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    actualizado_en          timestamptz,
    UNIQUE (tenant_id, referencia),
    CHECK (precio_venta IS NULL OR precio_venta > 0),
    CHECK (costo_promedio IS NULL OR costo_promedio >= 0),
    CHECK (stock_minimo >= 0 AND (stock_maximo IS NULL OR stock_maximo >= stock_minimo))
);
COMMENT ON COLUMN productos.estado IS 'pendiente = importado con datos incompletos (ver campos_faltantes). No se puede vender sin precio.';
COMMENT ON COLUMN productos.atributos IS 'Atributos según la plantilla de industria (ej. referencia OEM, motor, lado).';
CREATE INDEX ix_productos_busqueda ON productos (tenant_id, nombre);
CREATE INDEX ix_productos_estado ON productos (tenant_id, estado);

CREATE TABLE compatibilidades_producto (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    marca_vehiculo          varchar(60)     NOT NULL,
    linea_modelo            varchar(80),
    anio_desde              smallint,
    anio_hasta              smallint,
    motor                   varchar(40),
    nota                    varchar(200),
    CHECK ((anio_desde IS NULL OR anio_desde >= 1900) AND (anio_hasta IS NULL OR anio_hasta >= 1900)
           AND (anio_desde IS NULL OR anio_hasta IS NULL OR anio_desde <= anio_hasta))
);
COMMENT ON TABLE compatibilidades_producto IS 'Solo para plantillas con usa_compatibilidad = true (repuestos). Permite buscar "pastillas Spark 2015".';
CREATE INDEX ix_compat_busqueda ON compatibilidades_producto (tenant_id, upper(marca_vehiculo), upper(linea_modelo));
-- El mismo vehículo una sola vez por producto, sin importar mayúsculas.
CREATE UNIQUE INDEX ux_compat_vehiculo ON compatibilidades_producto
    (producto_id, upper(marca_vehiculo), upper(linea_modelo), anio_desde, anio_hasta, upper(motor)) NULLS NOT DISTINCT;

CREATE TABLE busqueda_productos (
    producto_id             uuid            PRIMARY KEY REFERENCES productos(id),
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    texto                   text            NOT NULL
);
COMMENT ON TABLE busqueda_productos IS 'Texto de búsqueda de cada producto (referencia, nombre, marca, categorías, vehículos, referencias de proveedor y atributos), en mayúsculas y sin tildes. Lo mantienen disparadores; la API solo lo consulta con app_buscar_productos.';
-- RF-CAT-04: la búsqueda tolerante a errores usa las extensiones pg_trgm (parecido entre palabras),
-- unaccent (sin tildes) y btree_gin (la empresa en el índice de texto). Las extensiones, el índice
-- GIN (tenant_id, texto gin_trgm_ops), las funciones y los disparadores los crean las migraciones del
-- Catálogo; no se incluyen aquí para que el script se pueda importar en herramientas de modelado.

CREATE TABLE producto_imagenes (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    url                     varchar(500)    NOT NULL,
    orden                   smallint        NOT NULL DEFAULT 0
);
COMMENT ON TABLE producto_imagenes IS 'Todavía no se crea: los productos no tienen fotos por ahora.';

CREATE TABLE historial_precios (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    precio_anterior         numeric(14,2),
    precio_nuevo            numeric(14,2),
    costo_anterior          numeric(14,2),
    costo_nuevo             numeric(14,2),
    origen                  varchar(20)     NOT NULL
                            CHECK (origen IN ('manual','importacion','recepcion','ajuste')),
    usuario_id              uuid            REFERENCES usuarios(id),
    fecha                   timestamptz     NOT NULL DEFAULT now()
);


-- @modulo: Proveedores
-- -----------------------------------------------------------------------------

CREATE TABLE proveedores (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    codigo                  varchar(30),
    nombre                  varchar(150)    NOT NULL,
    nit                     varchar(20),
    contacto_nombre         varchar(120),
    telefono                varchar(20),
    whatsapp                varchar(20),
    email                   varchar(150),
    direccion               varchar(200),
    ciudad                  varchar(80),
    dias_credito            integer         NOT NULL DEFAULT 60
                            CHECK (dias_credito BETWEEN 0 AND 365),
    notas                   text,
    activo                  boolean         NOT NULL DEFAULT true,
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    UNIQUE (tenant_id, codigo)
);
COMMENT ON COLUMN proveedores.codigo IS 'Código o alias interno opcional (numérico o texto: 045, PRV-BOSCH). Único por empresa.';
COMMENT ON COLUMN proveedores.dias_credito IS 'Días para pagar cada factura, contados desde el día en que se carga (RN-30). 0 = contado.';

CREATE TABLE producto_proveedores (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    proveedor_id            uuid            NOT NULL REFERENCES proveedores(id),
    referencia_proveedor    varchar(60),
    costo                   numeric(14,2),
    es_principal            boolean         NOT NULL DEFAULT false,
    tiempo_entrega_dias     integer,
    UNIQUE (producto_id, proveedor_id),
    CHECK (costo IS NULL OR costo >= 0),
    CHECK (tiempo_entrega_dias IS NULL OR tiempo_entrega_dias BETWEEN 0 AND 365)
);
COMMENT ON TABLE producto_proveedores IS 'Un producto tiene un proveedor principal y puede tener alternos, cada uno con su costo y su propia referencia.';
CREATE UNIQUE INDEX ux_producto_proveedor_principal
    ON producto_proveedores (producto_id) WHERE es_principal;

CREATE TABLE proveedor_marcas (
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    proveedor_id            uuid            NOT NULL REFERENCES proveedores(id),
    marca_id                uuid            NOT NULL REFERENCES marcas(id),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    PRIMARY KEY (proveedor_id, marca_id)
);
COMMENT ON TABLE proveedor_marcas IS 'Marcas que maneja cada proveedor (RN-25: muchos a muchos). Sirve para sugerir proveedores al asignarlos a un producto y para ver los productos de un proveedor agrupados por marca.';
CREATE INDEX ix_proveedor_marcas_marca ON proveedor_marcas (tenant_id, marca_id);


-- @modulo: Importación de inventario
-- -----------------------------------------------------------------------------

CREATE TABLE importaciones_inventario (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    nombre_archivo          varchar(200)    NOT NULL,
    estado                  varchar(20)     NOT NULL DEFAULT 'vista_previa'
                            CHECK (estado IN ('vista_previa','procesando','procesada','cancelada')),
    total_filas             integer         NOT NULL DEFAULT 0,
    filas_ok                integer         NOT NULL DEFAULT 0,
    filas_pendientes        integer         NOT NULL DEFAULT 0,
    filas_duplicadas        integer         NOT NULL DEFAULT 0,
    filas_error             integer         NOT NULL DEFAULT 0,
    productos_creados       integer         NOT NULL DEFAULT 0,
    productos_actualizados  integer         NOT NULL DEFAULT 0,
    filas_omitidas          integer         NOT NULL DEFAULT 0,
    filas_fallidas          integer         NOT NULL DEFAULT 0,
    columnas_reconocidas    text[]          NOT NULL DEFAULT '{}',
    proveedores_no_encontrados text[]       NOT NULL DEFAULT '{}',
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    procesada_en            timestamptz,
    confirmada_por          uuid            REFERENCES usuarios(id),
    confirmada_ip           varchar(45),
    eliminada_en            timestamptz,
    eliminada_por           uuid            REFERENCES usuarios(id)
);
CREATE INDEX ix_importaciones_inventario_eliminada_en ON importaciones_inventario (eliminada_en) WHERE eliminada_en IS NOT NULL;
CREATE INDEX ix_importaciones_inventario_en_cola ON importaciones_inventario (creado_en) WHERE estado = 'procesando';
COMMENT ON TABLE importaciones_inventario IS 'Excel subido. En vista_previa no toca el catálogo; al confirmar queda en procesando y un servicio guarda las filas en segundo plano (cada una en su transacción); si se interrumpe, continúa donde iba.';
COMMENT ON COLUMN importaciones_inventario.eliminada_en IS 'La empresa la eliminó, con sus productos: ya no la ve. El Super Admin puede reactivarla y a los 15 días se borra sola (D-44).';

CREATE TABLE importacion_filas (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    importacion_id          uuid            NOT NULL REFERENCES importaciones_inventario(id),
    numero_fila             integer         NOT NULL,
    datos_originales        jsonb           NOT NULL,
    datos                   jsonb           NOT NULL,
    resultado               varchar(20)     NOT NULL
                            CHECK (resultado IN ('ok','pendiente','duplicada','error')),
    errores                 jsonb           NOT NULL DEFAULT '[]'::jsonb,
    accion_duplicado        varchar(20)
                            CHECK (accion_duplicado IN ('actualizar','omitir','crear_nuevo')),
    producto_existente_id   uuid            REFERENCES productos(id),
    procesada               boolean         NOT NULL DEFAULT false,
    producto_id             uuid            REFERENCES productos(id),
    estado_producto         varchar(20),
    error_proceso           varchar(300),
    UNIQUE (importacion_id, numero_fila)
);
CREATE INDEX ix_importacion_filas_producto_id ON importacion_filas (producto_id) WHERE producto_id IS NOT NULL;
CREATE INDEX ix_importacion_filas_producto_existente_id ON importacion_filas (producto_existente_id) WHERE producto_existente_id IS NOT NULL;
COMMENT ON COLUMN importacion_filas.datos_originales IS 'Celdas tal como venían (texto y número exacto), por columna reconocida.';
COMMENT ON COLUMN importacion_filas.datos IS 'Datos interpretados que se guardarán en el catálogo (referencia, precios, proveedor, atributos, campos faltantes).';
COMMENT ON COLUMN importacion_filas.errores IS 'Observaciones de la validación (lo que se recortó, ignoró o creará).';
COMMENT ON TABLE importacion_filas IS 'Cada fila del Excel con su resultado. Ninguna fila se descarta: las incompletas crean el producto en estado pendiente.';

CREATE TABLE importacion_productos_eliminados (
    producto_id             uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    importacion_id          uuid            NOT NULL REFERENCES importaciones_inventario(id) ON DELETE CASCADE,
    borrado                 boolean         NOT NULL,
    datos                   jsonb           NOT NULL
);
CREATE INDEX ix_importacion_productos_eliminados_importacion_id ON importacion_productos_eliminados (importacion_id);
CREATE INDEX ix_importacion_productos_eliminados_tenant_id ON importacion_productos_eliminados (tenant_id);
COMMENT ON TABLE importacion_productos_eliminados IS 'Copia de los productos que se fueron al eliminar su importación, para poder reactivarla. Se borra con ella a los 15 días (D-44). producto_id no es llave foránea: el producto puede ya no existir.';
COMMENT ON COLUMN importacion_productos_eliminados.borrado IS 'true: el producto se borró y datos trae todo lo suyo. false: ya estaba en uso y quedó inactivo; datos trae su estado y sus cantidades.';


-- @modulo: Inventario
-- -----------------------------------------------------------------------------

CREATE TABLE existencias (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    cantidad                numeric(12,3)   NOT NULL DEFAULT 0,
    actualizado_en          timestamptz     NOT NULL DEFAULT now(),
    UNIQUE (producto_id, sucursal_id)
);
COMMENT ON TABLE existencias IS 'Stock actual por sucursal (caché). La fuente de verdad es movimientos_inventario.';

CREATE TABLE movimientos_inventario (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    tipo                    varchar(30)     NOT NULL
                            CHECK (tipo IN ('carga_inicial','venta','anulacion_venta','devolucion',
                                            'compra','ajuste_conteo','ajuste_manual',
                                            'traslado_salida','traslado_entrada')),
    cantidad                numeric(12,3)   NOT NULL CHECK (cantidad <> 0),
    costo_unitario          numeric(14,2),
    saldo_resultante        numeric(12,3)   NOT NULL,
    documento_tipo          varchar(30),
    documento_id            uuid,
    motivo                  varchar(200),
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    fecha                   timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON TABLE movimientos_inventario IS 'Kardex. cantidad con signo: + entra, - sale. Nunca se edita ni se borra.';
CREATE INDEX ix_kardex_producto ON movimientos_inventario (tenant_id, producto_id, fecha);

CREATE TABLE conteos_inventario (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    numero                  varchar(20)     NOT NULL,
    nombre                  varchar(120)    NOT NULL,
    alcance                 varchar(20)     NOT NULL
                            CHECK (alcance IN ('total','categoria','ubicacion','seleccion')),
    filtro                  jsonb           NOT NULL DEFAULT '{}'::jsonb,
    estado                  varchar(20)     NOT NULL DEFAULT 'abierto'
                            CHECK (estado IN ('abierto','en_revision','aprobado','cancelado')),
    creado_por              uuid            NOT NULL REFERENCES usuarios(id),
    asignado_a              uuid            REFERENCES usuarios(id),
    aprobado_por            uuid            REFERENCES usuarios(id),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    aprobado_en             timestamptz,
    UNIQUE (tenant_id, numero)
);

CREATE TABLE conteo_detalles (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    conteo_id               uuid            NOT NULL REFERENCES conteos_inventario(id),
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    cantidad_sistema        numeric(12,3)   NOT NULL,
    cantidad_contada        numeric(12,3),
    contado_por             uuid            REFERENCES usuarios(id),
    contado_en              timestamptz,
    movimiento_ajuste_id    uuid            REFERENCES movimientos_inventario(id),
    UNIQUE (conteo_id, producto_id)
);
COMMENT ON COLUMN conteo_detalles.movimiento_ajuste_id IS 'Movimiento de kardex generado cuando el dueño aprueba la diferencia.';


-- @modulo: Caja y finanzas
-- -----------------------------------------------------------------------------

CREATE TABLE cajas (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    nombre                  varchar(60)     NOT NULL,
    activa                  boolean         NOT NULL DEFAULT true,
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    UNIQUE (sucursal_id, usuario_id)
);
COMMENT ON TABLE cajas IS 'Una caja por vendedor en cada sucursal (D-08); se crea la primera vez que abre caja.';

CREATE TABLE sesiones_caja (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    caja_id                 uuid            NOT NULL REFERENCES cajas(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    abierta_en              timestamptz     NOT NULL DEFAULT now(),
    monto_apertura          numeric(14,2)   NOT NULL DEFAULT 0 CHECK (monto_apertura >= 0),
    cerrada_en              timestamptz,
    cerrada_por             uuid            REFERENCES usuarios(id),
    efectivo_esperado       numeric(14,2),
    efectivo_contado        numeric(14,2),
    diferencia              numeric(14,2),
    justificacion           varchar(300),
    estado                  varchar(20)     NOT NULL DEFAULT 'abierta'
                            CHECK (estado IN ('abierta','cerrada')),
    CHECK (estado = 'abierta' OR (cerrada_en IS NOT NULL AND efectivo_contado IS NOT NULL AND efectivo_esperado IS NOT NULL))
);
COMMENT ON TABLE sesiones_caja IS 'Turno de caja de un vendedor: apertura -> movimientos -> cierre con arqueo.';
CREATE UNIQUE INDEX ux_sesion_abierta_por_caja ON sesiones_caja (caja_id) WHERE estado = 'abierta';
CREATE UNIQUE INDEX ux_sesion_abierta_por_usuario ON sesiones_caja (usuario_id) WHERE estado = 'abierta';

CREATE TABLE categorias_gasto (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    nombre                  varchar(80)     NOT NULL,
    activa                  boolean         NOT NULL DEFAULT true,
    UNIQUE (tenant_id, nombre)
);
COMMENT ON TABLE categorias_gasto IS 'RF-CAJ-06. La primera consulta crea las de uso común (arriendo, servicios públicos, nómina, transporte, compras a proveedores, impuestos, mantenimiento, otros).';

CREATE TABLE gastos (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    categoria_gasto_id      uuid            NOT NULL REFERENCES categorias_gasto(id),
    sesion_caja_id          uuid            REFERENCES sesiones_caja(id),
    descripcion             varchar(200)    NOT NULL,
    valor                   numeric(14,2)   NOT NULL CHECK (valor > 0),
    metodo_pago             varchar(20)     NOT NULL
                            CHECK (metodo_pago IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro')),
    fecha                   date            NOT NULL,
    registrado_por          uuid            NOT NULL REFERENCES usuarios(id),
    estado                  varchar(20)     NOT NULL DEFAULT 'registrado'
                            CHECK (estado IN ('registrado','anulado')),
    creado_en               timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON COLUMN gastos.sesion_caja_id IS 'Si se pagó desde la caja, sale del arqueo de esa sesión (movimiento tipo gasto). NULL = pagado por fuera (ej. transferencia desde el banco). La foto del soporte llega con el almacenamiento de archivos.';
CREATE INDEX ix_gastos_fecha ON gastos (tenant_id, fecha);

CREATE TABLE movimientos_caja (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sesion_caja_id          uuid            NOT NULL REFERENCES sesiones_caja(id),
    tipo                    varchar(20)     NOT NULL
                            CHECK (tipo IN ('venta','abono','gasto','ingreso_otro','retiro','anulacion','devolucion')),
    metodo_pago             varchar(20)     NOT NULL
                            CHECK (metodo_pago IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro')),
    valor                   numeric(14,2)   NOT NULL CHECK (valor <> 0),
    documento_tipo          varchar(30),
    documento_id            uuid,
    descripcion             varchar(200),
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    fecha                   timestamptz     NOT NULL DEFAULT now()
);
CREATE INDEX ix_movimientos_caja_tenant_id_fecha ON movimientos_caja (tenant_id, fecha);
COMMENT ON TABLE movimientos_caja IS 'Libro de la caja. valor con signo (+ ingreso, - egreso). Solo REGISTRA: la app no procesa pagos. Inmutable: la API no puede editarlo ni borrarlo.';

CREATE TABLE resumenes_diarios (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    fecha                   date            NOT NULL,
    numero_ventas           integer         NOT NULL DEFAULT 0,
    ventas_contado          numeric(14,2)   NOT NULL DEFAULT 0,
    ventas_credito          numeric(14,2)   NOT NULL DEFAULT 0,
    total_ventas            numeric(14,2)   NOT NULL DEFAULT 0,
    costo_ventas            numeric(14,2)   NOT NULL DEFAULT 0,
    margen_bruto            numeric(14,2)   NOT NULL DEFAULT 0,
    total_gastos            numeric(14,2)   NOT NULL DEFAULT 0,
    utilidad                numeric(14,2)   NOT NULL DEFAULT 0,
    abonos_recibidos        numeric(14,2)   NOT NULL DEFAULT 0,
    flujo_efectivo_neto     numeric(14,2)   NOT NULL DEFAULT 0,
    calculado_en            timestamptz     NOT NULL DEFAULT now(),
    UNIQUE (tenant_id, sucursal_id, fecha)
);
COMMENT ON TABLE resumenes_diarios IS 'Foto del día para dashboard y alertas (día sin ganancia). Todavía no se crea: el panel y los avisos calculan en vivo (D-13, D-15).';


-- @modulo: Clientes y ventas
-- -----------------------------------------------------------------------------

CREATE TABLE clientes (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    tipo_documento          varchar(5)      NOT NULL DEFAULT 'cc'
                            CHECK (tipo_documento IN ('cc','ce','nit','pas','ppt','ti','otro')),
    numero_documento        varchar(20)     NOT NULL,
    nombre                  varchar(150)    NOT NULL,
    telefono                varchar(20),
    whatsapp                varchar(20),
    email                   varchar(150),
    direccion               varchar(200),
    ciudad                  varchar(80),
    cupo_credito            numeric(14,2)   NOT NULL DEFAULT 0,
    credito_habilitado      boolean         NOT NULL DEFAULT false,
    credito_habilitado_por  uuid            REFERENCES usuarios(id),
    credito_habilitado_en   timestamptz,
    autoriza_datos          boolean         NOT NULL DEFAULT false,
    autoriza_whatsapp       boolean         NOT NULL DEFAULT false,
    autoriza_llamada        boolean         NOT NULL DEFAULT false,
    autoriza_email          boolean         NOT NULL DEFAULT false,
    fecha_autorizacion      timestamptz,
    notas                   varchar(500),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    actualizado_en          timestamptz,
    UNIQUE (tenant_id, tipo_documento, numero_documento),
    CHECK (cupo_credito >= 0)
);
COMMENT ON TABLE clientes IS 'Registro del comprador para crédito, garantía y facturación. NO es un usuario: no inicia sesión.';
COMMENT ON COLUMN clientes.credito_habilitado IS 'true cuando el Dueño aprobó su primer crédito; los siguientes créditos no requieren aprobación.';
COMMENT ON COLUMN clientes.autoriza_datos IS 'Autorización de tratamiento de datos (Ley 1581 de 2012).';
COMMENT ON COLUMN clientes.autoriza_whatsapp IS 'Canal autorizado para gestiones de cobro (Ley 2300 de 2023).';
COMMENT ON COLUMN clientes.autoriza_llamada IS 'Canal autorizado para gestiones de cobro (Ley 2300 de 2023).';
COMMENT ON COLUMN clientes.autoriza_email IS 'Canal autorizado para gestiones de cobro (Ley 2300 de 2023).';
COMMENT ON COLUMN clientes.numero_documento IS 'Sin puntos ni espacios y en mayúsculas: 1.234.567 = 1234567.';

CREATE TABLE autorizaciones_cliente (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    cliente_id              uuid            NOT NULL REFERENCES clientes(id),
    fecha                   timestamptz     NOT NULL,
    origen                  varchar(10)     NOT NULL CHECK (origen IN ('ficha','venta','whatsapp','anterior')),
    usuario_id              uuid            REFERENCES usuarios(id),
    datos                   boolean         NOT NULL,
    whatsapp                varchar(20),
    llamada                 varchar(20),
    correo                  varchar(150),
    texto                   varchar(600)    NOT NULL
);
CREATE INDEX ix_autorizaciones_cliente_cliente_id_fecha ON autorizaciones_cliente (cliente_id, fecha);
CREATE INDEX ix_autorizaciones_cliente_usuario_id ON autorizaciones_cliente (usuario_id);
COMMENT ON TABLE autorizaciones_cliente IS 'Prueba de cada autorización del cliente, cambio de canal o retiro (Ley 1581, art. 17 b). Solo inserción.';
COMMENT ON COLUMN autorizaciones_cliente.usuario_id IS 'Quién la registró; null si respondió el cliente por WhatsApp o es anterior al historial.';
COMMENT ON COLUMN autorizaciones_cliente.whatsapp IS 'Número autorizado para el cobro; null = canal no autorizado (igual en llamada y correo).';
COMMENT ON COLUMN autorizaciones_cliente.texto IS 'Texto que se le mostró al cliente, o por qué cambió.';

CREATE TABLE ventas (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    numero                  varchar(20)     NOT NULL,
    fecha                   timestamptz     NOT NULL DEFAULT now(),
    tipo                    varchar(10)     NOT NULL
                            CHECK (tipo IN ('contado','credito')),
    cliente_id              uuid            REFERENCES clientes(id),
    vendedor_id             uuid            NOT NULL REFERENCES usuarios(id),
    sesion_caja_id          uuid            NOT NULL REFERENCES sesiones_caja(id),
    subtotal                numeric(14,2)   NOT NULL,
    descuento_total         numeric(14,2)   NOT NULL DEFAULT 0,
    total                   numeric(14,2)   NOT NULL,
    costo_total             numeric(14,2)   NOT NULL,
    estado                  varchar(20)     NOT NULL DEFAULT 'registrada'
                            CHECK (estado IN ('registrada','anulada')),
    motivo_anulacion        varchar(200),
    anulada_por             uuid            REFERENCES usuarios(id),
    anulada_en              timestamptz,
    requiere_factura_electronica boolean    NOT NULL DEFAULT false,
    estado_facturacion      varchar(20)     NOT NULL DEFAULT 'por_facturar'
                            CHECK (estado_facturacion IN ('por_facturar','facturada')),
    numero_factura_externa  varchar(40),
    facturada_por           uuid            REFERENCES usuarios(id),
    facturada_en            timestamptz,
    notas                   varchar(300),
    UNIQUE (tenant_id, sucursal_id, numero),
    CHECK (tipo = 'contado' OR cliente_id IS NOT NULL),
    CHECK (total >= 0 AND total = subtotal - descuento_total),
    CHECK (estado = 'registrada' OR (motivo_anulacion IS NOT NULL AND anulada_en IS NOT NULL))
);
COMMENT ON TABLE ventas IS 'Registro de la venta (la app NO cobra ni factura). costo_total congela el costo del momento para el margen real.';
COMMENT ON COLUMN ventas.numero_factura_externa IS 'Número de la factura que el negocio emite a mano en su propio sistema.';
COMMENT ON COLUMN ventas.requiere_factura_electronica IS 'RF-VEN-17: total >= 5 UVT del año de la venta (valores_uvt).';
CREATE INDEX ix_ventas_tenant_id_fecha ON ventas (tenant_id, fecha);
CREATE INDEX ix_ventas_fecha ON ventas (tenant_id, sucursal_id, fecha);
CREATE INDEX ix_ventas_facturacion ON ventas (tenant_id, estado_facturacion);

CREATE TABLE venta_detalles (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    venta_id                uuid            NOT NULL REFERENCES ventas(id),
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    referencia              varchar(60)     NOT NULL,
    descripcion             varchar(200)    NOT NULL,
    cantidad                numeric(12,3)   NOT NULL CHECK (cantidad > 0),
    precio_unitario         numeric(14,2)   NOT NULL,
    descuento               numeric(14,2)   NOT NULL DEFAULT 0,
    costo_unitario          numeric(14,2)   NOT NULL,
    subtotal                numeric(14,2)   NOT NULL,
    CHECK (precio_unitario >= 0 AND descuento >= 0 AND costo_unitario >= 0 AND subtotal >= 0)
);
COMMENT ON TABLE venta_detalles IS 'referencia/descripcion/precio/costo son copia del momento: si luego cambia el producto, la venta no cambia. descuento incluye la parte del descuento general que le toca a la línea.';

CREATE TABLE venta_pagos (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    venta_id                uuid            NOT NULL REFERENCES ventas(id),
    metodo_pago             varchar(20)     NOT NULL
                            CHECK (metodo_pago IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro')),
    valor                   numeric(14,2)   NOT NULL CHECK (valor > 0),
    referencia              varchar(60)
);
COMMENT ON TABLE venta_pagos IS 'Cómo pagó el cliente una venta de contado (puede ser mixto). En crédito, la cuota inicial si la hay.';

CREATE TABLE devoluciones (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    venta_id                uuid            NOT NULL REFERENCES ventas(id),
    numero                  varchar(20)     NOT NULL,
    fecha                   timestamptz     NOT NULL DEFAULT now(),
    motivo                  varchar(200)    NOT NULL,
    total                   numeric(14,2)   NOT NULL,
    reintegra_stock         boolean         NOT NULL DEFAULT true,
    costo_devuelto          numeric(14,2)   NOT NULL DEFAULT 0,
    aplicado_credito        numeric(14,2)   NOT NULL DEFAULT 0,
    reembolsado             numeric(14,2)   NOT NULL DEFAULT 0,
    metodo_reembolso        varchar(20),
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    sesion_caja_id          uuid            REFERENCES sesiones_caja(id),
    UNIQUE (tenant_id, numero),
    CHECK (total > 0 AND aplicado_credito >= 0 AND reembolsado >= 0 AND costo_devuelto >= 0),
    CHECK (metodo_reembolso IS NULL OR metodo_reembolso IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro'))
);
COMMENT ON TABLE devoluciones IS 'RF-VEN-13: devolución parcial o total. En contado se reembolsa por la caja; a crédito baja el saldo (aplicado_credito) y solo se reembolsa lo pagado de más. costo_devuelto = costo de lo que volvió al stock (0 si no se reintegra). No se edita ni se borra.';

CREATE TABLE devolucion_detalles (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    devolucion_id           uuid            NOT NULL REFERENCES devoluciones(id),
    venta_detalle_id        uuid            NOT NULL REFERENCES venta_detalles(id),
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    cantidad                numeric(12,3)   NOT NULL CHECK (cantidad > 0),
    valor                   numeric(14,2)   NOT NULL,
    costo_unitario          numeric(14,2)   NOT NULL,
    CHECK (valor >= 0 AND costo_unitario >= 0)
);


-- @modulo: Cartera (ventas a crédito)
-- -----------------------------------------------------------------------------

CREATE TABLE politicas_credito (
    tenant_id                   uuid            PRIMARY KEY REFERENCES tenants(id),
    requiere_aprobacion_primer_credito boolean  NOT NULL DEFAULT true,
    bloquear_si_mora            boolean         NOT NULL DEFAULT true,
    horas_validez_solicitud     integer         NOT NULL DEFAULT 24 CHECK (horas_validez_solicitud BETWEEN 1 AND 168),
    tipo_interes                varchar(25)     NOT NULL DEFAULT 'ninguno'
                                CHECK (tipo_interes IN ('ninguno','simple_sobre_saldo','fijo_sobre_total')),
    tasa_interes_mensual_pct    numeric(6,3)    NOT NULL DEFAULT 0,
    recargo_mora_tipo           varchar(20)     NOT NULL DEFAULT 'ninguno'
                                CHECK (recargo_mora_tipo IN ('ninguno','valor_fijo','porcentaje_cuota')),
    recargo_mora_valor          numeric(14,2)   NOT NULL DEFAULT 0 CHECK (recargo_mora_valor >= 0),
    recargo_mora_periodicidad   varchar(10)     NOT NULL DEFAULT 'unico'
                                CHECK (recargo_mora_periodicidad IN ('unico','mensual')),
    dias_gracia                 integer         NOT NULL DEFAULT 0 CHECK (dias_gracia BETWEEN 0 AND 90),
    recordatorio_whatsapp_activo boolean        NOT NULL DEFAULT false,
    dias_recordatorio_previo    integer         NOT NULL DEFAULT 2,
    recordar_dia_vencimiento    boolean         NOT NULL DEFAULT true,
    recordar_mora_cada_dias     integer         NOT NULL DEFAULT 7 CHECK (recordar_mora_cada_dias >= 7),
    actualizado_por             uuid            REFERENCES usuarios(id),
    actualizado_en              timestamptz,
    CHECK (tasa_interes_mensual_pct >= 0 AND (tipo_interes <> 'ninguno' OR tasa_interes_mensual_pct = 0))
);
COMMENT ON TABLE politicas_credito IS 'Reglas de crédito que define el Dueño (una por empresa; sin fila valen los valores por defecto): aprobación, intereses, recargos por mora y recordatorios. Se copian al crédito al crearlo (RN-20).';

CREATE TABLE solicitudes_credito (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    cliente_id              uuid            NOT NULL REFERENCES clientes(id),
    solicitado_por          uuid            NOT NULL REFERENCES usuarios(id),
    carrito                 jsonb           NOT NULL,
    total                   numeric(14,2)   NOT NULL,
    cuota_inicial           numeric(14,2)   NOT NULL DEFAULT 0,
    numero_cuotas           integer         NOT NULL DEFAULT 1,
    frecuencia              varchar(15)     NOT NULL DEFAULT 'unica'
                            CHECK (frecuencia IN ('unica','semanal','quincenal','mensual')),
    fecha_primer_vencimiento date           NOT NULL,
    estado                  varchar(15)     NOT NULL DEFAULT 'pendiente'
                            CHECK (estado IN ('pendiente','aprobada','rechazada','vencida','cancelada')),
    resuelto_por            uuid            REFERENCES usuarios(id),
    resuelto_en             timestamptz,
    motivo_rechazo          varchar(200),
    venta_id                uuid            UNIQUE REFERENCES ventas(id),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    expira_en               timestamptz     NOT NULL,
    CHECK (cuota_inicial >= 0 AND cuota_inicial < total),
    CHECK (estado <> 'aprobada' OR venta_id IS NOT NULL),
    CHECK (estado <> 'rechazada' OR motivo_rechazo IS NOT NULL)
);
COMMENT ON TABLE solicitudes_credito IS 'Primer crédito de un cliente (módulo Ventas): el vendedor solicita, el Dueño aprueba o rechaza. Al aprobar se registra la venta y el cliente queda con crédito habilitado. Una pendiente que pasó expira_en se muestra como vencida.';
COMMENT ON COLUMN solicitudes_credito.carrito IS 'Productos, cantidades, precios y descuentos ofrecidos, más la cuota inicial y sus métodos de pago. El stock no se descuenta hasta aprobar.';
CREATE INDEX ix_solicitudes_pendientes ON solicitudes_credito (tenant_id, estado, creado_en);
CREATE UNIQUE INDEX ux_solicitudes_credito_pendiente_por_cliente ON solicitudes_credito (cliente_id) WHERE estado = 'pendiente';

CREATE TABLE creditos (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    venta_id                uuid            NOT NULL UNIQUE REFERENCES ventas(id),
    cliente_id              uuid            NOT NULL REFERENCES clientes(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    solicitud_credito_id    uuid            UNIQUE REFERENCES solicitudes_credito(id),
    valor_total             numeric(14,2)   NOT NULL,
    cuota_inicial           numeric(14,2)   NOT NULL DEFAULT 0,
    tipo_interes            varchar(25)     NOT NULL DEFAULT 'ninguno'
                            CHECK (tipo_interes IN ('ninguno','simple_sobre_saldo','fijo_sobre_total')),
    tasa_interes_mensual_pct numeric(6,3)   NOT NULL DEFAULT 0,
    tasa_efectiva_anual_pct numeric(6,3)    NOT NULL DEFAULT 0,
    recargo_mora_tipo       varchar(20)     NOT NULL DEFAULT 'ninguno'
                            CHECK (recargo_mora_tipo IN ('ninguno','valor_fijo','porcentaje_cuota')),
    recargo_mora_valor      numeric(14,2)   NOT NULL DEFAULT 0,
    recargo_mora_periodicidad varchar(10)   NOT NULL DEFAULT 'unico'
                            CHECK (recargo_mora_periodicidad IN ('unico','mensual')),
    dias_gracia             integer         NOT NULL DEFAULT 0,
    interes_total           numeric(14,2)   NOT NULL DEFAULT 0,
    recargos_total          numeric(14,2)   NOT NULL DEFAULT 0,
    saldo                   numeric(14,2)   NOT NULL,
    numero_cuotas           integer         NOT NULL DEFAULT 1,
    frecuencia              varchar(15)     NOT NULL DEFAULT 'unica'
                            CHECK (frecuencia IN ('unica','semanal','quincenal','mensual')),
    fecha_inicio            date            NOT NULL,
    fecha_vencimiento_final date            NOT NULL,
    estado                  varchar(20)     NOT NULL DEFAULT 'al_dia'
                            CHECK (estado IN ('al_dia','pagado','anulado','incobrable')),
    responsable_id          uuid            NOT NULL REFERENCES usuarios(id),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    anulado_en              timestamptz,
    CHECK (cuota_inicial >= 0 AND cuota_inicial < valor_total),
    CHECK (saldo >= 0 AND saldo <= valor_total - cuota_inicial + interes_total + recargos_total),
    CHECK (estado <> 'pagado' OR saldo = 0),
    CHECK (fecha_vencimiento_final > fecha_inicio)
);
COMMENT ON TABLE creditos IS 'Cuenta por cobrar creada por una venta a crédito. Solo registro y seguimiento: el software no cobra. "vencido" no se guarda: es un crédito al_dia con una cuota sin pagar ya vencida.';
COMMENT ON COLUMN creditos.tasa_interes_mensual_pct IS 'Copia de la política vigente al crear el crédito. Cambiar la política no altera créditos existentes.';
COMMENT ON COLUMN creditos.tasa_efectiva_anual_pct IS 'Tasa efectiva anual REAL del plan (iguala las cuotas con el capital en sus fechas). Es la que se compara con la usura.';
COMMENT ON COLUMN creditos.saldo IS 'Capital + intereses + recargos aplicados − abonos.';
CREATE INDEX ix_creditos_estado ON creditos (tenant_id, estado);

CREATE TABLE credito_cuotas (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    credito_id              uuid            NOT NULL REFERENCES creditos(id),
    numero                  integer         NOT NULL CHECK (numero > 0),
    fecha_vencimiento       date            NOT NULL,
    valor_capital           numeric(14,2)   NOT NULL,
    valor_interes           numeric(14,2)   NOT NULL DEFAULT 0,
    valor_recargos          numeric(14,2)   NOT NULL DEFAULT 0,
    valor_pagado            numeric(14,2)   NOT NULL DEFAULT 0,
    estado                  varchar(20)     NOT NULL DEFAULT 'pendiente'
                            CHECK (estado IN ('pendiente','parcial','pagada')),
    UNIQUE (credito_id, numero),
    CHECK (valor_capital >= 0 AND valor_interes >= 0 AND valor_recargos >= 0 AND valor_pagado >= 0),
    CHECK (valor_pagado <= valor_capital + valor_interes + valor_recargos)
);
COMMENT ON TABLE credito_cuotas IS 'Valor de la cuota = capital + interés + recargos aplicados. "vencida" se calcula con la fecha de hoy.';
CREATE INDEX ix_credito_cuotas_vencimiento ON credito_cuotas (tenant_id, fecha_vencimiento);

CREATE TABLE cargos_credito (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    credito_id              uuid            NOT NULL REFERENCES creditos(id),
    cuota_id                uuid            REFERENCES credito_cuotas(id),
    tipo                    varchar(20)     NOT NULL
                            CHECK (tipo IN ('recargo_mora','interes_mora','otro')),
    valor                   numeric(14,2)   NOT NULL CHECK (valor > 0),
    fecha                   date            NOT NULL,
    automatico              boolean         NOT NULL DEFAULT true,
    estado                  varchar(15)     NOT NULL DEFAULT 'aplicado'
                            CHECK (estado IN ('aplicado','condonado')),
    usuario_id              uuid            REFERENCES usuarios(id),
    condonado_por           uuid            REFERENCES usuarios(id),
    condonado_en            timestamptz,
    motivo                  varchar(200),
    creado_en               timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON TABLE cargos_credito IS 'Recargos por mora aplicados (automáticos: uno por cuota y fecha, el primer día tras la gracia y, si es mensual, cada mes). El Dueño puede condonar uno no pagado, con motivo. No se borran.';
CREATE UNIQUE INDEX ux_cargos_credito_cuota_fecha ON cargos_credito (cuota_id, tipo, fecha) WHERE cuota_id IS NOT NULL;

CREATE TABLE abonos (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    credito_id              uuid            NOT NULL REFERENCES creditos(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    numero                  varchar(20)     NOT NULL,
    fecha                   timestamptz     NOT NULL DEFAULT now(),
    valor                   numeric(14,2)   NOT NULL CHECK (valor > 0),
    saldo_despues           numeric(14,2),
    metodo_pago             varchar(20)     NOT NULL
                            CHECK (metodo_pago IN ('efectivo','transferencia','nequi','daviplata','tarjeta','otro')),
    referencia              varchar(60),
    sesion_caja_id          uuid            NOT NULL REFERENCES sesiones_caja(id),
    registrado_por          uuid            NOT NULL REFERENCES usuarios(id),
    estado                  varchar(20)     NOT NULL DEFAULT 'registrado'
                            CHECK (estado IN ('registrado','anulado')),
    notas                   varchar(200),
    UNIQUE (tenant_id, sucursal_id, numero)
);
CREATE INDEX ix_abonos_tenant_id_fecha ON abonos (tenant_id, fecha);
COMMENT ON TABLE abonos IS 'Pago registrado sobre un crédito (A-000001, consecutivo por sucursal). Se aplica a las cuotas más antiguas primero y entra a la caja de quien lo recibe con su método de pago.';

CREATE TABLE gestiones_cobro (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    credito_id              uuid            NOT NULL REFERENCES creditos(id),
    fecha                   timestamptz     NOT NULL DEFAULT now(),
    canal                   varchar(20)     NOT NULL
                            CHECK (canal IN ('llamada','whatsapp','presencial_tienda','email','otro')),
    resultado               varchar(30)     NOT NULL
                            CHECK (resultado IN ('contactado','no_contesta','promesa_pago','pago_realizado','rechaza','numero_errado')),
    fecha_promesa_pago      date,
    valor_promesa           numeric(14,2),
    nota                    varchar(300),
    automatica              boolean         NOT NULL DEFAULT false,
    usuario_id              uuid            REFERENCES usuarios(id),
    CHECK (resultado <> 'promesa_pago' OR (fecha_promesa_pago IS NOT NULL AND valor_promesa > 0)),
    CHECK (automatica OR usuario_id IS NOT NULL)
);
COMMENT ON TABLE gestiones_cobro IS 'Bitácora de seguimiento del cobro (no se edita ni se borra). automatica = recordatorio enviado por el sistema (sin usuario).';

CREATE TABLE recordatorios_cobro (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    credito_id              uuid            NOT NULL REFERENCES creditos(id),
    cuota_id                uuid            REFERENCES credito_cuotas(id),
    cliente_id              uuid            NOT NULL REFERENCES clientes(id),
    tipo                    varchar(20)     NOT NULL
                            CHECK (tipo IN ('preventivo','dia_vencimiento','mora')),
    fecha                   date            NOT NULL,
    destino                 varchar(20),
    mensaje                 varchar(600)    NOT NULL,
    estado                  varchar(15)     NOT NULL DEFAULT 'programado'
                            CHECK (estado IN ('programado','enviado','entregado','leido','fallido','omitido')),
    motivo_omision          varchar(30)
                            CHECK (motivo_omision IN ('sin_autorizacion','fuera_horario','festivo','ya_contactado_semana',
                                                      'tope_whatsapp','credito_pagado','sin_configurar')),
    intentos                integer         NOT NULL DEFAULT 0,
    error                   varchar(500),
    proveedor_mensaje_id    varchar(200),
    costo_usd               numeric(10,5),
    enviado_en              timestamptz,
    gestion_cobro_id        uuid            UNIQUE REFERENCES gestiones_cobro(id),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    actualizado_en          timestamptz,
    UNIQUE (credito_id, tipo, fecha)
);
COMMENT ON TABLE recordatorios_cobro IS 'Mensaje INFORMATIVO de WhatsApp al cliente final (sin link ni pasarela de pago): N días antes, el día del vencimiento y en mora como máximo uno cada N días. Uno por crédito, tipo y día. Cada envío crea una gestión de cobro automática (Ley 2300). Lo que no sale queda omitido con su motivo.';
COMMENT ON COLUMN recordatorios_cobro.fecha IS 'Día (en la zona de la empresa) al que corresponde; evita repetirlo aunque la tarea corra varias veces.';
COMMENT ON COLUMN recordatorios_cobro.destino IS 'Celular en E.164; NULL si el cliente no tiene WhatsApp (queda omitido sin_autorizacion).';
CREATE INDEX ix_recordatorios_cobro_mensaje ON recordatorios_cobro (proveedor_mensaje_id) WHERE proveedor_mensaje_id IS NOT NULL;


-- @modulo: Compras y pedidos
-- -----------------------------------------------------------------------------

CREATE TABLE ordenes_compra (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    proveedor_id            uuid            NOT NULL REFERENCES proveedores(id),
    numero                  varchar(20)     NOT NULL,
    fecha                   date            NOT NULL,
    fecha_esperada          date,
    estado                  varchar(20)     NOT NULL DEFAULT 'borrador'
                            CHECK (estado IN ('borrador','enviada','parcial','recibida','cancelada')),
    total_estimado          numeric(14,2)   NOT NULL DEFAULT 0 CHECK (total_estimado >= 0),
    notas                   varchar(300),
    creado_por              uuid            NOT NULL REFERENCES usuarios(id),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    enviada_en              timestamptz,
    actualizado_en          timestamptz,
    UNIQUE (tenant_id, sucursal_id, numero)
);
COMMENT ON TABLE ordenes_compra IS 'Pedido a UN proveedor (OC-000001, consecutivo por sucursal). Se edita solo en borrador; parcial/recibida según lo que llega en las recepciones; se cancela solo si no ha llegado nada.';

CREATE TABLE orden_compra_detalles (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    orden_compra_id         uuid            NOT NULL REFERENCES ordenes_compra(id) ON DELETE CASCADE,
    producto_id             uuid            NOT NULL REFERENCES productos(id),
    referencia_proveedor    varchar(60),
    cantidad_pedida         numeric(12,3)   NOT NULL CHECK (cantidad_pedida > 0),
    cantidad_recibida       numeric(12,3)   NOT NULL DEFAULT 0 CHECK (cantidad_recibida >= 0),
    costo_unitario          numeric(14,2)   CHECK (costo_unitario IS NULL OR costo_unitario >= 0),
    UNIQUE (orden_compra_id, producto_id)
);
COMMENT ON COLUMN orden_compra_detalles.costo_unitario IS 'Costo esperado: por defecto el último costo de ese proveedor para el producto.';

CREATE TABLE recepciones (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    orden_compra_id         uuid            REFERENCES ordenes_compra(id),
    proveedor_id            uuid            NOT NULL REFERENCES proveedores(id),
    sucursal_id             uuid            NOT NULL REFERENCES sucursales(id),
    origen                  varchar(15)     NOT NULL DEFAULT 'manual'
                            CHECK (origen IN ('manual','factura_pdf')),
    estado                  varchar(15)     NOT NULL DEFAULT 'en_revision'
                            CHECK (estado IN ('en_revision','confirmada','descartada')),
    fecha                   date            NOT NULL,
    numero_factura_proveedor varchar(40),
    fecha_factura           date,
    total                   numeric(14,2)   NOT NULL DEFAULT 0 CHECK (total >= 0),
    total_factura           numeric(14,2)   CHECK (total_factura IS NULL OR total_factura >= 0),
    dias_credito            integer,
    fecha_vencimiento_pago  date,
    archivo_clave           varchar(200),
    archivo_nombre          varchar(200),
    archivo_tamano          integer,
    archivo_sha256          char(64),
    advertencias_lectura    jsonb           NOT NULL DEFAULT '[]'::jsonb,
    recibido_por            uuid            NOT NULL REFERENCES usuarios(id),
    confirmado_por          uuid            REFERENCES usuarios(id),
    confirmado_en           timestamptz,
    descartada_en           timestamptz,
    notas                   varchar(300),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    actualizado_en          timestamptz,
    CHECK (estado <> 'confirmada' OR (confirmado_por IS NOT NULL AND confirmado_en IS NOT NULL AND fecha_vencimiento_pago IS NOT NULL)),
    CHECK (origen <> 'factura_pdf' OR (archivo_clave IS NOT NULL AND archivo_sha256 IS NOT NULL))
);
COMMENT ON TABLE recepciones IS 'Entrada de mercancía (con o sin orden de compra; total o parcial), a mano o leyendo la factura PDF del proveedor (origen factura_pdf, D-14). Solo al confirmarla suma stock, actualiza costos y precios y fija la fecha de pago (RN-27).';
COMMENT ON COLUMN recepciones.total_factura IS 'Total impreso en la factura (con IVA). Si existe, es el valor del pago agendado en el calendario; si no, total (suma de las líneas).';
COMMENT ON COLUMN recepciones.archivo_clave IS 'RF-COM-12: dónde quedó el PDF original en el almacén de archivos ({empresa}/facturas-proveedor/{id}.pdf). Se descarga solo a través de la recepción (RLS).';
COMMENT ON COLUMN recepciones.archivo_sha256 IS 'Huella del PDF: el mismo archivo no se carga dos veces para el mismo proveedor (RN-29).';
COMMENT ON COLUMN recepciones.advertencias_lectura IS 'Lo que la lectura del PDF no pudo leer o debe revisar el empleado (número, fecha, total, líneas sin cantidad o que no cuadran).';
COMMENT ON COLUMN recepciones.fecha IS 'Día en que llegó la mercancía y se cargó la factura: desde aquí se cuentan los días de crédito (RN-30).';
COMMENT ON COLUMN recepciones.fecha_vencimiento_pago IS 'fecha + días de crédito del proveedor (copiados al confirmar). El calendario de pagos agenda la obligación con esta fecha (RF-COM-07).';
-- RN-29: una factura del proveedor se carga una sola vez (las descartadas no cuentan).
CREATE UNIQUE INDEX ux_recepciones_factura ON recepciones (tenant_id, proveedor_id, numero_factura_proveedor)
    WHERE numero_factura_proveedor IS NOT NULL AND estado <> 'descartada';
-- RN-29: tampoco el mismo PDF (misma huella).
CREATE UNIQUE INDEX ux_recepciones_archivo ON recepciones (tenant_id, proveedor_id, archivo_sha256)
    WHERE archivo_sha256 IS NOT NULL AND estado <> 'descartada';

CREATE TABLE recepcion_detalles (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    recepcion_id            uuid            NOT NULL REFERENCES recepciones(id) ON DELETE CASCADE,
    orden_compra_detalle_id uuid            REFERENCES orden_compra_detalles(id),
    producto_id             uuid            REFERENCES productos(id),
    linea                   integer         NOT NULL,
    referencia_proveedor    varchar(60),
    descripcion_factura     varchar(300),
    incluida                boolean         NOT NULL DEFAULT true,
    cantidad                numeric(12,3)   NOT NULL CHECK (cantidad > 0),
    costo_unitario          numeric(14,2)   NOT NULL CHECK (costo_unitario >= 0),
    precio_venta_anterior   numeric(14,2),
    precio_venta_nuevo      numeric(14,2)   CHECK (precio_venta_nuevo IS NULL OR precio_venta_nuevo > 0)
);
COMMENT ON TABLE recepcion_detalles IS 'Líneas de la recepción con lo que el empleado revisó: producto, si la línea llegó (incluida), costo de la factura y el precio de venta validado (RF-COM-10). Se reemplazan mientras la recepción está en revisión.';
COMMENT ON COLUMN recepcion_detalles.producto_id IS 'NULL solo para líneas leídas de una factura que no se reconocieron (RF-COM-11). Para confirmar, toda línea incluida debe tener producto.';


-- @modulo: Calendario de pagos
-- -----------------------------------------------------------------------------

CREATE TABLE obligaciones (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    sucursal_id             uuid            REFERENCES sucursales(id),
    nombre                  varchar(120)    NOT NULL,
    descripcion             varchar(300),
    categoria_gasto_id      uuid            NOT NULL REFERENCES categorias_gasto(id),
    proveedor_id            uuid            REFERENCES proveedores(id),
    recepcion_id            uuid            UNIQUE REFERENCES recepciones(id),
    monto_estimado          numeric(14,2)   NOT NULL CHECK (monto_estimado > 0),
    tipo                    varchar(15)     NOT NULL
                            CHECK (tipo IN ('unica','recurrente')),
    frecuencia              varchar(15)
                            CHECK (frecuencia IN ('semanal','quincenal','mensual','bimestral','trimestral','anual')),
    dia_vencimiento         integer         CHECK (dia_vencimiento BETWEEN 1 AND 31),
    fecha_inicio            date            NOT NULL,
    fecha_fin               date,
    dias_aviso              integer         NOT NULL DEFAULT 3 CHECK (dias_aviso BETWEEN 0 AND 60),
    notificar_whatsapp      boolean         NOT NULL DEFAULT true,
    activa                  boolean         NOT NULL DEFAULT true,
    creado_por              uuid            NOT NULL REFERENCES usuarios(id),
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    actualizado_en          timestamptz,
    CHECK (tipo = 'unica' OR frecuencia IS NOT NULL),
    CHECK (fecha_fin IS NULL OR fecha_fin >= fecha_inicio)
);
COMMENT ON TABLE obligaciones IS 'Pago del negocio: arriendo, servicios, nómina o la factura de un proveedor (recepcion_id, RF-COM-07). Las ocurrencias se calculan con la regla (fecha_inicio + frecuencia); solo se guardan las ajustadas, pagadas u omitidas.';
COMMENT ON COLUMN obligaciones.dia_vencimiento IS 'Frecuencias por meses: día del mes de fecha_inicio; en meses más cortos vence el último día. Semanal y quincenal cuentan 7 y 15 días.';

CREATE TABLE obligacion_pagos (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    obligacion_id           uuid            NOT NULL REFERENCES obligaciones(id),
    fecha_original          date            NOT NULL,
    fecha_vencimiento       date            NOT NULL,
    monto                   numeric(14,2)   NOT NULL CHECK (monto > 0),
    estado                  varchar(15)     NOT NULL DEFAULT 'pendiente'
                            CHECK (estado IN ('pendiente','pagado','omitido')),
    pagado_en               date,
    monto_pagado            numeric(14,2)   CHECK (monto_pagado IS NULL OR monto_pagado > 0),
    gasto_id                uuid            UNIQUE REFERENCES gastos(id),
    actualizado_por         uuid            REFERENCES usuarios(id),
    actualizado_en          timestamptz,
    UNIQUE (obligacion_id, fecha_original),
    CHECK (estado <> 'pagado' OR (gasto_id IS NOT NULL AND pagado_en IS NOT NULL))
);
COMMENT ON TABLE obligacion_pagos IS 'Ocurrencia guardada porque se ajustó (RF-CAL-03), se pagó (RF-CAL-04, crea el gasto) o se omitió. fecha_original = la que da la regla; fecha_vencimiento puede moverse. "vencido" se calcula con la fecha de hoy.';
CREATE INDEX ix_obligacion_pagos_venc ON obligacion_pagos (tenant_id, estado, fecha_vencimiento);


-- @modulo: Notificaciones
-- -----------------------------------------------------------------------------

CREATE TABLE eventos_notificacion (
    codigo                  varchar(50)     PRIMARY KEY,
    nombre                  varchar(120)    NOT NULL,
    descripcion             varchar(300),
    destinatario_defecto    varchar(20)     NOT NULL
                            CHECK (destinatario_defecto IN ('dueno','vendedores','responsable','solicitante','cliente','todos')),
    canal_inapp_defecto     boolean         NOT NULL DEFAULT true,
    canal_push_defecto      boolean         NOT NULL DEFAULT true,
    canal_whatsapp_defecto  boolean         NOT NULL DEFAULT false
);
COMMENT ON TABLE eventos_notificacion IS 'Catálogo global: VENTA_REGISTRADA, PRODUCTO_MODIFICADO, PAGO_PROXIMO, DIA_SIN_GANANCIA, RESUMEN_PERIODICO...';

CREATE TABLE plantillas_whatsapp (
    id                      uuid            PRIMARY KEY,
    evento_codigo           varchar(50)     NOT NULL REFERENCES eventos_notificacion(codigo),
    content_sid             varchar(64)     NOT NULL,
    idioma                  varchar(10)     NOT NULL DEFAULT 'es',
    categoria_meta          varchar(20)     NOT NULL DEFAULT 'utility'
                            CHECK (categoria_meta IN ('utility','marketing','authentication')),
    cuerpo_ejemplo          text,
    activa                  boolean         NOT NULL DEFAULT true
);
COMMENT ON COLUMN plantillas_whatsapp.content_sid IS 'Identificador de la Content Template aprobada en Twilio (HX...).';
COMMENT ON TABLE plantillas_whatsapp IS 'Todavía no se crea: por ahora el Content SID de cada evento va en la configuración del servidor (Twilio:Plantillas, D-15).';

CREATE TABLE reglas_notificacion (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    evento_codigo           varchar(50)     NOT NULL REFERENCES eventos_notificacion(codigo),
    canal_inapp             boolean         NOT NULL DEFAULT true,
    canal_push              boolean         NOT NULL DEFAULT true,
    canal_whatsapp          boolean         NOT NULL DEFAULT false,
    parametros              jsonb           NOT NULL DEFAULT '{}'::jsonb,
    activa                  boolean         NOT NULL DEFAULT true,
    UNIQUE (tenant_id, evento_codigo)
);
COMMENT ON COLUMN reglas_notificacion.parametros IS 'Ej.: {"umbral_margen_pct": 10} o {"frecuencia_resumen": "semanal", "dia": "lunes"}.';

CREATE TABLE preferencias_notificacion (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    evento_codigo           varchar(50)     NOT NULL REFERENCES eventos_notificacion(codigo),
    recibir_push            boolean         NOT NULL DEFAULT true,
    recibir_whatsapp        boolean         NOT NULL DEFAULT true,
    UNIQUE (usuario_id, evento_codigo)
);

CREATE TABLE horarios_silencio (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    usuario_id              uuid            NOT NULL UNIQUE REFERENCES usuarios(id),
    desde                   time            NOT NULL,
    hasta                   time            NOT NULL,
    CHECK (desde <> hasta)
);
COMMENT ON TABLE horarios_silencio IS 'Horario sin push ni WhatsApp de cada usuario, en la hora de la empresa; puede cruzar la medianoche (22:00 a 06:00). Lo que llega en silencio sale al terminar (RF-NOT-05).';

CREATE TABLE dispositivos_usuario (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            REFERENCES tenants(id),
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    token_fcm               varchar(500)    NOT NULL UNIQUE,
    plataforma              varchar(10)     NOT NULL
                            CHECK (plataforma IN ('android','web','ios')),
    descripcion             varchar(150),
    activo                  boolean         NOT NULL DEFAULT true,
    ultimo_uso              timestamptz     NOT NULL DEFAULT now()
);

CREATE TABLE notificaciones (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            REFERENCES tenants(id),
    usuario_id              uuid            NOT NULL REFERENCES usuarios(id),
    evento_codigo           varchar(50)     NOT NULL REFERENCES eventos_notificacion(codigo),
    titulo                  varchar(120)    NOT NULL,
    mensaje                 varchar(500)    NOT NULL,
    entidad_tipo            varchar(30),
    entidad_id              uuid,
    clave                   varchar(120),
    leida                   boolean         NOT NULL DEFAULT false,
    leida_en                timestamptz,
    creado_en               timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON TABLE notificaciones IS 'Centro de notificaciones in-app (campanita). Toda notificación queda aquí, sin importar el canal.';
CREATE INDEX ix_notificaciones_usuario ON notificaciones (usuario_id, leida, creado_en DESC);
CREATE UNIQUE INDEX ux_notificaciones_clave ON notificaciones (usuario_id, evento_codigo, clave) WHERE clave IS NOT NULL;
COMMENT ON COLUMN notificaciones.clave IS 'Evita repetir un aviso programado (ej. pago:<obligación>:<fecha>:proximo): un usuario lo recibe una sola vez.';

CREATE TABLE envios_notificacion (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            REFERENCES tenants(id),
    notificacion_id         uuid            NOT NULL REFERENCES notificaciones(id),
    canal                   varchar(10)     NOT NULL
                            CHECK (canal IN ('push','whatsapp')),
    destino                 varchar(500)    NOT NULL,
    dispositivo_id          uuid            REFERENCES dispositivos_usuario(id),
    proveedor_mensaje_id    varchar(200),
    estado                  varchar(15)     NOT NULL DEFAULT 'pendiente'
                            CHECK (estado IN ('pendiente','enviado','entregado','leido','fallido','omitido')),
    intentos                smallint        NOT NULL DEFAULT 0,
    error                   varchar(500),
    costo_usd               numeric(10,5),
    programado_para         timestamptz     NOT NULL DEFAULT now(),
    enviado_en              timestamptz,
    creado_en               timestamptz     NOT NULL DEFAULT now(),
    actualizado_en          timestamptz
);
CREATE INDEX ix_envios_notificacion_cola ON envios_notificacion (estado, programado_para);
COMMENT ON COLUMN envios_notificacion.programado_para IS 'Cuándo sale: al crearse, al terminar el horario de silencio o en el siguiente reintento (1, 2, 4, 8 min; máx. 5 intentos).';
CREATE INDEX ix_envios_notificacion_mensaje ON envios_notificacion (proveedor_mensaje_id) WHERE proveedor_mensaje_id IS NOT NULL;
COMMENT ON COLUMN envios_notificacion.estado IS 'omitido = no se intentó: canal sin configurar, sin plantilla aprobada o tope de WhatsApp alcanzado (el motivo queda en error).';
COMMENT ON COLUMN envios_notificacion.proveedor_mensaje_id IS 'SID del mensaje en Twilio o message id de FCM (para webhooks de estado).';

CREATE TABLE uso_whatsapp_mensual (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            NOT NULL REFERENCES tenants(id),
    periodo                 date            NOT NULL,
    mensajes_enviados       integer         NOT NULL DEFAULT 0,
    costo_usd               numeric(12,5)   NOT NULL DEFAULT 0,
    UNIQUE (tenant_id, periodo),
    CHECK (EXTRACT(DAY FROM periodo) = 1)
);
COMMENT ON TABLE uso_whatsapp_mensual IS 'Contador para el tope mensual por plan (planes.max_whatsapp_mes). Suma avisos al empresario y recordatorios a clientes. periodo = primer día del mes.';


-- @modulo: Auditoría
-- -----------------------------------------------------------------------------

CREATE TABLE auditoria (
    id                      uuid            PRIMARY KEY,
    tenant_id               uuid            REFERENCES tenants(id),
    usuario_id              uuid            REFERENCES usuarios(id),
    impersonado_por         uuid            REFERENCES usuarios(id),
    accion                  varchar(40)     NOT NULL,
    entidad                 varchar(50)     NOT NULL,
    entidad_id              uuid,
    valores_anteriores      jsonb,
    valores_nuevos          jsonb,
    ip                      varchar(45),
    fecha                   timestamptz     NOT NULL DEFAULT now()
);
COMMENT ON TABLE auditoria IS 'Quién hizo qué, cuándo y desde qué IP, en la misma transacción del cambio. accion: crear, modificar, eliminar, reactivar o estado_<nuevo> (estado_anulada, estado_cerrada...). Solo inserción. impersonado_por = Super Admin actuando en soporte.';
COMMENT ON COLUMN auditoria.valores_anteriores IS 'Al modificar: solo los campos que cambiaron. Nunca contraseñas, hashes ni tokens.';
CREATE INDEX ix_auditoria_entidad ON auditoria (tenant_id, entidad, entidad_id);
CREATE INDEX ix_auditoria_fecha ON auditoria (tenant_id, fecha);
-- Para borrar lo de hace más de 5 años sin leer toda la tabla (D-40).
CREATE INDEX ix_auditoria_fecha_antigua ON auditoria USING brin (fecha);
