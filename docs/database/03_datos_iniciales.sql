-- =============================================================================
--  Script 03: DATOS INICIALES DE PLATAFORMA (catálogos globales)
--  Ejecutar después de 01_schema.sql. Los UUID son fijos para poder
--  referenciarlos desde migraciones y pruebas.
-- =============================================================================

-- Planes -----------------------------------------------------------------------
INSERT INTO planes (id, codigo, nombre, precio_mensual, max_usuarios, max_sucursales, max_productos, max_whatsapp_mes, caracteristicas) VALUES
('00000000-0000-7000-8000-000000000001','BASICO','Básico',0, 3, 1, 3000,  60, '{"whatsapp": true, "multi_sucursal": false, "cartera": true, "roles_personalizados": false}'),
('00000000-0000-7000-8000-000000000002','PRO',   'Pro',   0,10, 3,20000, 300, '{"whatsapp": true, "multi_sucursal": true,  "cartera": true, "roles_personalizados": true}');

-- Plantillas de industria ------------------------------------------------------
INSERT INTO plantillas_industria (id, codigo, nombre, descripcion, usa_compatibilidad, esquema_atributos) VALUES
('00000000-0000-7000-8001-000000000001','REPUESTOS_AUTO','Repuestos automotrices',
 'Almacenes de repuestos para carro y moto', true,
 '[{"clave":"referencia_oem","etiqueta":"Referencia OEM","tipo":"texto"},
   {"clave":"referencias_alternas","etiqueta":"Referencias alternas","tipo":"lista"},
   {"clave":"lado","etiqueta":"Lado","tipo":"opcion","opciones":["Izquierdo","Derecho","Delantero","Trasero","N/A"]},
   {"clave":"origen","etiqueta":"Origen","tipo":"opcion","opciones":["Original","Homologado","Genérico"]},
   {"clave":"garantia_meses","etiqueta":"Garantía (meses)","tipo":"numero"}]'),
('00000000-0000-7000-8001-000000000002','GENERICO','Comercio general',
 'Plantilla base sin atributos especiales', false, '[]');

-- Permisos ---------------------------------------------------------------------
INSERT INTO permisos (id, codigo, modulo, descripcion) VALUES
('00000000-0000-7000-8002-000000000001','usuarios.gestionar','Plataforma','Crear, editar y bloquear usuarios del negocio'),
('00000000-0000-7000-8002-000000000002','sucursales.gestionar','Plataforma','Crear y editar sucursales'),
('00000000-0000-7000-8002-000000000003','productos.ver','Catalogo','Consultar productos, precio y stock'),
('00000000-0000-7000-8002-000000000004','productos.gestionar','Catalogo','Crear y editar productos y precios'),
('00000000-0000-7000-8002-000000000005','productos.ver_costos','Catalogo','Ver costos y márgenes'),
('00000000-0000-7000-8002-000000000006','inventario.importar','Importacion','Importar Excel y completar pendientes'),
('00000000-0000-7000-8002-000000000007','proveedores.gestionar','Proveedores','Crear y editar proveedores'),
('00000000-0000-7000-8002-000000000008','inventario.contar','Inventario','Registrar cantidades en conteos asignados'),
('00000000-0000-7000-8002-000000000009','inventario.ajustar','Inventario','Aprobar conteos y hacer ajustes'),
('00000000-0000-7000-8002-000000000010','ventas.registrar','Ventas','Registrar ventas de contado y crédito'),
('00000000-0000-7000-8002-000000000011','ventas.anular','Ventas','Anular ventas y registrar devoluciones'),
('00000000-0000-7000-8002-000000000012','ventas.facturacion','Ventas','Marcar ventas como facturadas'),
('00000000-0000-7000-8002-000000000013','cartera.ver','Cartera','Consultar créditos y saldos'),
('00000000-0000-7000-8002-000000000014','cartera.abonar','Cartera','Registrar abonos y gestiones de cobro'),
('00000000-0000-7000-8002-000000000015','cartera.gestionar','Cartera','Cupos, anulación y castigo de créditos'),
('00000000-0000-7000-8002-000000000016','caja.operar','Caja','Abrir y cerrar su propia caja'),
('00000000-0000-7000-8002-000000000017','caja.supervisar','Caja','Ver todas las cajas y aprobar diferencias'),
('00000000-0000-7000-8002-000000000018','gastos.registrar','Finanzas','Registrar gastos'),
('00000000-0000-7000-8002-000000000019','finanzas.ver','Finanzas','Ver flujo de caja, márgenes y utilidad'),
('00000000-0000-7000-8002-000000000020','compras.gestionar','Compras','Faltantes, órdenes de compra, recepción y export'),
('00000000-0000-7000-8002-000000000021','calendario.gestionar','Calendario','Crear y ajustar obligaciones de pago'),
('00000000-0000-7000-8002-000000000022','calendario.ver','Calendario','Ver el calendario de pagos'),
('00000000-0000-7000-8002-000000000023','reportes.ver','Reportes','Dashboards y exportaciones'),
('00000000-0000-7000-8002-000000000024','notificaciones.configurar','Notificaciones','Reglas de notificación del negocio'),
('00000000-0000-7000-8002-000000000025','auditoria.ver','Auditoria','Consultar la bitácora de auditoría'),
('00000000-0000-7000-8002-000000000026','cartera.aprobar','Cartera','Aprobar o rechazar el primer crédito de un cliente y habilitarlo'),
('00000000-0000-7000-8002-000000000027','cartera.politicas','Cartera','Configurar intereses, recargos, aprobación y recordatorios de crédito'),
('00000000-0000-7000-8002-000000000028','cartera.condonar','Cartera','Condonar recargos por mora'),
('00000000-0000-7000-8002-000000000029','empresa.configurar','Plataforma','Configurar las reglas del negocio (stock negativo, ventas)'),
('00000000-0000-7000-8002-000000000030','ventas.descuento_libre','Ventas','Dar descuentos sin el tope de porcentaje del vendedor');

