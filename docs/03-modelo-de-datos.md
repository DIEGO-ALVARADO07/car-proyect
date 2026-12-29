# Modelo de datos (MER)

**Versión:** 0.2 · **Fecha:** 2026-12-08 · **Motor:** PostgreSQL 18 · **Tablas:** 63 en 12 módulos

> v0.2: políticas de crédito (intereses y recargos), aprobación del primer crédito, cargos por mora, recordatorios informativos al cliente, festivos y tasa de usura.

## 1. Archivos

| Archivo | Para qué |
|---|---|
| [database/01_schema.sql](database/01_schema.sql) | **Script principal**: tablas, llaves, restricciones e índices. Es el que se importa en otras herramientas para graficar. |
| [database/02_seguridad_rls.sql](database/02_seguridad_rls.sql) | Row Level Security, rol de la aplicación y función de login (solo PostgreSQL). |
| [database/03_datos_iniciales.sql](database/03_datos_iniciales.sql) | Planes, plantillas de industria, permisos, roles base y eventos de notificación. |
| [database/diagramas/](database/diagramas/) | Imágenes PNG y SVG de cada diagrama, y su fuente Mermaid (`.mmd`). |

### Cómo graficarlo en otra herramienta
| Herramienta | Pasos |
|---|---|
| **dbdiagram.io** | *Import* → *PostgreSQL* → pegar `01_schema.sql`. |
| **DBeaver** | Ejecutar `01_schema.sql` en una BD PostgreSQL → clic derecho en el esquema → *View Diagram*. |
| **pgModeler** | *Import* desde una BD donde se ejecutó el script. |
| **DataGrip** | Ejecutar el script → clic derecho en el esquema → *Diagrams* → *Show Diagram*. |
| **draw.io** | *Arrange* → *Insert* → *Advanced* → *SQL* (importa las tablas; las relaciones se dibujan a mano). |
| **GitHub / VS Code** | Los archivos `.mmd` y los bloques `mermaid` se ven como diagrama directamente. |

El script usa solo SQL estándar en las tablas (tipos comunes, `CHECK` en lugar de `ENUM`, llaves en línea) para que los importadores lo entiendan. Lo específico de PostgreSQL está en los scripts 02 y 03.

---

## 2. Mapa general

![Mapa general de entidades por módulo](database/diagramas/00_mapa_general.png)

Las flechas van de la tabla padre a la tabla hija (relación 1 → N). Para que se lea, se omiten `tenant_id`, `sucursal_id` y las columnas de auditoría que apuntan a `usuarios` (están en casi todas las tablas). El detalle de cada módulo con columnas y cardinalidad está abajo.

**Notación de los diagramas de módulo (pata de gallo):** `||` uno y solo uno · `|o` cero o uno · `o{` cero o muchos · `o|` cero o uno (relación 1 a 1).

---

## 3. Módulos

### 3.1 Plataforma y seguridad
![Plataforma](database/diagramas/01_plataforma_y_seguridad.png)

| Tabla | Propósito |
|---|---|
| `planes` | Planes del SaaS y sus límites (usuarios, sucursales, productos, WhatsApp/mes) y *feature flags*. |
| `plantillas_industria` | Atributos extra del producto según el tipo de negocio. Es lo que hace genérico al sistema. |
| `tenants` | Cada empresa cliente. |
| `sucursales` | Puntos de venta/bodegas. El cliente 1 tiene una, pero el modelo admite varias. |
| `usuarios` | Usuarios. `tenant_id` nulo solo para el Super Admin. Incluye % de descuento máximo; `telefono` es el número para WhatsApp. |
| `roles`, `permisos`, `rol_permisos`, `usuario_roles` | Autorización por permisos. Roles base (DUEÑO, VENDEDOR) con `tenant_id` nulo. |
| `usuario_sucursales` | En qué sucursales opera cada usuario. |
| `refresh_tokens` | Sesiones renovables y revocables. |
| `tokens_cuenta` | Enlaces de un solo uso que llegan por correo: invitación (72 h, crear la contraseña) y recuperación (1 h). Solo se guarda el hash (D-17). |
| `consecutivos` | Numeración legible por empresa y sucursal (V-000123, OC-000045), sin saltos: el número se toma dentro de la transacción del documento. |
| `configuraciones_empresa` | Reglas que decide el Dueño (permitir stock negativo). Tabla aparte porque `tenants` solo la modifica el Super Admin. |
| `valores_uvt` | UVT de cada año; marca las ventas de 5 UVT o más como "requiere factura electrónica". |
| `festivos` | Catálogo global de festivos (lo carga el Super Admin). Evita recordatorios de cobro en festivos. |
| `tasas_usura` | Tope legal (efectivo anual) que certifica la Superfinanciera para cada periodo; lo carga el Super Admin y los periodos no se cruzan. Ninguna política ni crédito puede superar la tasa vigente. |

### 3.2 Catálogo
![Catálogo](database/diagramas/02_catalogo.png)

| Tabla | Propósito |
|---|---|
| `productos` | Producto con `estado` (activo / **pendiente** / inactivo), `campos_faltantes` y `atributos` (JSONB según la plantilla). |
| `categorias` | Jerárquica (categoría padre). |
| `marcas` | Marca del repuesto/producto. |
| `compatibilidades_producto` | Vehículos compatibles (marca, línea, años, motor). Solo si la plantilla lo usa. |
| `busqueda_productos` | Texto de búsqueda de cada producto, con índice de trigramas (RF-CAT-04). Se calcula solo: ver la decisión en la sección 4. |
| `producto_imagenes` | Fotos. **Todavía no se crea**: los productos no tienen fotos por ahora. |
| `historial_precios` | Cada cambio de precio o costo, con origen y usuario. |

### 3.3 Proveedores
![Proveedores](database/diagramas/03_proveedores.png)

| Tabla | Propósito |
|---|---|
| `proveedores` | Con `codigo` (alias) opcional y único por empresa. |
| `producto_proveedores` | Proveedor principal + alternos por producto, con costo y referencia del proveedor. Índice único parcial: un solo principal por producto. |
| `proveedor_marcas` | Marcas que maneja cada proveedor (muchos a muchos: dos proveedores pueden tener la misma marca). Sugiere proveedores al asignarlos y agrupa por marca la vista por proveedor. |

> **Marcas y productos (RN-24 a RN-26):** cada marca es un producto distinto, con su propia referencia, precio, costo y stock. `productos.marca_id` dice de qué marca es; `proveedor_marcas` dice qué marcas maneja cada proveedor; `producto_proveedores` guarda cuánto cobra y qué referencia usa cada proveedor por ese producto.

### 3.4 Importación de inventario
![Importación](database/diagramas/04_importacion_de_inventario.png)

| Tabla | Propósito |
|---|---|
| `importaciones_inventario` | Cada archivo subido, con contadores (ok, pendientes, duplicadas, error) y quién lo confirmó. Las que están en `procesando` son la cola del servicio en segundo plano. Con `eliminada_en`, la empresa ya no la ve ni tiene sus productos: el Super Admin puede reactivarla y a los 15 días se borra con sus filas (D-44). |
| `importacion_filas` | Cada fila del Excel con sus datos originales, resultado, errores y el producto creado o actualizado. Garantiza que **ninguna fila se pierde**. |
| `importacion_productos_eliminados` | Copia de los productos que se fueron al eliminar su importación (D-44): con ella el Super Admin los devuelve durante 15 días. La API no la lee ni la escribe; solo las funciones de la base. |

### 3.5 Inventario
![Inventario](database/diagramas/05_inventario.png)

| Tabla | Propósito |
|---|---|
| `movimientos_inventario` | **Kardex**: fuente de verdad del stock; solo inserción. |
| `existencias` | Stock actual por producto y sucursal (caché del kardex para consultas rápidas). |
| `conteos_inventario`, `conteo_detalles` | Conteos físicos; al aprobar, cada diferencia genera un movimiento de ajuste. |