-- UVT 2026 (DIAN): 5 UVT = $261.870 marca la venta que requiere factura electrónica.
INSERT INTO valores_uvt (anio, valor, actualizado_en) VALUES (2026, 52374, '2026-01-01T00:00:00Z');

-- Roles base del sistema (tenant_id NULL) --------------------------------------
INSERT INTO roles (id, tenant_id, codigo, nombre, descripcion, es_sistema) VALUES
('00000000-0000-7000-8003-000000000001', NULL, 'DUENO',   'Dueño',    'Acceso total a su negocio', true),
('00000000-0000-7000-8003-000000000002', NULL, 'VENDEDOR','Vendedor', 'Vende, consulta stock, maneja su caja; no ve costos', true);

-- Dueño: todos los permisos
INSERT INTO rol_permisos (rol_id, permiso_id)
SELECT '00000000-0000-7000-8003-000000000001', id FROM permisos;

-- Vendedor: permisos operativos
INSERT INTO rol_permisos (rol_id, permiso_id)
SELECT '00000000-0000-7000-8003-000000000002', id FROM permisos
WHERE codigo IN ('productos.ver','inventario.contar','ventas.registrar','cartera.ver',
                 'cartera.abonar','caja.operar','gastos.registrar','calendario.ver');

-- Eventos de notificación (matriz de canales) -----------------------------------
INSERT INTO eventos_notificacion (codigo, nombre, destinatario_defecto, canal_inapp_defecto, canal_push_defecto, canal_whatsapp_defecto, descripcion) VALUES
('VENTA_REGISTRADA',       'Venta realizada',                 'dueno',      true, true,  false, 'Vendedor, total, tipo (contado/crédito)'),
('VENTA_ANULADA',          'Venta anulada o devolución',      'dueno',      true, true,  false, NULL),
('CIERRE_CAJA_DIFERENCIA', 'Cierre de caja con diferencia',   'dueno',      true, true,  false, NULL),
('STOCK_BAJO',             'Productos bajo stock mínimo',     'dueno',      true, true,  false, 'Agrupado, máximo uno cada X horas'),
('IMPORTACION_PENDIENTES', 'Productos pendientes por completar','dueno',    true, true,  false, NULL),
('PRODUCTO_MODIFICADO',    'Cambio en un producto',           'vendedores', true, true,  false, 'Precio, nombre o estado'),
('CALENDARIO_MODIFICADO',  'Cambio en fecha de pago o recibo','vendedores', true, true,  false, NULL),
('CREDITO_NUEVO',          'Nueva venta a crédito',           'dueno',      true, true,  false, NULL),
('CREDITO_POR_APROBAR',    'Primer crédito de un cliente por aprobar','dueno', true, true, false, 'El Dueño aprueba o rechaza desde la notificación'),
('CREDITO_SOLICITUD_RESUELTA','Solicitud de crédito aprobada o rechazada','solicitante', true, true, false, 'Le llega al vendedor que la pidió'),
('RECORDATORIO_PAGO_CLIENTE','Recordatorio informativo de pago al cliente','cliente', false, false, true, 'WhatsApp al cliente final; sin link de pago; respeta Ley 2300'),
('CREDITO_VENCIDO',        'Crédito de cliente vencido',      'responsable',true, true,  false, 'Para hacer seguimiento de cobro'),
('PAGO_PROXIMO',           'Pago del negocio próximo a vencer','dueno',     true, true,  true,  'N días antes (obligaciones.dias_aviso)'),
('PAGO_VENCIDO',           'Pago del negocio vencido',        'dueno',      true, true,  true,  NULL),
('DIA_SIN_GANANCIA',       'Día sin ganancia',                'dueno',      true, false, true,  'Utilidad <= 0 o margen bajo el umbral'),
('RESUMEN_PERIODICO',      'Resumen económico periódico',     'dueno',      true, false, true,  'Semanal y/o mensual'),
('TOPE_WHATSAPP',          'Tope mensual de WhatsApp',        'dueno',      true, true,  false, 'Al 80 % y al 100 % del tope del plan (RF-NOT-06)');