### 3.6 Caja y finanzas
![Caja y finanzas](database/diagramas/06_caja_y_finanzas.png)

| Tabla | Propósito |
|---|---|
| `cajas` | Una caja por vendedor en cada sucursal (se crea al abrir caja por primera vez). |
| `sesiones_caja` | Turno: apertura, cierre, efectivo esperado vs contado, diferencia con justificación. Índices únicos: una sola sesión abierta por caja y por vendedor. |
| `movimientos_caja` | Libro de caja (ventas, abonos, gastos, retiros). Solo **registra**; la app no procesa pagos. |
| `categorias_gasto`, `gastos` | Gastos del negocio por categoría. Si se pagan desde la caja salen del arqueo (`sesion_caja_id`); si no, solo cuentan en el flujo de caja. El pago de una obligación crea su gasto. |
| `resumenes_diarios` | Foto del día: ventas, costo, margen, gastos, utilidad, abonos, flujo neto. **Todavía no se crea**: el panel de finanzas y los avisos de día sin ganancia y resumen se calculan en vivo desde ventas, gastos, abonos y el libro de caja (D-13, D-15). |

### 3.7 Clientes y ventas
![Clientes y ventas](database/diagramas/07_clientes_y_ventas.png)

| Tabla | Propósito |
|---|---|
| `clientes` | **Registro, no usuario** (no inicia sesión). Autorización de datos (Ley 1581), canales autorizados de cobro: WhatsApp, llamada y correo (Ley 2300), cupo y `credito_habilitado` (quién y cuándo lo aprobó). |
| `autorizaciones_cliente` | La **prueba** de cada autorización, cambio de canal o retiro: fecha, quién la registró, el texto mostrado y el número o correo autorizado. Solo inserción. |
| `ventas` | `tipo` contado/crédito, número consecutivo por sucursal, `costo_total` congelado, `requiere_factura_electronica` (≥ 5 UVT), `estado_facturacion` y `numero_factura_externa`. `CHECK`: crédito exige cliente; total = subtotal − descuentos. |
| `venta_detalles` | Copia de referencia, descripción, precio y costo del momento. |
| `venta_pagos` | Métodos de pago de la venta (puede ser mixto). |
| `devoluciones`, `devolucion_detalles` | Devoluciones parciales o totales, con o sin reingreso al stock. |

### 3.8 Cartera (ventas a crédito)
![Cartera](database/diagramas/08_cartera_ventas_a_credito.png)

| Tabla | Propósito |
|---|---|
| `politicas_credito` | Una por empresa (llave = `tenant_id`; sin fila valen los valores por defecto): aprobación del primer crédito, bloqueo por mora, horas de validez de la solicitud, tipo y tasa de interés, recargo por mora, días de gracia y recordatorios. La define el Dueño. |
| `solicitudes_credito` | Primer crédito de un cliente pendiente de aprobación: guarda el carrito (jsonb, con los precios ofrecidos y la cuota inicial) y el plan; al aprobarse genera la venta (1 a 1). Una sola pendiente por cliente; vence a las N horas de la política. Pertenece al módulo Ventas. |
| `creditos` | Uno por venta a crédito (1 a 1 con `ventas`): valor, cuota inicial, **copia de las condiciones** (tipo y tasa de interés, tasa efectiva anual real del plan, recargo, gracia), intereses y recargos totales, saldo, estado y responsable. Se guardan `al_dia`, `pagado` y `anulado`; *vencido* se calcula con la fecha de hoy. |
| `credito_cuotas` | Plan de pagos con capital, interés, recargos y lo pagado por cuota. *Vencida* se calcula con la fecha de hoy. |
| `cargos_credito` | Recargos por mora aplicados (automáticos o manuales), con opción de condonar. |
| `abonos` | Pagos registrados con número consecutivo por sucursal (A-000001); quedan ligados a la sesión de caja de quien los recibe (todos los métodos). |
| `gestiones_cobro` | Bitácora de seguimiento (no se edita ni se borra): canal, resultado y promesa de pago. `automatica` marca los recordatorios enviados por el sistema. |

La tabla `recordatorios_cobro` guarda cada recordatorio informativo al cliente por WhatsApp (preventivo, el día del vencimiento o de mora), uno por crédito, tipo y día; el que sale se enlaza 1 a 1 con su gestión de cobro automática y el que no, queda omitido con su motivo: sin autorización, fuera de horario, festivo, tope de WhatsApp o WhatsApp sin configurar (D-16).

### 3.9 Compras y pedidos
![Compras](database/diagramas/09_compras_y_pedidos.png)

| Tabla | Propósito |
|---|---|
| `ordenes_compra`, `orden_compra_detalles` | Pedido a UN proveedor (OC-000001 por sucursal), a mano o desde faltantes (una orden por proveedor). Se edita en borrador; pasa a parcial o recibida con lo que llega. Cada línea guarda la referencia y el costo esperado de ese proveedor. |
| `recepciones`, `recepcion_detalles` | Entrada de mercancía, total o parcial, con o sin orden, a mano o cargando la **factura PDF** del proveedor. Queda `en_revision` hasta que el empleado valida el precio de venta y la confirma; solo entonces suma stock, actualiza el costo promedio, el precio y el costo del proveedor, y fija `fecha_vencimiento_pago` = día de llegada + días de crédito (RN-27 a 30). Una factura (proveedor + número, o el mismo archivo por su huella `archivo_sha256`) se carga una sola vez. Desde el PDF (`origen = factura_pdf`) se guardan el archivo (`archivo_clave` en el almacén de archivos, nombre, tamaño y huella), el `total_factura` impreso (con IVA: es el valor del pago agendado) y las `advertencias_lectura` (lo que la lectura no pudo leer). Las líneas no reconocidas quedan sin `producto_id` hasta asociarlas (D-14). |

*Faltantes* no es una tabla: es una consulta de los productos con `stock_minimo` > 0 cuyo stock (suma de `existencias`, o de una sucursal) es ≤ mínimo, unida con `producto_proveedores`. Cantidad sugerida = máximo − stock; sin máximo, 2 × mínimo − stock.

### 3.10 Calendario de pagos
![Calendario](database/diagramas/10_calendario_de_pagos.png)

| Tabla | Propósito |
|---|---|
| `obligaciones` | Pago único o recurrente del negocio (semanal, quincenal, mensual, bimestral, trimestral, anual); la factura de una recepción confirmada crea la suya (`recepcion_id`, única). Las ocurrencias se calculan con la regla. |
| `obligacion_pagos` | Solo las ocurrencias ajustadas, pagadas u omitidas, identificadas por `fecha_original`; al pagarla se crea el `gasto` (1 a 1). *Vencido* se calcula con la fecha de hoy. |

### 3.11 Notificaciones
![Notificaciones](database/diagramas/11_notificaciones.png)

| Tabla | Propósito |
|---|---|
| `eventos_notificacion` | Catálogo global de eventos con canales por defecto. |
| `reglas_notificacion` | Configuración por empresa (canales y parámetros como el umbral de margen). |
| `preferencias_notificacion` | Lo que cada usuario quiere recibir. |
| `plantillas_whatsapp` | Plantillas aprobadas en Twilio (Content SID). **Todavía no se crea**: el SID de cada evento va en la configuración del servidor (D-15). |
| `horarios_silencio` | Horario sin push ni WhatsApp de cada usuario (hora de la empresa; puede cruzar la medianoche). Lo que llega en silencio sale al terminar. |
| `dispositivos_usuario` | Tokens FCM por celular o navegador. |
| `notificaciones` | Centro in-app (campanita). `clave` evita repetir un aviso programado al mismo usuario. |
| `envios_notificacion` | Cada envío push/WhatsApp a usuarios: estado (incluye *omitido* con su motivo), intentos, costo y `programado_para` (silencio y reintentos). Es la cola que atiende el despachador. |
| `uso_whatsapp_mensual` | Contador para el tope mensual del plan (avisos al empresario + recordatorios a clientes). |

### 3.12 Auditoría
![Auditoría](database/diagramas/12_auditoria.png)

`auditoria`: quién hizo qué, cuándo, desde qué IP, con valores antes/después (al modificar, solo lo que cambió; nunca contraseñas ni tokens); `impersonado_por` marca las acciones del Super Admin en modo soporte. La escribe un interceptor de EF Core en la misma transacción del cambio, para las entidades marcadas como auditables: productos y sus proveedores, ajustes de inventario, anulación y facturación de ventas, clientes, cierre de caja, anulación de créditos, política de crédito, recepciones (confirmar o descartar), usuarios, roles y permisos, sucursales, empresas, configuración, UVT y tasa de usura. Es de solo inserción.

---

## 4. Decisiones de diseño

| Decisión | Motivo |
|---|---|
| `tenant_id` en **todas** las tablas de negocio (incluso en las de detalle) | Permite aplicar RLS tabla por tabla sin joins y facilita mover una empresa a su propia BD en el futuro. |
| UUIDv7 generados por la app | Ordenables en el tiempo (buen rendimiento de índices), sin colisiones entre empresas y sin depender del motor. |
| Kardex inmutable + `existencias` como caché | Trazabilidad total; el stock se puede reconstruir siempre. Solo se borra la carga inicial de un producto sin uso al eliminar o deshacer su importación (D-44). |
| Copia de precio y **costo** en `venta_detalles` | El margen histórico no cambia si después se modifica el producto. |
| Venta y crédito separados (1 a 1) | La venta es el hecho comercial; el crédito es la deuda con su propio ciclo de vida (cuotas, abonos, mora). |
| `movimientos_caja` separado de ventas | La caja refleja **dinero** (contado, cuota inicial, abonos); las ventas reflejan **negocio** (incluye crédito). Así se distingue utilidad de flujo de efectivo. |
| `CHECK` en vez de `ENUM` | Portabilidad a otras herramientas y cambios sin migraciones complejas. |
| JSONB para atributos por industria | Un mismo esquema sirve a repuestos, ferreterías, farmacias, etc. |
| Los maestros pasan a **inactivos** y los documentos se **anulan**; ninguno se borra | No se pierde historia ni se rompen referencias. |
| Índices que empiezan por `tenant_id` y siguen con lo que filtra la pantalla | La RLS agrega la empresa a toda consulta: un índice que no empieza por ella no evita leer las demás empresas. `(tenant_id, fecha)` en ventas, abonos y movimientos de caja sirve al historial, al panel y al flujo de caja. |
| Texto de búsqueda guardado por producto, mantenido por **disparadores** | Buscar arma y compara el texto de todo el catálogo si no está guardado (D-38). El texto sale de cinco tablas y lo pueden cambiar varios módulos: con disparadores ninguno tiene que acordarse. |
| Los registros de paso tienen plazo y los borra la base, no la API | `notificaciones` y `envios_notificacion`, 6 meses; `refresh_tokens` y `tokens_cuenta`, 30 días después de vencer; `auditoria`, 5 años (D-40). |
| Condiciones del crédito copiadas desde `politicas_credito` | Si el Dueño cambia su política, los créditos ya otorgados no cambian. |
| Solicitud de crédito separada de la venta | El stock y la caja no se tocan hasta que el Dueño aprueba; si rechaza, no queda una venta anulada "basura". |

## 5. Pendiente de validar
- `01_schema.sql` describe el modelo y las migraciones de EF Core son las que se ejecutan. El 2026-12-24 se cargó el script en una base vacía y se comparó con la real: columnas y restricciones coinciden, salvo las tres tablas marcadas "todavía no se crea". Al cambiar una tabla se actualizan los dos.
