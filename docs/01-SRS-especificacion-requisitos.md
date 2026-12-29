# Especificación de Requisitos de Software (SRS)

**Producto:** Plataforma SaaS de Inventario, Ventas, Cartera y Caja (nombre comercial por definir)
**Versión del documento:** 0.1 — borrador para revisión
**Fecha:** 2026-12-08
**Estándar de referencia:** ISO/IEC/IEEE 29148 (sucesor de IEEE 830)

---

## 1. Introducción

### 1.1 Propósito
Este documento define **qué** debe hacer el sistema y **bajo qué condiciones**, antes de escribir código. Es la base para estimar, priorizar, diseñar, probar y aceptar cada entrega.

### 1.2 Alcance del producto
Aplicación web y Android, ofrecida como **SaaS multiempresa (multitenant)**, para que pequeños y medianos comercios:

- carguen y controlen su **inventario** (sin código de barras, con importación desde Excel);
- **registren ventas** de contado o a crédito, seleccionando los productos vendidos;
- lleven la **cartera** (ventas a crédito) y el seguimiento de cobro;
- controlen **caja y flujo de caja** diario: vendido, gastado y margen;
- gestionen **proveedores** (con código o alias) y generen **pedidos** de lo que falta, exportables a Excel;
- programen los **pagos del negocio** en un calendario;
- reciban **notificaciones** push (día a día) y por WhatsApp (avisos importantes).

Primer cliente: almacén de **repuestos de carro en Colombia**, con una sola sucursal. El diseño es **genérico por industria** para venderlo después a otro tipo de comercio.

### 1.3 Fuera de alcance (explícito)
| Tema | Decisión |
|---|---|
| Facturación electrónica (DIAN) | **No.** El negocio factura en su propio sistema. La app muestra el detalle de la venta para copiarlo y guarda el n.º de factura externa. |
| Procesar cobros o pagos (datáfono, pasarela, links de pago) | **No.** La app solo **registra** cómo pagó el cliente. |
| Código de barras / escáner | **No.** Los repuestos no tienen código escaneable. |
| Contabilidad (PUC, balances, impuestos) | **No.** Solo flujo de caja operativo y margen. |
| Venta sin internet (offline) | **No en el MVP.** Fase posterior (ver RNF-DISP-04). |
| App iOS nativa | **Fase posterior.** Usuarios iOS usan la web (instalable). |
| Cobro automático de la suscripción SaaS | **Fase posterior.** El Super Admin activa/suspende manualmente. |
| Acceso de los clientes finales | **No.** El "cliente" es solo un registro dentro de la app (para crédito, garantía y facturación); no tiene usuario ni contraseña. |
| Links o botones de pago en los mensajes | **No.** Los recordatorios por WhatsApp al cliente son **informativos**. |

### 1.4 Definiciones
| Término | Significado |
|---|---|
| **Tenant / Empresa** | Cada negocio cliente del SaaS. Sus datos están aislados de los demás. |
| **Sucursal** | Punto de venta o bodega de una empresa. El cliente 1 tiene una, pero el modelo admite varias. |
| **Super Admin** | Dueño de la plataforma (tú). Administra empresas, planes y plantillas. |
| **Dueño** | Administrador de una empresa. Ve costos, márgenes y finanzas. |
| **Vendedor** | Usuario operativo. Vende y maneja su caja. No ve costos. |
| **Kardex** | Registro de todos los movimientos de inventario (entradas y salidas). |
| **Producto pendiente** | Producto importado con datos incompletos; queda en la bandeja "Pendientes por completar". |
| **Crédito** | Cuenta por cobrar creada por una venta a crédito. |
| **Abono** | Pago parcial o total registrado sobre un crédito. |
| **Obligación** | Pago que el negocio debe hacer (arriendo, servicios, nómina, proveedor). |
| **Margen bruto** | Ventas − costo de lo vendido. |
| **Utilidad del día** | Margen bruto − gastos del día. |
| **MoSCoW** | Prioridad: **M**ust (obligatorio), **S**hould (importante), **C**ould (deseable), **W**on't now (no por ahora). |

### 1.5 Referencias
- Plan aprobado de flujo y stack (sesión 2026-12-08).
- [02-arquitectura-y-src.md](02-arquitectura-y-src.md) — arquitectura y estructura del código.
- [03-modelo-de-datos.md](03-modelo-de-datos.md) — MER y diccionario de datos.
- [04-vigilancia-tecnologica.md](04-vigilancia-tecnologica.md) — estado del arte, competencia y oportunidades.
- Ley 1581 de 2012 (Habeas Data), Ley 2300 de 2023 ("Dejen de fregar").

---

## 2. Descripción general

### 2.1 Perspectiva del producto
Sistema nuevo e independiente. Se integra con:
- **Twilio** (WhatsApp Business API) para mensajes importantes al empresario.
- **Firebase Cloud Messaging** para notificaciones push (Android y navegador).
- **Microsoft Excel** (archivos .xlsx) para importar inventario y exportar pedidos.

### 2.2 Usuarios y roles
| Rol | Quién | Necesidades clave | Dispositivo típico |
|---|---|---|---|
| Super Admin | Dueño de la plataforma | Dar de alta empresas, suspender, soporte, ver consumo | Web (PC) |
| Dueño | Empresario | Saber cuánto vendió, gastó y ganó; controlar inventario, cartera y pagos; pedir a proveedores | Web y Android |
| Vendedor | Empleado de mostrador | Encontrar rápido el repuesto, ver precio y stock, registrar la venta, manejar su caja | Android o PC de mostrador |
| Rol personalizado (fase 4) | Ej. Bodeguero | Solo conteos y recepción de mercancía | Android |

### 2.3 Funciones principales (resumen)
1. Gestión de empresas, sucursales, usuarios, roles y permisos.
2. Catálogo de productos genérico por industria (atributos configurables y compatibilidad vehicular para repuestos).
3. Importación de inventario por Excel y bandeja de pendientes.
4. Proveedores con código/alias y relación producto–proveedor.
5. Inventario con kardex, stock mínimo y conteos físicos.
6. Ventas de contado y a crédito, devoluciones y anulaciones.
7. Cartera: créditos, cuotas, abonos y gestiones de cobro.
8. Caja: apertura, movimientos, cierre y arqueo; gastos.
9. Flujo de caja y márgenes (diario, semanal, mensual).
10. Faltantes, órdenes de compra, recepción de mercancía (también cargando la factura PDF del proveedor) y exportación a Excel.
11. Calendario de pagos del negocio.
12. Notificaciones in-app, push y WhatsApp.
13. Auditoría.

### 2.4 Restricciones
- **R-01** Stack: .NET 10 LTS (API), PostgreSQL 18, Angular 22 + Ionic/Capacitor 8 (web y Android). Ver vigilancia tecnológica.
- **R-02** Un solo repositorio (monorepo) con backend y frontend separados.
- **R-03** Idioma de la interfaz: español (Colombia). Moneda: COP. Zona horaria por empresa (por defecto America/Bogota).
- **R-04** Hosting inicial de bajo costo (≈ US$15–30/mes).
- **R-05** WhatsApp únicamente con plantillas aprobadas por Meta vía Twilio.

### 2.5 Supuestos y dependencias
- **S-01** El negocio tiene internet estable en el punto de venta (MVP solo en línea).
- **S-02** El cliente 1 entrega su inventario en Excel (o lo adapta a la plantilla).
- **S-03** El empresario tiene un número de WhatsApp para recibir los avisos.
- **S-04** La cuenta de Twilio del Super Admin tiene un remitente de WhatsApp aprobado.

---

## 3. Requisitos funcionales

> Formato: **ID — Descripción** · Prioridad (MoSCoW) · Fase. Las fases están en [02-arquitectura-y-src.md](02-arquitectura-y-src.md#hoja-de-ruta).

### 3.1 Plataforma, empresas y seguridad (PLT)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-PLT-01 | El Super Admin crea una empresa con: nombre, NIT (opcional), plan, plantilla de industria, zona horaria y datos de contacto. | M | 0 |
| RF-PLT-02 | Al crear la empresa se crean automáticamente: sucursal principal, caja principal, categorías de gasto base, reglas de notificación por defecto y el usuario Dueño. | M | 0 |
| RF-PLT-03 | El Super Admin puede suspender y reactivar una empresa. Suspendida: nadie de esa empresa inicia sesión, pero los datos se conservan. | M | 0 |
| RF-PLT-04 | El Super Admin puede entrar a una empresa en **modo soporte** (impersonación); toda acción queda auditada con su identidad. | S | 2 |
| RF-PLT-05 | El Dueño crea, edita, bloquea y desbloquea usuarios de su empresa y les asigna rol y sucursal(es). | M | 0 |
| RF-PLT-06 | El Dueño crea y edita sucursales (límite según el plan). | S | 1 |
| RF-PLT-07 | Inicio de sesión con correo y contraseña; sesión con token de acceso corto y token de renovación. | M | 0 |
| RF-PLT-08 | Recuperación de contraseña por correo. | M | 0 |
| RF-PLT-09 | Bloqueo temporal de la cuenta tras 5 intentos fallidos consecutivos. | M | 0 |
| RF-PLT-10 | Los permisos se asignan a roles; los roles base son DUEÑO y VENDEDOR. | M | 0 |
| RF-PLT-11 | El Dueño puede crear roles personalizados combinando permisos (según plan). | C | 4 |
| RF-PLT-12 | El Dueño define el **% máximo de descuento** que puede dar cada vendedor. | S | 1 |
| RF-PLT-13 | El Super Admin ve por empresa: usuarios, productos, ventas del mes y consumo de WhatsApp. | S | 2 |
| RF-PLT-14 | Autenticación en dos pasos (2FA) para Super Admin y Dueño. | C | 4 |
| RF-PLT-15 | El Super Admin carga cada mes la **tasa de usura** certificada (modalidad consumo y ordinario) con su vigencia. | M | 1 |
| RF-PLT-16 | El Super Admin carga cada año los **festivos** de Colombia (se usan para no enviar recordatorios de cobro). | S | 3 |
| RF-PLT-17 | Invitación de usuarios por correo: el usuario nuevo recibe un enlace de un solo uso para crear su contraseña. | M | 0 |
| RF-PLT-18 | El Super Admin ve los archivos de Excel que eliminaron las empresas y los puede **reactivar** durante los 15 días: vuelven el archivo y sus productos, con sus cantidades y los cambios que se les hicieron. | M | 1 |

### 3.2 Catálogo de productos (CAT)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-CAT-01 | Crear, editar, inactivar y consultar productos con: referencia (única por empresa), nombre, descripción, categoría, marca, unidad de medida, costo, precio de venta, stock mínimo, stock máximo y ubicación. | M | 1 |
| RF-CAT-02 | Los atributos adicionales del producto dependen de la **plantilla de industria** de la empresa (ej. repuestos: referencia OEM, lado, origen, garantía). | M | 1 |
| RF-CAT-03 | Para repuestos: registrar una o varias **compatibilidades vehiculares** (marca, línea/modelo, año desde–hasta, motor). | S | 1 |
| RF-CAT-04 | Búsqueda rápida por referencia, nombre, marca, categoría y vehículo compatible, tolerante a errores de tipeo y con autocompletado. | M | 1 |
| RF-CAT-05 | Gestión de categorías (con subcategorías) y marcas. | M | 1 |
| RF-CAT-06 | Subir hasta 5 fotos por producto. | C | 2 |
| RF-CAT-07 | Todo cambio de precio o costo queda en el historial de precios (quién, cuándo, antes y después). | M | 1 |
| RF-CAT-08 | Cambiar precio, nombre o estado de un producto genera la notificación PRODUCTO_MODIFICADO a los vendedores. | S | 3 |
| RF-CAT-09 | El vendedor **no ve** costo ni margen de los productos. | M | 1 |

### 3.3 Importación de inventario por Excel (IMP)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-IMP-01 | Descargar la **plantilla base** .xlsx con hoja de datos, hoja de instrucciones y ejemplos. Las columnas se generan según la plantilla de industria. | M | 1 |
| RF-IMP-02 | Subir un archivo .xlsx (máx. 10 MB, hasta 20.000 filas). | M | 1 |
| RF-IMP-03 | El sistema valida fila por fila y muestra una **vista previa** antes de guardar, con el resultado de cada fila: OK, Pendiente, Duplicada o Error. | M | 1 |
| RF-IMP-04 | Una fila **incompleta** (sin proveedor, precio, costo, categoría; proveedor/alias inexistente; cantidad no numérica) **igual se registra**, con estado *pendiente* y la lista de campos faltantes. **Ninguna fila se pierde.** | M | 1 |
| RF-IMP-05 | Una fila **sin referencia ni nombre** es la única que se considera *Error* (no se puede identificar el producto) y aparece en el reporte descargable. Con nombre pero sin referencia, se genera una referencia provisional (SINREF-…). Categorías y marcas que no existen se crean automáticamente. | M | 1 |
| RF-IMP-06 | Para filas **duplicadas** (referencia ya existente o repetida en el archivo) el usuario elige: omitir (por defecto), actualizar o crear como nuevo. Al **actualizar**, las celdas vacías no borran datos y el stock queda igual a la cantidad del archivo (la diferencia va al kardex como ajuste con motivo). | M | 1 |
| RF-IMP-07 | El proveedor en el Excel se reconoce por **nombre o por código/alias**. Si no existe, se ofrece crearlo desde la vista previa. | M | 1 |
| RF-IMP-08 | Al confirmar, la cantidad de cada fila se registra como movimiento de kardex "carga inicial". | M | 1 |
| RF-IMP-09 | Resumen final: importados, pendientes, duplicados, errores; reporte descargable de filas con problema. | M | 1 |
| RF-IMP-10 | Bandeja **"Pendientes por completar"**: tabla editable en línea solo con productos pendientes, resaltando el campo faltante. | M | 1 |
| RF-IMP-11 | Edición **en lote** en la bandeja (ej. asignar el mismo proveedor o categoría a varios productos). | S | 1 |
| RF-IMP-12 | Cuando un producto pendiente queda completo pasa automáticamente a *activo*. | M | 1 |
| RF-IMP-13 | El panel del Dueño muestra el contador de productos pendientes hasta que llegue a cero. | S | 1 |
| RF-IMP-14 | El Dueño puede **eliminar** un archivo importado (salvo mientras se está guardando): se borran el archivo **y los productos que cargó**, con sus cantidades. Si alguno ya se usó (ventas, solicitudes de crédito, compras, conteos u otros movimientos), se le avisa cuáles son y solo se borran si lo **confirma**: quedan inactivos y en cero, y sus ventas no cambian. A los **15 días** se borra del todo. | M | 1 |
| RF-IMP-15 | El Dueño puede **deshacer** una importación guardada: se retiran los productos que creó y que nadie ha usado, y el archivo vuelve a la vista previa. Antes de confirmar ve cuántos se retiran y cuáles se conservan, con el motivo. | M | 1 |

### 3.4 Proveedores (PRV)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-PRV-01 | Crear, editar, inactivar y consultar proveedores: nombre, **código/alias** opcional (numérico o texto, único por empresa), NIT, contacto, teléfono, WhatsApp, correo, dirección, ciudad, días de crédito y notas. | M | 1 |
| RF-PRV-02 | Buscar y filtrar proveedores por nombre o código/alias. | M | 1 |
| RF-PRV-03 | Asociar a cada producto un **proveedor principal** y proveedores alternos, cada uno con su costo y la referencia que ese proveedor usa. Al asignar, se **sugieren primero** los proveedores que manejan la marca del producto, sin bloquear a los demás (RN-26). | M | 1 |
| RF-PRV-04 | Ver el listado de productos por proveedor (vista por proveedor) **agrupado por marca**, y el listado general. | M | 1 |
| RF-PRV-05 | Registrar las **marcas que maneja cada proveedor**. Un proveedor puede tener varias marcas y una misma marca puede pertenecer a varios proveedores (RN-25). | M | 1 |

### 3.5 Inventario (INV)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-INV-01 | Toda entrada o salida de stock genera un movimiento de kardex inmutable (tipo, cantidad, costo, saldo resultante, documento origen, usuario, fecha). | M | 1 |
| RF-INV-02 | Consultar el kardex de un producto con filtros por fecha y tipo. | M | 1 |
| RF-INV-03 | Stock actual por sucursal, siempre igual a la suma del kardex. | M | 1 |
| RF-INV-04 | Costo promedio ponderado recalculado en cada entrada de mercancía. | M | 2 |
| RF-INV-05 | Ajuste manual de inventario con motivo obligatorio (solo con permiso). | M | 1 |
| RF-INV-06 | **Conteo físico**: el Dueño crea un conteo (total, por categoría, por ubicación o selección) y lo asigna a un usuario. | S | 2 |
| RF-INV-07 | El usuario asignado registra cantidades desde el celular o exporta la lista a Excel, cuenta y la vuelve a importar. | S | 2 |
| RF-INV-08 | El sistema muestra diferencias (sistema vs contado); el Dueño las aprueba y se generan los ajustes de kardex. | S | 2 |
| RF-INV-09 | No se permite vender más de lo que hay en stock, salvo que el Dueño active "permitir stock negativo". | S | 1 |

### 3.6 Ventas (VEN)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-VEN-01 | Para vender, el vendedor debe tener una **sesión de caja abierta**. | M | 1 |
| RF-VEN-02 | Buscar productos (RF-CAT-04), ver precio y stock, y agregarlos al carrito con cantidad. | M | 1 |
| RF-VEN-03 | Aplicar descuento por línea o total, sin superar el % máximo del vendedor. El descuento total se reparte entre las líneas según su valor. El Dueño descuenta sin tope. | S | 1 |
| RF-VEN-04 | Los productos *pendientes* sin precio aparecen bloqueados con aviso; no se pueden vender. | M | 1 |
| RF-VEN-05 | Al confirmar, el vendedor **elige el tipo de venta: Contado o Crédito**. | M | 1 |
| RF-VEN-06 | **Contado**: registrar uno o varios métodos de pago (efectivo, transferencia, Nequi, Daviplata, tarjeta, otro) cuya suma sea igual al total. | M | 1 |
| RF-VEN-07 | **Crédito**: el sistema lleva al **formulario de crédito** (RF-CAR-01) antes de guardar la venta. Sin cliente identificado no hay venta a crédito. Si es el **primer crédito** del cliente, la venta queda en espera de la aprobación del Dueño (RF-CAR-15); si el cliente ya está habilitado, se registra de inmediato. | M | 1 |
| RF-VEN-08 | Cliente opcional en ventas de contado (nombre, documento, teléfono), útil para garantía y para facturar. | S | 1 |
| RF-VEN-09 | Al registrar la venta: se descuenta stock (kardex), se congela el **costo** de cada línea, se registra el ingreso en caja (solo lo efectivamente pagado) y se asigna un consecutivo (V-000001). | M | 1 |
| RF-VEN-10 | **Detalle para facturar a mano**: cliente, cada producto (referencia, descripción, cantidad, valor unitario, descuento, subtotal), método de pago, total y fecha, con botones copiar, imprimir y descargar PDF. | M | 1 |
| RF-VEN-11 | Registrar el **n.º de factura externa** y marcar la venta como *Facturada*; filtro "Por facturar". | M | 1 |
| RF-VEN-12 | Anular una venta (con permiso y motivo): devuelve el stock, revierte la caja y, si era a crédito, anula el crédito si no tiene abonos. | M | 1 |
| RF-VEN-13 | Devolución parcial o total de productos, con o sin reingreso al stock (ej. producto dañado). | S | 2 |
| RF-VEN-14 | Historial de ventas con filtros por fecha, vendedor, tipo, cliente, estado y estado de facturación. | M | 1 |
| RF-VEN-15 | Cada venta genera la notificación VENTA_REGISTRADA al Dueño. | S | 3 |
| RF-VEN-16 | Si un producto queda bajo su stock mínimo tras la venta, entra a **Faltantes**. | M | 2 |
| RF-VEN-17 | Marcar automáticamente "requiere factura electrónica" cuando el total sea ≥ 5 UVT (valor de la UVT configurable por año). Ver vigilancia tecnológica A-1. | S | 1 |

### 3.7 Cartera — ventas a crédito (CAR)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-CAR-01 | **Formulario de crédito** (desde la venta): buscar cliente por documento o crearlo (tipo y n.º de documento, nombre, teléfono, WhatsApp, dirección, correo), cuota inicial opcional, número de cuotas, frecuencia (única, semanal, quincenal, mensual) y fecha del primer vencimiento. | M | 1 |
| RF-CAR-02 | Registrar la **autorización de tratamiento de datos** del cliente (Ley 1581) y los canales autorizados para contacto de cobro (Ley 2300). | M | 1 |
| RF-CAR-03 | El sistema genera el plan de cuotas y muestra el resumen antes de confirmar. | M | 1 |
| RF-CAR-04 | Validar el **cupo de crédito** del cliente (si está configurado): advertir o bloquear según la configuración. | S | 2 |
| RF-CAR-05 | Módulo **Cartera**: lista de créditos con saldo, próxima cuota, días de mora y estado (al día, vencido, pagado, anulado, incobrable). Filtros por cliente, estado, vendedor y rango de mora. | M | 1 |
| RF-CAR-06 | Ficha del cliente: créditos, cuotas, abonos, gestiones y saldo total. | M | 1 |
| RF-CAR-07 | **Registrar abono**: valor, método de pago, fecha y referencia. Se aplica a la cuota más antigua. Entra a la caja abierta de quien lo recibe con su método de pago (como las ventas); el arqueo cuenta solo el efectivo (D-09). | M | 1 |
| RF-CAR-08 | Comprobante del abono (copiar, imprimir, enviar por WhatsApp desde el celular del vendedor). | S | 2 |
| RF-CAR-09 | **Gestión de cobro**: registrar cada contacto (canal, resultado, promesa de pago con fecha y valor, nota). | M | 1 |
| RF-CAR-10 | Agenda de cobro: lista de créditos con cuota vencida o promesa de pago para hoy. | S | 2 |
| RF-CAR-11 | Al registrar una gestión, advertir si está fuera del horario permitido por la Ley 2300, si ya se contactó al cliente ese día o esa semana (por cualquier canal y cualquiera de sus créditos) o si no autorizó ese canal. | S | 2 |
| RF-CAR-12 | Cambio automático de estado a *vencido* cuando una cuota pasa su fecha; notificación CREDITO_VENCIDO al responsable. | S | 3 |
| RF-CAR-13 | Marcar un crédito como *incobrable* (solo Dueño, con motivo). | C | 2 |
| RF-CAR-14 | Exportar la cartera a Excel (por edades de mora: 0–30, 31–60, 61–90, +90 días). | S | 2 |

**Aprobación del primer crédito**

| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-CAR-15 | Si el cliente **no tiene crédito habilitado**, la venta a crédito se guarda como **solicitud** (carrito, plan de cuotas, cliente) y el Dueño recibe CREDITO_POR_APROBAR por push. El stock no se descuenta mientras la solicitud esté pendiente. | M | 1 |
| RF-CAR-16 | El Dueño **aprueba o rechaza** la solicitud desde la notificación o desde Cartera (rechazo con motivo). Al aprobar: se registra la venta, se crea el crédito y el cliente queda **habilitado para crédito**. El vendedor recibe CREDITO_SOLICITUD_RESUELTA. | M | 1 |
| RF-CAR-17 | Con el cliente habilitado, **cualquier vendedor** registra nuevos créditos para esa persona **sin pedir permiso** otra vez (sujeto a cupo y a RF-CAR-18). | M | 1 |
| RF-CAR-18 | Si la política lo indica, no se permite un crédito nuevo a un cliente con cuotas **vencidas** (el Dueño sí puede autorizarlo). | S | 1 |
| RF-CAR-19 | El Dueño puede habilitar o deshabilitar el crédito de un cliente directamente desde su ficha, y fijar su cupo. | M | 1 |
| RF-CAR-20 | Una solicitud no resuelta vence en N horas (configurable, por defecto 24) y el vendedor recibe el aviso. Si el Dueño registra la venta él mismo, no requiere solicitud. | S | 1 |

**Intereses y recargos (los define el Dueño)**

| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-CAR-21 | Pantalla **Políticas de crédito** (solo Dueño): tipo de interés (ninguno, simple sobre saldo, fijo sobre el total), tasa mensual %, recargo por mora (ninguno, valor fijo o % de la cuota; único o mensual), días de gracia, aprobación del primer crédito, bloqueo por mora y recordatorios. | M | 1 |
| RF-CAR-22 | El sistema muestra la **tasa efectiva anual** equivalente y **no permite** guardar una tasa por encima de la **tasa de usura** vigente (cargada por el Super Admin cada mes). | M | 1 |
| RF-CAR-23 | Al crear el crédito se **copian** las condiciones vigentes; cambiar la política después no altera créditos existentes. | M | 1 |
| RF-CAR-24 | El plan de cuotas muestra capital e interés por cuota antes de confirmar. | M | 1 |
| RF-CAR-25 | Al vencer una cuota (pasados los días de gracia) se aplica automáticamente el recargo configurado y queda registrado como cargo del crédito. | S | 2 |
| RF-CAR-26 | El Dueño puede **condonar** un recargo con motivo (queda auditado). | S | 2 |

**Recordatorios informativos al cliente por WhatsApp**

| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-CAR-27 | Si el Dueño lo activa y el cliente autorizó WhatsApp, el sistema envía un **recordatorio informativo**: N días antes del vencimiento (por defecto 2), el día del vencimiento y, en mora, como máximo uno cada 7 días. | S | 3 |
| RF-CAR-28 | El mensaje contiene: nombre del negocio, valor de la cuota, fecha de vencimiento y saldo. **No** contiene links ni botones de pago. | M | 3 |
| RF-CAR-29 | Antes de enviar se valida: autorización del cliente, horario y día permitidos, festivos, contactos del día y de la semana (RN-11), crédito no pagado y cupo mensual de WhatsApp. Si algo falla, el recordatorio se **omite** y se registra el motivo. | M | 3 |
| RF-CAR-30 | Cada recordatorio enviado crea una **gestión de cobro automática** en la bitácora del crédito. | M | 3 |
| RF-CAR-31 | Si el cliente responde "NO" o "BAJA", se desactiva su autorización de WhatsApp y no se le envían más recordatorios. | S | 3 |

### 3.8 Caja y gastos (CAJ)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-CAJ-01 | Abrir caja con monto inicial. **Una caja por vendedor** en cada sucursal (se crea sola la primera vez) y solo una sesión abierta por caja y por vendedor (D-08). | M | 1 |
| RF-CAJ-02 | Registrar en el libro de caja: ventas de contado, cuotas iniciales, abonos, gastos, otros ingresos y retiros. | M | 1 |
| RF-CAJ-03 | Cerrar caja: el sistema calcula el efectivo esperado; el usuario digita el contado; se muestra la diferencia, que requiere justificación si no es cero. | M | 1 |
| RF-CAJ-04 | Una diferencia en el cierre genera CIERRE_CAJA_DIFERENCIA al Dueño. | S | 3 |
| RF-CAJ-05 | Registrar gastos: categoría, valor, método de pago, fecha, descripción y foto del soporte. | M | 2 |
| RF-CAJ-06 | Gestión de categorías de gasto (arriendo, servicios, nómina, transporte, etc.). | M | 2 |

### 3.9 Flujo de caja y finanzas (FIN)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-FIN-01 | Panel del Dueño por día, semana y mes: número de ventas, ventas de contado, ventas a crédito, costo de lo vendido, **margen bruto**, gastos, **utilidad**, abonos recibidos y **flujo de efectivo neto**. | M | 2 |
| RF-FIN-02 | Desglose por método de pago, por vendedor y top 10 de productos por venta y por margen. | S | 2 |
| RF-FIN-03 | Comparativo contra el periodo anterior (ej. esta semana vs la anterior). | S | 2 |
| RF-FIN-04 | Al cierre del día se calcula el resumen diario; si la utilidad es ≤ 0 o el margen está bajo el umbral configurado se envía DIA_SIN_GANANCIA por WhatsApp. | S | 3 |
| RF-FIN-05 | Resumen económico periódico (semanal y/o mensual) por WhatsApp. | S | 3 |
| RF-FIN-06 | Exportar el flujo de caja a Excel. | S | 2 |

### 3.10 Compras, faltantes y pedidos (COM)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-COM-01 | Vista **Faltantes**: productos con stock ≤ mínimo, con cantidad sugerida (máximo − actual, o mínimo × 2 si no hay máximo). | M | 2 |
| RF-COM-02 | Filtrar faltantes por proveedor (nombre o alias), categoría y marca; vista general o agrupada por proveedor. | M | 2 |
| RF-COM-03 | **Exportar a Excel** los faltantes filtrados o seleccionados, con código/alias del proveedor y referencia del proveedor. | M | 2 |
| RF-COM-04 | Generar órdenes de compra desde los faltantes seleccionados, **una por proveedor**. | S | 2 |
| RF-COM-05 | Exportar la orden de compra a Excel/PDF y compartirla por WhatsApp desde el dispositivo. | S | 2 |
| RF-COM-06 | Recepción de mercancía total o parcial (con o sin orden; a mano o desde la factura del proveedor, RF-COM-08): al **confirmarla** suma stock, actualiza el costo del proveedor y el costo promedio, y registra el n.º de factura del proveedor. | M | 2 |
| RF-COM-07 | Al confirmar una recepción se crea automáticamente una obligación en el calendario por el total de la factura, con vencimiento = **día en que se cargó la factura + días de crédito del proveedor** (60 por defecto, RN-30). | M | 3 |
| RF-COM-08 | **Cargar la factura del proveedor en PDF** (digital o escaneada/foto, máx. 10 MB) el día en que llega la mercancía. **Antes** de subirla se selecciona obligatoriamente el proveedor que la envió. | M | 2 |
| RF-COM-09 | El sistema lee de la factura el número, la fecha, el total y cada línea (referencia del proveedor, descripción, cantidad y costo unitario), y cruza cada línea con los productos por la **referencia que usa ese proveedor** (RF-PRV-03). | M | 2 |
| RF-COM-10 | **Pantalla de revisión**: muestra solo los productos de esa factura, ya preseleccionados, con su **precio de venta vigente**. El empleado revisa y ajusta el precio de venta **pieza por pieza**; también puede corregir una cantidad o desmarcar una línea que no llegó. **Nada se guarda en inventario, precios ni calendario hasta que oprime Guardar** (RN-27). | M | 2 |
| RF-COM-11 | Las líneas que no se reconocen (producto o referencia inexistente) se marcan en la revisión: el empleado las **asocia** a un producto existente o **crea** el producto (queda *pendiente* si le faltan datos). La asociación queda guardada como referencia del proveedor y se reconoce sola en las próximas facturas. | M | 2 |
| RF-COM-12 | El PDF original queda guardado con la recepción para consultarlo después. | S | 2 |

### 3.11 Calendario de pagos del negocio (CAL)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-CAL-01 | Crear obligaciones únicas o recurrentes (semanal, quincenal, mensual, bimestral, trimestral, anual) con monto estimado, día de vencimiento, categoría y proveedor opcional. | M | 3 |
| RF-CAL-02 | Vista de calendario (mes) y lista de próximos pagos. | M | 3 |
| RF-CAL-03 | Ajustar el monto o la fecha de una ocurrencia sin cambiar las demás. | M | 3 |
| RF-CAL-04 | Marcar una ocurrencia como pagada: registra automáticamente el **gasto** en el flujo de caja. | M | 3 |
| RF-CAL-05 | Aviso PAGO_PROXIMO N días antes (configurable) y PAGO_VENCIDO, por WhatsApp y push. | M | 3 |
| RF-CAL-06 | Crear o cambiar una obligación genera CALENDARIO_MODIFICADO a los vendedores asignados (si aplica). | C | 3 |

### 3.12 Notificaciones (NOT)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-NOT-01 | Centro de notificaciones in-app (campanita) con historial, leídas/no leídas y enlace al registro relacionado. | M | 3 |
| RF-NOT-02 | Notificaciones push en Android y navegador (FCM). El dispositivo se registra al iniciar sesión y se elimina al cerrarla. | M | 3 |
| RF-NOT-03 | WhatsApp vía Twilio solo para: PAGO_PROXIMO, PAGO_VENCIDO, DIA_SIN_GANANCIA y RESUMEN_PERIODICO (al empresario) y RECORDATORIO_PAGO_CLIENTE (al cliente final, ver RF-CAR-27). | M | 3 |
| RF-NOT-04 | Matriz evento → destinatario → canal configurable por el Dueño (ver tabla 3.12.1). | S | 3 |
| RF-NOT-05 | Cada usuario activa o desactiva eventos y canales y define su horario de silencio. | S | 3 |
| RF-NOT-06 | Tope mensual de mensajes WhatsApp por plan; al llegar al 80 % se avisa al Dueño y al Super Admin; al 100 % se deja de enviar por WhatsApp (sigue in-app y push). | M | 3 |
| RF-NOT-07 | Registro de cada envío (canal, estado de entrega, intentos, costo) con reintentos automáticos. | M | 3 |
| RF-NOT-08 | El evento STOCK_BAJO se agrupa (máx. uno cada X horas, configurable). | S | 3 |

**3.12.1 Matriz de eventos por defecto**

| Evento | Destinatario | In-app | Push | WhatsApp |
|---|---|:-:|:-:|:-:|
| VENTA_REGISTRADA | Dueño | ✔ | ✔ | |
| VENTA_ANULADA | Dueño | ✔ | ✔ | |
| CIERRE_CAJA_DIFERENCIA | Dueño | ✔ | ✔ | |
| STOCK_BAJO (agrupado) | Dueño | ✔ | ✔ | |
| IMPORTACION_PENDIENTES | Dueño | ✔ | ✔ | |
| CREDITO_NUEVO | Dueño | ✔ | ✔ | |
| CREDITO_POR_APROBAR | Dueño | ✔ | ✔ | |
| CREDITO_SOLICITUD_RESUELTA | Vendedor que la pidió | ✔ | ✔ | |
| CREDITO_VENCIDO | Responsable del crédito | ✔ | ✔ | |
| RECORDATORIO_PAGO_CLIENTE | **Cliente final** (informativo) | | | ✔ |
| PRODUCTO_MODIFICADO | Vendedores | ✔ | ✔ | |
| CALENDARIO_MODIFICADO | Vendedores asignados | ✔ | ✔ | |
| PAGO_PROXIMO / PAGO_VENCIDO | Dueño | ✔ | ✔ | ✔ |
| DIA_SIN_GANANCIA | Dueño | ✔ | | ✔ |
| RESUMEN_PERIODICO | Dueño | ✔ | | ✔ |

### 3.13 Reportes y exportaciones (REP)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-REP-01 | Exportar a Excel: productos, inventario valorizado, kardex, faltantes, ventas, cartera, gastos y flujo de caja, respetando los filtros aplicados. | M | 2 |
| RF-REP-02 | Reporte de productos sin movimiento (N días) para detectar inventario quieto. | C | 2 |
| RF-REP-03 | Clasificación ABC de productos por venta. | C | 4 |

### 3.14 Auditoría (AUD)
| ID | Requisito | Prior. | Fase |
|---|---|---|---|
| RF-AUD-01 | Registrar quién, cuándo y desde qué IP: creación/edición de productos y precios, ajustes de inventario, anulaciones, cierres de caja, cambios de usuarios y permisos, y accesos del Super Admin en modo soporte. | M | 1 |
| RF-AUD-02 | El Dueño consulta la bitácora de su empresa con filtros. | S | 2 |

---

## 4. Reglas de negocio

| ID | Regla |
|---|---|
| RN-01 | Los datos de una empresa **nunca** son visibles para otra. |
| RN-02 | La referencia del producto es única por empresa. El código/alias del proveedor es único por empresa (si se usa). |
| RN-03 | Un producto *pendiente* sin precio de venta no se puede vender. |
| RN-04 | El stock es la suma del kardex; los movimientos no se editan ni se borran (se corrigen con movimientos de ajuste). Única excepción: la carga inicial de un producto que se borra al eliminar o deshacer su importación (RF-IMP-14, RF-IMP-15), cuando ese es su único movimiento. |
| RN-05 | La venta guarda una copia de referencia, descripción, precio y **costo** del momento; cambios posteriores del producto no la alteran. |
| RN-06 | Venta de contado: la suma de los pagos debe ser igual al total. |
| RN-07 | Venta a crédito: cliente identificado obligatorio; saldo = total − cuota inicial + intereses + recargos aplicados. |
| RN-08 | Las ventas a crédito **cuentan como venta y margen del día** en que se hacen, pero **solo entran a caja** la cuota inicial y los abonos (flujo de efectivo). |
| RN-09 | Un abono no puede superar el saldo del crédito. Se aplica primero a la cuota más antigua. |
| RN-10 | Una venta a crédito con abonos no se puede anular; se debe registrar una devolución. |
| RN-11 | Gestiones de cobro: lunes a viernes 7:00 a. m.–7:00 p. m. y sábados 8:00 a. m.–3:00 p. m.; nunca domingos ni festivos; solo por los canales que autorizó el cliente (Ley 2300 de 2023, arts. 2 y 3). Tras un contacto directo: máximo uno al día, sin usar otro canal en los 7 días siguientes y, como regla propia más estricta, máximo uno por semana por el mismo canal. Se cuenta **por persona**, sumando todos sus créditos en la empresa. No cuentan atenderla en la tienda ni los intentos sin respuesta o a un número errado. Al registrar una gestión el sistema advierte, no bloquea; los recordatorios automáticos no salen. |
| RN-12 | Un vendedor solo ve y opera su propia caja; el Dueño ve todas. |
| RN-13 | Diferencia en el cierre de caja ≠ 0 exige justificación. |
| RN-14 | Costo promedio = (stock × costo actual + cantidad recibida × costo de compra) / (stock + cantidad recibida). |
| RN-15 | Utilidad del día = (ventas − costo de ventas) − gastos del día. Se evalúa al cierre del día en la zona horaria de la empresa. |
| RN-16 | Los mensajes de WhatsApp se envían solo con plantillas aprobadas y respetando el tope mensual del plan. |
| RN-17 | Los números de documento (ventas, abonos, órdenes) son consecutivos por empresa y sucursal, sin saltos por anulación. |
| RN-18 | El **primer crédito** de un cliente requiere aprobación del Dueño (si la política está activa). Aprobado una vez, el cliente queda habilitado y los siguientes créditos no requieren permiso. |
| RN-19 | Intereses y recargos los define cada Dueño. La tasa efectiva anual nunca puede superar la **tasa de usura** vigente certificada por la Superintendencia Financiera. Los recargos por mora también pueden computarse como interés para el límite de usura: el sistema lo advierte y se recomienda validar las condiciones con un contador o abogado. |
| RN-20 | Las condiciones financieras se congelan en cada crédito al crearlo. |
| RN-21 | Un abono se aplica en este orden: recargos → intereses → capital de la cuota más antigua. |
| RN-22 | Los recordatorios al cliente son solo **informativos**, solo por WhatsApp autorizado y sujetos a RN-11; cuentan para el tope mensual de WhatsApp de la empresa. |
| RN-23 | El cliente es un registro, no un usuario: no inicia sesión ni recibe notificaciones push. |
| RN-24 | Cada producto es de **una sola marca**. La misma pieza en otra marca es **otro producto**, con su propia referencia, precio, costo y stock (ej. pastillas delanteras Spark Bosch y pastillas delanteras Spark Brembo). |
| RN-25 | Un proveedor maneja **varias marcas** y una marca puede venderla **más de un proveedor** (relación muchos a muchos). El costo y la referencia de cada proveedor se registran por producto, porque el precio varía según el proveedor. |
| RN-26 | Al asignar un proveedor a un producto se sugieren primero los que manejan su marca, **sin bloquear**: si el elegido no tenía esa marca registrada, se le agrega automáticamente. |
| RN-27 | Una factura cargada queda **en revisión**: no cambia stock, costos, precios ni calendario hasta que el empleado la confirma con *Guardar*. Si la descarta, no deja ningún efecto. La lectura automática nunca guarda sin esa confirmación. |
| RN-28 | Al confirmar la recepción, el **costo** se toma de la factura (actualiza el costo de ese proveedor y el costo promedio, RN-14) y el **precio de venta** queda el que validó el empleado. Los cambios quedan en el historial de precios con origen *recepción*. |
| RN-29 | Una misma factura (proveedor + número de factura) se carga **una sola vez**: si ya existe, el sistema avisa y no la duplica, para no sumar dos veces el stock. |
| RN-30 | La fecha de pago se cuenta desde el **día en que se carga la factura** (el día que llega la mercancía), no desde la fecha impresa en ella: vencimiento = día de carga + días de crédito del proveedor. Los días de crédito son **60 por defecto** y se ajustan por proveedor; con 0 días (contado) vence el mismo día. |

---

## 5. Requisitos no funcionales

### 5.1 Seguridad (SEG)
| ID | Requisito |
|---|---|
| RNF-SEG-01 | Aislamiento multitenant en tres capas: tenant tomado del token (nunca del request), filtros de EF Core y **Row Level Security** en PostgreSQL. Pruebas automáticas que intentan leer datos de otra empresa. |
| RNF-SEG-02 | HTTPS/TLS 1.2+ en todas las comunicaciones. HSTS en la web. |
| RNF-SEG-03 | Contraseñas con hash adaptativo (ASP.NET Core Identity, PBKDF2) y política mínima de 8 caracteres. |
| RNF-SEG-04 | Token de acceso de 15 min; token de renovación rotativo de 7 días, revocable. |
| RNF-SEG-05 | Autorización por permisos en cada endpoint; la interfaz oculta lo no permitido, pero la API es la que decide. |
| RNF-SEG-06 | Límite de peticiones (rate limiting) por usuario e IP; más estricto en login. |
| RNF-SEG-07 | Validación de toda entrada; protección contra OWASP Top 10 (inyección, XSS, CSRF en web, IDOR). |
| RNF-SEG-08 | Secretos (BD, Twilio, Firebase) en variables de entorno o gestor de secretos; nunca en el repositorio. |
| RNF-SEG-09 | Archivos subidos (Excel, fotos) con validación de tipo y tamaño, almacenados fuera del servidor web. |
| RNF-SEG-10 | Webhooks de Twilio validados con la firma `X-Twilio-Signature`. |

### 5.2 Rendimiento (REN)
| ID | Requisito |
|---|---|
| RNF-REN-01 | Búsqueda de productos: respuesta < 300 ms (p95) con 20.000 productos por empresa. |
| RNF-REN-02 | Registrar una venta: < 1 s (p95). |
| RNF-REN-03 | Importar 5.000 filas de Excel: vista previa en < 30 s. Al confirmar, las filas se guardan **en segundo plano con progreso**: ninguna petición dura lo que dura la importación. |
| RNF-REN-04 | Panel financiero del mes: < 2 s (usa resúmenes diarios precalculados). |
| RNF-REN-05 | Notificación push de venta al Dueño: < 10 s después de registrada. |

### 5.3 Disponibilidad y continuidad (DISP)
| ID | Requisito |
|---|---|
| RNF-DISP-01 | Disponibilidad objetivo 99,5 % mensual en horario comercial. |
| RNF-DISP-02 | Respaldo diario de la base de datos, retención de 30 días, prueba de restauración mensual. RPO ≤ 24 h, RTO ≤ 4 h. |
| RNF-DISP-03 | Los trabajos programados (recordatorios, resúmenes) son reintentables y no se duplican. |
| RNF-DISP-04 | **Fase posterior:** modo offline en Android: ventas guardadas en el dispositivo y sincronizadas al reconectar, con resolución de conflictos de stock. El MVP muestra un aviso claro de "sin conexión" e impide registrar. |

### 5.4 Usabilidad (USA)
| ID | Requisito |
|---|---|
| RNF-USA-01 | Registrar una venta de 1 producto en ≤ 4 toques/clics desde la pantalla de venta. |
| RNF-USA-02 | Diseño responsive: usable desde 360 px (celular) hasta escritorio. |
| RNF-USA-03 | Web instalable (PWA) para usuarios iOS mientras no exista app nativa. |
| RNF-USA-04 | Mensajes de error en lenguaje de negocio, en español, con la acción para resolverlo. |
| RNF-USA-05 | Accesibilidad WCAG 2.1 nivel AA en contraste y navegación por teclado. |

### 5.5 Escalabilidad y mantenibilidad (ESC)
| ID | Requisito |
|---|---|
| RNF-ESC-01 | API sin estado (stateless) para poder ejecutar varias réplicas. |
| RNF-ESC-02 | Monolito modular: cada módulo con su dominio, aplicación e infraestructura; comunicación entre módulos por interfaces o eventos internos. |
| RNF-ESC-03 | Nueva industria = nueva plantilla de atributos, sin cambiar código. |
| RNF-ESC-04 | Cobertura de pruebas ≥ 70 % en dominio y aplicación; pruebas de integración con PostgreSQL real. |
| RNF-ESC-05 | Migraciones de base de datos versionadas y automáticas en el despliegue. |
| RNF-ESC-06 | Integraciones externas (Twilio, FCM, almacenamiento) detrás de interfaces para poder cambiar de proveedor. |

### 5.6 Observabilidad (OBS)
| ID | Requisito |
|---|---|
| RNF-OBS-01 | Logs estructurados con id de correlación, tenant y usuario (sin datos sensibles). |
| RNF-OBS-02 | Monitoreo de errores y alertas al Super Admin. |
| RNF-OBS-03 | Panel de trabajos en segundo plano (Hangfire) solo para Super Admin. |

### 5.7 Legales y de cumplimiento (LEG)
| ID | Requisito |
|---|---|
| RNF-LEG-01 | **Ley 1581 de 2012**: política de tratamiento de datos visible; autorización previa del titular, que nunca viene marcada, con su prueba (quién la registró, cuándo, el texto mostrado y el número o correo autorizado) y la fecha del retiro; derecho a consulta, actualización y supresión. La web no carga nada de terceros que reciba la IP del visitante, salvo los avisos de Firebase si los activa. |
| RNF-LEG-02 | **Ley 2300 de 2023**: registro de cada canal autorizado por el cliente para cobro (WhatsApp, llamada, correo) y advertencias de horario/frecuencia (RN-11). |
| RNF-LEG-03 | Términos y condiciones del SaaS y acuerdo de encargo de tratamiento de datos con cada empresa cliente. |
| RNF-LEG-04 | La aplicación **no es** un sistema de facturación electrónica; así se informa en los términos y en la pantalla de detalle de venta. |
| RNF-LEG-05 | **Tasa de usura**: tabla mensual mantenida por el Super Admin; validación de las tasas configuradas por cada empresa (RN-19). |
| RNF-LEG-06 | Los términos del SaaS aclaran que cada empresa es responsable de las condiciones de crédito que define y de su gestión de cobro. |

---

## 6. Interfaces externas

| Interfaz | Uso | Notas |
|---|---|---|
| Twilio WhatsApp API | Mensajes al empresario | Content Templates aprobadas (categoría *utility*); webhook de estado de entrega. |
| Firebase Cloud Messaging | Push Android y web | Plugin `@capacitor/push-notifications`; web push con service worker. |
| Archivos .xlsx | Importar inventario y conteos; exportar reportes | ClosedXML; plantilla generada por el sistema. |
| Facturas PDF de proveedores | Recepción de mercancía (RF-COM-08 a 12) | PDF digital: se extrae el texto con PdfPig y se lee de forma genérica (D-14). PDF escaneado o foto: requiere reconocimiento de texto (OCR), pendiente (P-08). Como el proveedor se elige antes, la lectura usa las referencias de ese proveedor y más adelante podrá usar su formato propio. |
| Correo SMTP — **Gmail** | Recuperar contraseña, invitar usuarios, bienvenida a la empresa, verificación de correo | Cuenta Gmail dedicada tipo *no-responder*, `smtp.gmail.com:587` (STARTTLS) con **contraseña de aplicación**. Límite reportado: ~500 destinatarios/día. Detrás de una interfaz para migrar a un proveedor transaccional con dominio propio cuando exista la empresa. Ver [arquitectura §2.5](02-arquitectura-y-src.md#25-correo-electrónico). |
| Almacenamiento de objetos | Fotos, soportes de gasto, archivos importados | Cloudflare R2 o S3 compatible. |

---

## 7. Flujos principales

### 7.1 Venta (contado o crédito)
```mermaid
flowchart TD
    A[Vendedor con caja abierta] --> B[Busca repuesto por nombre, referencia o vehículo]
    B --> C[Agrega al carrito: cantidad y descuento]
    C --> D{¿Tipo de venta?}
    D -- Contado --> E[Registra uno o varios métodos de pago]
    D -- Crédito --> F[Formulario de crédito: cliente, autorización, cuota inicial, plan de cuotas con intereses]
    F --> G{¿Cliente con crédito habilitado?}
    G -- Sí --> H
    G -- No --> S[Solicitud al Dueño - push CREDITO_POR_APROBAR]
    S --> T{¿Dueño aprueba?}
    T -- Sí --> U[Cliente queda habilitado]
    U --> H
    T -- No --> V[Rechazada: aviso al vendedor, no hay venta]
    E --> H[Registrar venta]
    H --> I[Descuenta stock - kardex]
    H --> J[Ingreso en caja: pago de contado o cuota inicial]
    H --> K[Si es crédito: crea crédito y cuotas en Cartera]
    H --> L[Detalle para facturar a mano + n.º de factura externa]
    H --> M[Push al Dueño: venta registrada]
    I --> N{¿Stock bajo el mínimo?}
    N -- Sí --> O[Entra a Faltantes + aviso agrupado]
```

### 7.2 Importación de inventario
```mermaid
flowchart TD
    A[Descargar plantilla base] --> B[Adaptar Excel propio]
    B --> C[Subir archivo]
    C --> D[Validación fila por fila]
    D --> E{Resultado}
    E -- OK --> F[Producto activo]
    E -- Incompleta --> G[Producto PENDIENTE + campos faltantes]
    E -- Duplicada --> H[Elegir: actualizar / omitir / crear]
    E -- Sin referencia ni nombre --> I[Error: reporte descargable]
    F & G & H --> J[Kardex: carga inicial]
    G --> K[Bandeja Pendientes por completar]
    K --> L[Completar a mano, individual o en lote]
    L --> F
```

### 7.3 Seguimiento de cartera
```mermaid
flowchart LR
    A[Venta a crédito] --> B[Crédito + cuotas con interés]
    B --> R[Recordatorio informativo por WhatsApp N días antes - si está autorizado]
    R --> C{¿Cuota vencida?}
    C -- No --> D[Al día]
    C -- Sí --> E[Estado vencido + recargo + aviso al responsable]
    E --> W[Recordatorio de mora máx. 1 por semana]
    W --> F
    E --> F[Gestión de cobro: canal, resultado, promesa]
    F --> G[Registrar abono]
    D --> G
    G --> H{¿Saldo = 0?}
    H -- Sí --> I[Crédito pagado]
    H -- No --> C
```

### 7.4 Faltantes → pedido → recepción
```mermaid
flowchart LR
    A[Productos con stock ≤ mínimo] --> B[Vista Faltantes: filtros por proveedor/alias]
    B --> C[Seleccionar] --> D[Exportar Excel]
    C --> E[Orden de compra por proveedor]
    E --> F[Recepción total o parcial]
    F --> G[Stock + costo promedio]
    F --> I[Obligación en el calendario: día de carga + días de crédito]
```

### 7.5 Recepción cargando la factura PDF del proveedor
```mermaid
flowchart TD
    A[Llega la mercancía con su factura] --> B[Seleccionar el proveedor]
    B --> C[Cargar el PDF el mismo día]
    C --> D{¿Ya se cargó esa factura?}
    D -- Sí --> E[Aviso: no se duplica]
    D -- No --> F[Leer número, total y líneas]
    F --> G[Cruzar por referencia del proveedor]
    G --> H[Pantalla de revisión: solo productos de la factura, preseleccionados]
    H --> I[Líneas no reconocidas: asociar o crear producto]
    H --> J[Empleado revisa el precio de venta pieza por pieza]
    I --> K{¿Guardar?}
    J --> K
    K -- Descartar --> L[Sin efecto en inventario]
    K -- Guardar --> M[Suma stock, costo de la factura, precio validado]
    M --> N[Pago en el calendario: día de carga + días de crédito, 60 por defecto]
```

---

## 8. Criterios de aceptación generales (MVP — Fases 0 a 2)
1. Dos empresas de prueba operando al mismo tiempo sin ver datos la una de la otra (pruebas automáticas y manuales).
2. Importar el Excel real del cliente 1: 100 % de filas contabilizadas (OK + pendientes + duplicadas + error = total).
3. Una venta de contado y una a crédito descuentan stock, quedan en caja según RN-08 y aparecen en el panel del Dueño.
4. Un crédito con 3 cuotas y 2 abonos muestra el saldo correcto y pasa a *vencido* si la cuota pasa su fecha.
5. El cierre de caja cuadra con la suma de movimientos del libro de caja.
6. El Excel de faltantes filtrado por un proveedor (por alias) contiene solo productos de ese proveedor.
7. Una semana de piloto en paralelo con el método actual del cliente sin diferencias sin explicar en caja.

---

## 9. Decisiones y pendientes

### 9.1 Decisiones tomadas (2026-12-08)
| # | Tema | Decisión | Requisitos |
|---|---|---|---|
| D-01 | Intereses y recargos | Los define **cada Dueño** en sus políticas de crédito, con tope en la tasa de usura. | RF-CAR-21 a 26, RN-19 a 21 |
| D-02 | Aprobación del crédito | El Dueño aprueba **solo el primer crédito** de cada cliente; después cualquier vendedor puede venderle a crédito. | RF-CAR-15 a 20, RN-18 |
| D-03 | WhatsApp al cliente final | **Sí**, recordatorio **informativo** (sin pasarela ni link de pago). El cliente es solo un registro, no inicia sesión. | RF-CAR-27 a 31, RN-22, RN-23 |
| D-04 | Correo | **Gmail SMTP** con una cuenta dedicada *no-responder*. Las credenciales se entregarán para la Fase 0 y se guardarán como secreto, nunca en el repositorio. | Interfaces §6 |
| D-05 | Marcas y proveedores (2026-12-13) | Cada marca es un **producto distinto** (referencia, precio y stock propios). El proveedor maneja varias marcas y una marca puede ser de varios proveedores; los productos se ven por proveedor, agrupados por marca. Al asignar proveedor se sugiere, no se bloquea. | RF-PRV-03 a 05, RN-24 a 26 |
| D-06 | Recepción con factura PDF (2026-12-13) | Se carga la factura del proveedor (PDF digital o escaneado) eligiendo **antes** el proveedor. Se revisa en una pantalla con solo esos productos, donde el empleado valida el **precio de venta**; el costo se toma de la factura. Nada se guarda hasta *Guardar*. Lo no reconocido se asocia o se crea ahí mismo. El pago se agenda desde el día de carga más los días de crédito del proveedor (60 por defecto). | RF-COM-06 a 12, RN-27 a 30 |
| D-07 | Importación desde Excel (2026-12-13) | Categorías y marcas nuevas **se crean solas**. Sin referencia pero con nombre, se **genera una referencia** provisional. Duplicadas: **omitir por defecto**; al actualizar, el stock queda igual a la **cantidad del archivo** y las celdas vacías no borran datos. | RF-IMP-05, RF-IMP-06 |
| D-08 | Caja y ventas (2026-12-13) | **Una caja por vendedor**: cada uno abre, opera y cierra la suya. Ventas se entrega en dos partes: primero **contado y caja**; la venta a crédito llega con la **Cartera**. El vendedor ve sus ventas y su caja; el Dueño ve todas. La configuración del negocio (permitir stock negativo) va en su propia tabla porque la fila de la empresa solo la modifica el Super Admin. | RF-CAJ-01 a 03, RF-VEN-01 a 12, RN-12 |
| D-09 | Cartera (2026-12-14) | Se entrega la **Fase 1** de la Cartera: venta a crédito, solicitud del primer crédito, política con intereses y tope de usura, plan de cuotas, abonos, gestiones, lista de cartera y ficha del cliente. **Interés sobre saldo** = cuota fija (sistema francés) con el interés de cada periodo según sus días reales; **interés fijo** = tasa mensual × capital × meses del plazo, repartido por igual. La usura se compara con la **tasa efectiva anual real del plan** (no solo con la nominal). Para dar crédito el cliente debe autorizar el tratamiento de datos (Ley 1581). Los abonos exigen caja abierta y entran con su método de pago. *Vencido* se calcula con la fecha de hoy (sin proceso nocturno todavía). Quedan para fases 2 y 3: recargos automáticos, condonación, incobrable, agenda, avisos de Ley 2300, exportación por edades, comprobante y recordatorios por WhatsApp. | RF-VEN-07, RF-CAR-01 a 07, 09, 15 a 24 |
| D-10 | Compras (2026-12-14) | Se entregan **faltantes** (con Excel), **órdenes de compra** (a mano o desde faltantes, una por proveedor, con Excel) y **recepción a mano** total o parcial, con o sin orden, con la pantalla de revisión del precio de venta: nada cambia hasta *Guardar*. Faltante = producto activo o pendiente con **stock mínimo > 0** y stock ≤ mínimo (suma de sucursales o de una). Cantidad sugerida = máximo − stock; sin máximo, **2 × mínimo − stock**. Al confirmar se fija la **fecha de pago** (día de llegada + días de crédito, 60 por defecto); la obligación en el calendario llega con ese módulo. La **lectura de la factura PDF** (RF-COM-08, 09, 11 y 12) llega con D-14. | RF-COM-01 a 06 y 10, RN-14, RN-27 a 30 |
| D-11 | Gastos y calendario (2026-12-14) | Se entregan los **gastos** (categorías; si se pagan desde la caja salen del arqueo y no pueden sacar más efectivo del que hay; por transferencia solo cuentan en el flujo) y el **calendario de pagos**: obligaciones únicas o recurrentes, vista del mes, próximos pagos, ajuste de una sola ocurrencia, pago que **crea el gasto** y omisión. Las ocurrencias se **calculan con la regla** y solo se guardan las que se ajustan, pagan u omiten (sin procesos nocturnos ni límite de fechas). Semanal y quincenal cuentan 7 y 15 días; las mensuales vencen el mismo día (o el último día en meses cortos). Cada recepción confirmada agenda el pago de su factura en "Compras a proveedores" (RF-COM-07). Los avisos PAGO_PROXIMO / PAGO_VENCIDO llegan con Notificaciones; la foto del soporte del gasto, con el almacenamiento de archivos. | RF-CAJ-05, 06, RF-CAL-01 a 04, RF-COM-07 |
| D-12 | Auditoría (2026-12-14) | Un **interceptor de EF Core** escribe la bitácora en la **misma transacción** de cada cambio (si el cambio se deshace, su rastro también) para las entidades marcadas como auditables: productos y proveedores del producto, ajustes de inventario, anulación y facturación de ventas, clientes, cierre de caja, anulación de créditos, política de crédito, recepciones, usuarios, roles y permisos, sucursales, empresas, configuración, UVT y usura. Al modificar guarda solo lo que cambió; nunca contraseñas, hashes ni tokens; iniciar sesión no deja rastro. La acción se nombra crear, modificar, eliminar o estado_[nuevo estado]. El Dueño consulta la de su empresa; el Super Admin, la de cualquiera. Aún no existe el **modo soporte** del Super Admin: hoy actúa con su propio usuario e `impersonado_por` queda vacío. Detrás de un proxy hay que configurar los encabezados reenviados para registrar la IP real. | RF-AUD-01, 02 |
| D-13 | Panel de finanzas (2026-12-15) | El panel del Dueño se **calcula en vivo** desde ventas, gastos, abonos y el libro de caja (siempre cuadra con lo registrado; sin tabla de resúmenes por ahora). Periodos: día, semana (lunes a domingo), mes o rango de hasta 366 días, en la zona horaria de la empresa; el anterior es el día, la semana o el mes previo (o los mismos días justo antes). **Ventas y margen** cuentan las ventas registradas el día en que se hicieron (contado y crédito, RN-08); las anuladas se restan. **Flujo de efectivo** = lo cobrado (pagos de contado, cuotas iniciales y abonos) − lo que salió (devoluciones por anulación y gastos, de la caja o por fuera); retiros y otros ingresos son movimientos internos de la caja y no cuentan. Los avisos DIA_SIN_GANANCIA y el resumen periódico (RF-FIN-04, 05) llegaron con Notificaciones, también calculados en vivo (D-15). | RF-FIN-01, 02, 03, 06, RN-08, RN-15 |
| D-14 | Lectura de la factura PDF (2026-12-15) | Primera parte de P-08: **PDF digital** con lectura **genérica**, sin plantilla por proveedor. El texto se saca con PdfPig (librería local, sin costo por página) y se arma renglón por renglón como se ve. Se leen el **número** ("Factura … No. FE-123"), la **fecha de emisión** (nunca la de vencimiento), el **subtotal** y el **total a pagar**. Un renglón es una línea de producto si trae una **referencia conocida** (primero la que usa ese proveedor, luego la propia del producto) o si **cantidad × valor unitario = total de la línea** (también con descuento o IVA en %). El costo es el valor unitario antes de IVA, neto del descuento de la línea. Se aceptan números colombianos (1.250,50) e internacionales (1,250.50). Lo no leído queda en blanco con una **advertencia** que el empleado ve en la revisión. La recepción queda **en revisión** con el PDF guardado (RF-COM-12); la **fecha** es el día de carga (RN-30). Un archivo idéntico (huella SHA-256) o un número ya cargado no se duplican (RN-29). Las líneas no reconocidas se asocian en la revisión y la referencia queda guardada al confirmar (RF-COM-11). El pago que se agenda es el **total de la factura** (con IVA), editable en la revisión; sin él, la suma de las líneas. Un PDF **escaneado** o una foto (sin texto) queda con el archivo, sin líneas y con una advertencia: se escriben a mano mientras llega el OCR. **Siguen en P-08**: el OCR y el ajuste por proveedor con facturas reales. | RF-COM-07 a 12, RN-27, RN-29, RN-30 |
| D-15 | Notificaciones, parte 1 (2026-12-16) | Un **notificador** común (`INotificador`) guarda el aviso de la campanita y deja en cola un envío push por dispositivo y uno por WhatsApp, en la **misma transacción** del cambio que lo origina: si el cambio se deshace, el aviso también. A quién le llega sale del catálogo del evento (Dueño, vendedores, solicitante, responsable); **quien hizo el cambio no se avisa a sí mismo**. Canales: regla de la empresa (evento activo, campanita, push, WhatsApp y parámetros) y preferencias de cada usuario; con **horario de silencio** (tabla `horarios_silencio`, puede cruzar la medianoche) el push y el WhatsApp salen al terminar. Los trabajos corren en un **`BackgroundService`** de la API, no en Hangfire: despacha la cola cada 20 s y los avisos programados cada 30 min por empresa, con una **clave** por aviso para no repetirlo. Reintentos 1, 2, 4 y 8 min (máx. 5 intentos); un envío sin canal configurado, sin plantilla o sobre el tope queda **omitido** con el motivo. **WhatsApp** al número de `usuarios.telefono` (+57 si no trae indicativo), solo en pagos del negocio, día sin ganancia y resumen; el **Content SID** de cada plantilla va en la configuración del servidor (`Twilio:Plantillas`), por eso `plantillas_whatsapp` no se crea todavía. **Tope del plan**: al 80 % y al 100 % avisa al Dueño y al Super Admin (evento TOPE_WHATSAPP); al llegar, el WhatsApp se omite y siguen la campanita y el push. Push por FCM HTTP v1 con la cuenta de servicio (secreto). **Día sin ganancia** y **resumen periódico** se calculan en vivo como el panel (D-13): `resumenes_diarios` no se crea por ahora. Eventos conectados: venta, anulación, crédito nuevo, por aprobar y resuelto, cierre de caja con diferencia, importación con pendientes, cambio de precio, nombre o estado de un producto, stock bajo, crédito vencido, pago próximo y vencido, día sin ganancia y resumen. El recordatorio al cliente, los webhooks de Twilio y CALENDARIO_MODIFICADO llegaron con D-16; sigue el texto de las plantillas (P-06). | RF-NOT-01 a 07, RF-CAJ-04, RF-CAT-08, RF-IMP-13, RF-CAL-05, RF-FIN-04, 05 |
| D-16 | Notificaciones, parte 2 (2026-12-16) | **Recordatorio de pago al cliente** (tarea programada de Cartera, si el Dueño lo activa en la política y el cliente autorizó WhatsApp): N días antes del vencimiento (2 por defecto), el día del vencimiento y en mora como máximo uno cada N días (7 por defecto). Uno por crédito, tipo y día (tabla `recordatorios_cobro`, ahora del módulo Cartera). **Ley 2300**: solo de lunes a viernes de 7 a. m. a 7 p. m. y sábados de 8 a. m. a 3 p. m. en la hora de la empresa (fuera de la franja la tarea espera); el preventivo o el del vencimiento que cae en domingo o festivo se **omite** con el motivo, el de mora sale el siguiente día hábil. El límite de un contacto por semana por WhatsApp se aplica a la **mora** (los dos primeros son informativos, antes de deber): si hubo uno en los últimos 7 días, manual o automático, se espera. Lo que no sale queda **omitido** con su motivo (sin autorización, fuera de horario, festivo, tope de WhatsApp, WhatsApp sin configurar); lo que sale crea una **gestión de cobro automática**. El mensaje lleva negocio, valor y fecha de la cuota y saldo, sin links, y cómo darse de baja. Cuenta para el **tope mensual** (el control del cupo se comparte con los avisos y bloquea la fila del mes). **Festivos**: si el Super Admin no los carga para un año, se usan los **calculados por la Ley Emiliani** (fijos, trasladados al lunes y los de Pascua); puede cargar o corregir la lista (`/admin/festivos/{año}`). **Webhooks de Twilio** firmados (X-Twilio-Signature con el Auth Token; `Twilio:UrlPublica` da la URL firmada y el StatusCallback): estado enviado, entregado, leído o fallido de avisos y recordatorios; si el cliente responde **NO, BAJA, STOP o CANCELAR** se le quita la autorización de WhatsApp en **todas** las empresas que lo tienen con ese número (el remitente es el mismo para todas). **CALENDARIO_MODIFICADO** a los vendedores al crear o cambiar una obligación o una ocurrencia. Al registrar una gestión manual, el sistema **advierte** sin bloquear si es fuera del horario legal, si ya hubo un contacto por ese canal en la semana o si el cliente no autorizó WhatsApp (RF-CAR-11; atender al cliente en la tienda no cuenta). | RF-PLT-16, RF-CAR-11, RF-CAR-27 a 31, RF-CAL-06, RN-11, RN-22 |
| D-17 | Gestión de usuarios (2026-12-16) | El Dueño (permiso `usuarios.gestionar`) crea usuarios con **un rol** (DUENO o VENDEDOR) y sus **sucursales** (ninguna = todas); el usuario queda **invitado** y recibe por correo un **enlace de un solo uso** (72 horas) para crear su contraseña, con el que además queda con la sesión iniciada. Reenviar la invitación anula el enlace anterior. Si el correo no está configurado o no sale, la respuesta trae el enlace para entregarlo por otro medio. El **correo es único en toda la plataforma** (es el usuario de inicio de sesión). El **tope de usuarios del plan** cuenta invitados, activos y bloqueados. Nadie se bloquea ni se cambia el rol a sí mismo y la empresa conserva siempre **un Dueño activo**. **Bloquear** cierra las sesiones del usuario (su token de acceso vence en máximo 15 minutos). La caja solo se abre en las sucursales asignadas. **Recuperar la contraseña**: el usuario activo recibe un enlace de **1 hora**; la respuesta es igual exista o no el correo; al restablecerla se cierran sus sesiones y se levanta el bloqueo por intentos. También puede **cambiarla** con la actual. Los enlaces solo se guardan como hash SHA-256 (tabla `tokens_cuenta`). Correo por **Gmail SMTP** con MailKit (MIT) detrás de `IEnviadorCorreo`; los enlaces apuntan a `Web:UrlBase`. Sucursales y suspensión de empresas llegaron con D-18; sigue pendiente crear roles personalizados (RF-PLT-11). | RF-PLT-05, 08, 17, RNF-SEG-03, 04 |
| D-18 | Sucursales, empresas y CORS (2026-12-17) | **Sucursales** (permiso `sucursales.gestionar`): el Dueño las crea, edita, inactiva y reactiva; el plan limita las **activas** (Básico 1, Pro 3) y el nombre no se repite en la empresa (sin distinguir mayúsculas, tildes ni espacios). La principal no se inactiva; una inactiva conserva su historia. **Empresas** (Super Admin): lista con plan, estado, usuarios y sucursales activas frente al tope del plan, con búsqueda por nombre o NIT y filtro por estado. **Suspender** impide iniciar sesión y renovarla a todos los usuarios de la empresa, cierra sus sesiones (el token de acceso vence en máximo 15 minutos) y detiene sus tareas programadas; los datos se conservan y **reactivar** lo devuelve todo. **CORS**: solo los orígenes de `Web:OrigenesPermitidos` (en desarrollo, `http://localhost:4200` si no se configura) pueden llamar a la API desde el navegador; la sesión viaja en el encabezado `Authorization`, no en cookies. **Pendientes**: modo soporte (RF-PLT-04), cambio de plan, y productos, ventas del mes y consumo de WhatsApp en el resumen de cada empresa (RF-PLT-13). | RF-PLT-03, 06, 13 (parte) |
| D-19 | Exportaciones a Excel (2026-12-17) | Cada listado tiene su **`/excel`** con **los mismos filtros** y los mismos permisos: productos (costo y margen solo con `productos.ver_costos`), **inventario valorizado** (stock total × costo promedio y a precio de venta, con totales; solo con `productos.ver_costos`), kardex de un producto, ventas (el vendedor, solo las suyas), cartera (con una hoja de **saldo por edades de mora**: al día, 1–30, 31–60, 61–90 y más de 90 días, RF-CAR-14) y gastos (con el total). Faltantes y flujo de caja ya tenían el suyo. Sin paginar, hasta **50.000 filas** por archivo (para más, se acota el periodo). Fechas en la hora de la empresa; una hoja con encabezado fijo y filtros. Un solo generador compartido (`IGeneradorExcel`, ClosedXML). El inventario valorizado es el total de la empresa (no por sucursal). | RF-REP-01, RF-CAR-14 |
| D-20 | Cobro: recargos, agenda y comprobante (2026-12-17) | **Recargos por mora** (tarea diaria de Cartera, antes de avisos y recordatorios): con las condiciones **congeladas en el crédito** (RN-20), a cada cuota con saldo vencida hace más de los días de gracia le corresponde un recargo el primer día después de la gracia y, si la periodicidad es mensual, otro cada mes desde ese día; valor fijo o % del capital + interés de la cuota (redondeado al peso). Suma a la cuota y al saldo y queda como **cargo** (`cargos_credito`, único por cuota y fecha: la tarea no lo repite). El límite de usura se controla sobre la tasa de interés de la política; los recargos todavía no se suman a ese cálculo. **Condonar** (permiso `cartera.condonar`): solo un recargo no pagado (el abono cubre primero los recargos, RN-21), con motivo; baja de la cuota y del saldo y queda en la auditoría. **Agenda de cobro**: créditos con promesa de pago para hoy (primero) y con cuotas vencidas (más mora primero), con teléfono, WhatsApp autorizado, valor vencido y la última gestión; filtro por responsable. **Comprobante del abono**: texto para copiar o imprimir (negocio, NIT, número, fecha, cliente, venta, valor, método y saldo después del abono, que ahora se guarda en cada abono) y un enlace `wa.me` para enviarlo desde el celular del vendedor. | RF-CAR-08, 10, 25, 26, RN-20, RN-21 |
| D-21 | Conteo físico (2026-12-17) | Quien ajusta inventario (`inventario.ajustar`) crea el conteo de una sucursal con un alcance (todo, una **categoría con sus subcategorías**, una **ubicación** —sin importar mayúsculas ni espacios— o una **selección**) y lo asigna; se toma la **foto del stock** de cada producto y recibe número C-000001. El asignado cuenta **a ciegas** (no ve el stock del sistema), por la app (por id o referencia) o con el **Excel** (descarga la lista, llena "Cantidad contada" y la sube; lo que no se puede leer vuelve con su fila), puede corregir mientras esté abierto y lo **termina**. Quien aprueba ve las diferencias, puede reabrirlo o cancelarlo, y al **aprobar** cada diferencia entra al kardex como `ajuste_conteo` por **contado − foto**: así no se borran las ventas o entradas que hubo mientras se contaba. Si un ajuste dejaría stock negativo, no se aprueba nada. Los productos no contados no se ajustan. | RF-INV-06, 07, 08 |
| D-22 | Devoluciones (2026-12-17) | Con permiso de anular, se devuelve una parte o todo (líneas y cantidades) de una venta registrada, con motivo, número D-000001 y **con o sin reingreso al stock** (producto dañado). El valor de cada línea es su subtotal (con su descuento) en proporción a la cantidad; lo último de una línea toma exactamente lo que falta. No se devuelve más de lo vendido. **Contado**: se reembolsa por la caja abierta de quien la registra (efectivo por defecto u otro método; en efectivo no más de lo que hay). **Crédito**: baja el saldo desde la última cuota y solo se reembolsa por la caja lo que el cliente pagó de más; con saldo cero el crédito queda pagado. El movimiento de caja es de tipo **devolución**. Una venta con devoluciones ya **no se anula** (se registra otra devolución por lo que falta). En el **panel de finanzas** la devolución resta de las ventas el día en que se hace, y del costo solo si la mercancía volvió al stock (si no, es pérdida); el reembolso cuenta como salida. Avisa al Dueño (VENTA_ANULADA, "Venta anulada o devolución"). | RF-VEN-13, RN-10 |
| D-23 | Inventario quieto (2026-12-17) | Productos activos con stock (en una sucursal o en total) cuya **última venta** fue hace más de N días (90 por defecto, hasta 730) o que **nunca** se han vendido; primero los nunca vendidos y luego los de más días. Con permiso de costos muestra el **valor inmovilizado** (stock × costo promedio) y su total. En pantalla y en Excel; permiso `reportes.ver`. | RF-REP-02 |
| D-24 | Web: base (2026-12-17) | Angular 22 (componentes standalone, señales, sin zone.js) con **Angular Material 3** (MIT), en español (es-CO, pesos sin decimales). Carga perezosa por pantalla. **Sesión**: el token de acceso vive solo en memoria; el de renovación en `localStorage` para no pedir la contraseña al recargar (riesgo si hubiera XSS: Angular escapa todo lo que muestra y no se usa `innerHTML`; más adelante puede pasar a cookie `HttpOnly`). Un interceptor agrega el token y, ante un 401, renueva una sola vez para todas las peticiones a la vez. Las guardas ocultan lo que no se puede usar, pero la API es la que decide (RNF-SEG-05). El menú se arma según los permisos. En desarrollo `ng serve` reenvía `/api` a la API (sin CORS); en producción la dirección va en `environment.production.ts` y CORS en `Web:OrigenesPermitidos`. Primeras pantallas: entrar, recuperar y crear la contraseña (invitación y recuperación), inicio con el panel de finanzas y productos. La API ahora responde 400 (no 500) a un cuerpo mal formado. | RNF-SEG-04, 05, RF-PLT-07, 08, 17, RF-FIN-01, RF-CAT-04 |
| D-25 | Web: caja y ventas (2026-12-18) | Pantallas **Mi caja** (abrir con base, retiros e ingresos con motivo, libro, totales por método y cierre con arqueo que exige justificación si hay diferencia), **Nueva venta** y **Ventas** (historial con filtros, detalle imprimible, anular, devolución parcial y n.º de factura). En contado el primer método de pago toma lo que falta para el total (RN-06: los pagos suman exacto) y el **cambio** se calcula solo en pantalla: la API recibe lo que queda en caja, no lo que entregó el cliente. En crédito el plan de cuotas se pide a la simulación de la API al cambiar los datos, sin cálculo propio en el navegador. Si es el primer crédito y requiere aprobación (202), la pantalla avisa y se limpia. La web no duplica reglas del negocio: solo ayuda (cantidades máximas al devolver, justificación obligatoria) y la API decide. | RF-CAJ-01, 02, 03, RF-VEN-01 a 14, RF-CAR-03, 15, 24 |
| D-26 | Web: clientes y cartera (2026-12-18) | Pantallas **Clientes** (lista, ficha, edición, crédito habilitado y cupo), **Cartera** (lista con filtros y Excel, detalle del crédito con cuotas, abonos, gestiones y recargos con condonación), **Agenda de cobro** (llamar o WhatsApp con un toque) y **Solicitudes de crédito** (aprobar, rechazar, retirar). Al registrar un abono se muestra su comprobante con el enlace de WhatsApp que arma la API. Las advertencias de la Ley 2300 que devuelve la gestión se muestran al usuario sin impedir guardar. Las fechas escritas a mano se leen **día/mes/año** (adaptador propio de fechas: el nativo solo entiende el formato de EE. UU.) y los mínimos de los calendarios se toman a la medianoche. La sesión guardada **solo se borra si el servidor la rechaza** (4xx): si la API no responde (arrancando, sin red), se reintenta y el usuario no pierde la sesión. Los Excel se descargan con la sesión del usuario (`Content-Disposition` expuesto por CORS). | RF-CAR-05 a 10, 15, 16, 19, 25, 26, RF-REP-01 |
| D-27 | Web: inventario y compras (2026-12-18) | Pantallas de **producto** (crear y editar con los atributos de la plantilla de la industria, categorías y marcas nuevas desde el formulario; ficha con stock, proveedores del producto, ajuste manual y kardex con Excel), **Conteos físicos** (crear, registrar a mano o con Excel, terminar, revisar diferencias y aprobar), **Inventario quieto**, **Proveedores** y **Compras** en pestañas: faltantes agrupados por proveedor y ya marcados, órdenes (a mano o desde faltantes, enviar, Excel, cancelar, recibir) y recepciones (desde la orden, sin orden o desde la factura PDF). La **revisión de la recepción** muestra el costo contra el costo promedio de hoy y el margen con el precio nuevo, y permite asignar productos a las líneas de la factura no reconocidas; al confirmar se guarda primero lo editado y luego se confirma. Descartar pide confirmación (sin motivo: la API no lo guarda). Productos de la industria: la ficha muestra la etiqueta del atributo, no su clave. | RF-CAT-01 a 05, RF-INV-01 a 08, RF-COM-01 a 12, RF-REP-01, 02 |
| D-28 | Web: usuarios, ajustes y campanita (2026-12-18) | **Usuarios** (invitar con rol, sucursales y descuento máximo; editar; reenviar la invitación; quitar y devolver el acceso). Si el correo no salió, la web muestra el enlace de la invitación para copiarlo y entregarlo por un canal privado. **Ajustes del negocio** en el menú de la cuenta, con pestañas según el permiso: reglas (vender sin stock), sucursales y política de crédito. **Mi cuenta**: cambiar la contraseña (luego vuelve al login) y preferencias de notificación con horario de silencio. **Campanita** en la barra: el contador se consulta cada minuto (no hay push en la web todavía), la lista al abrirla, y cada aviso lleva a su pantalla según `entidadTipo`. Mientras la sesión se retoma al abrir, la página muestra "Cargando…". | RF-PLT-07, 08, 13, 17, RF-NOT-01, 05, RF-CAR-21, 22, RF-INV-09, RF-VEN-03 |
| D-29 | Web: gastos y calendario (2026-12-18) | **Gastos** (mes en curso por defecto, filtros, total, Excel; registrar con categoría nueva desde el formulario si es el Dueño; en efectivo sale de la caja por defecto), **Calendario** (próximos 30 días o por mes, totales vencido, por pagar y pagado, agrupado por día; pagar, cambiar monto o fecha de un vencimiento, omitirlo) y **Pagos del negocio** (crear, editar, activar y desactivar; las facturas de compra a crédito no se editan aquí). El menú lateral se agrupa por secciones. Corrección: las **categorías de gasto comunes** se crean la primera vez aunque antes exista otra ("Compras a proveedores" la crea una compra a crédito; antes, en ese caso nunca aparecían Arriendo, Servicios, etc.). La web reintenta retomar la sesión hasta unos 12 s mientras la API arranca. | RF-CAJ-05, 06, RF-CAL-01 a 04, RF-COM-07, RF-REP-01 |
| D-30 | Web: importación desde Excel (2026-12-18) | **Importar Excel**: plantilla, subir, vista previa con tarjetas que filtran las filas (listas, pendientes, repetidas, con error) y sus observaciones, aviso de proveedores inexistentes con **Validar de nuevo**, decisión de las repetidas en bloque o por fila (por defecto no se importan), confirmar con diálogo, seguimiento mientras guarda y reporte de las filas con problemas. **Pendientes**: bandeja con lo que le falta a cada producto y completar en lote (el nombre solo con uno marcado). Los campos que faltan se muestran en español en toda la web ("precio", no "precio_venta"). | RF-IMP-01 a 08, RF-CAT-02 |
| D-31 | Web: avisos y auditoría; sesión entre pestañas (2026-12-19) | **Ajustes → Avisos** (canales por evento, parámetros con sus valores por defecto aunque la empresa no los haya guardado, consumo de WhatsApp) y **Envíos**; **Auditoría** con filtros, cambios antes/después en palabras y enlace al registro. Dos fallas de la sesión que sacaban al usuario: (1) con dos pestañas abiertas, ambas renovaban a la vez con el mismo token rotativo y la API lo tomaba por robo y cerraba todas las sesiones: ahora las renovaciones se hacen de a una entre pestañas (`navigator.locks`); (2) la renovación compartía con el login el tope de 10 por minuto por IP (una tienda sale por una sola IP) y un 429 borraba la sesión: la renovación tiene su propio tope (`Seguridad:RenovacionesPorMinuto`, 60) y un 429 ya no cierra la sesión. El login sigue en 10 (RNF-SEG-06: más estricto en login). | RF-NOT-04, 06, 07, RF-AUD-02, RNF-SEG-04, 06 |
| D-32 | Web: Super Admin (2026-12-19) | Sección **Plataforma** del menú, visible solo con el rol SuperAdmin (guarda `conSuperAdmin`): **Empresas** (lista con plan y uso frente al tope, crear con sucursal y Dueño, suspender con confirmación, reactivar), **Datos legales** (tasa de usura, UVT y festivos por año) y **Auditoría global** (la misma pantalla de auditoría con filtro por empresa y el endpoint de soporte). La contraseña inicial del Dueño se genera al azar en el navegador (`crypto.getRandomValues`) y se muestra una sola vez para entregarla; el Dueño la cambia en Mi cuenta. El Super Admin no ve la campanita ni las preferencias de notificación (no pertenece a una empresa). | RF-PLT-01 a 03, 13, 15, 16, RF-CAR-22, RF-AUD-02 |
| D-33 | Web: pantallas restantes (2026-12-19) | Con esto la web cubre todas las rutas de la API salvo dos que no son pantallas: el registro del dispositivo para **push** (requiere la configuración web de Firebase, pendiente) y los **webhooks de Twilio** (los llama Twilio). Se agregaron: vehículos compatibles e historial de precio y costo en la ficha del producto; proveedores sugeridos por marca al asignar uno; categorías (con subcategorías, inactivar) y marcas; ficha del proveedor con sus marcas y productos; edición de órdenes en borrador (misma pantalla que la orden nueva); historial de cajas con su detalle (el vendedor ve las suyas); recordatorios por WhatsApp de cada crédito con el motivo de los omitidos; categorías de gasto; flujo de caja en Excel desde Inicio; página de todas las notificaciones. | RF-CAT-01, 07, 08, RF-PRV-01 a 03, RF-COM-04, RF-CAJ-04, RF-CAR-29, RF-CAJ-06, RF-FIN-04, RF-NOT-01 |
| D-34 | Push en el navegador (2026-12-19) | Completa lo que D-33 dejó sin pantalla. La configuración de la app web de Firebase (pública) va en la API junto a la cuenta de servicio (`Firebase:Web:*`) y la web la pide (`GET /notificaciones/push/configuracion`): se configura en un solo lugar por ambiente y sin recompilar la web. El permiso del navegador se pide solo cuando el usuario enciende **Avisos en este navegador** en Mi cuenta (los navegadores bloquean lo que se pide sin un clic); después el navegador se vuelve a registrar solo al entrar y se da de baja al cerrar sesión. Service worker propio sin el SDK de Firebase; el SDK de la página se carga solo al usarlo. Mientras no exista el proyecto de Firebase, el interruptor aparece deshabilitado con la explicación | RF-NOT-02 |
| D-35 | Seguridad (2026-12-24) | Revisión con ataques automáticos ([informe](seguridad/2026-12-24-revision-seguridad.md)). **Archivos**: se revisan nombre y contenido (sin doble extensión, macros, objetos ni archivos que se inflan). **Base de datos**: el administrador no entra por la red; la API no arranca con un usuario privilegiado y el suyo no puede cambiar permisos ni borrar empresas o usuarios. **Respuestas**: el vendedor no ve devoluciones ajenas y el login no revela qué correos existen. **Dominio**: se publicará con un **túnel de Cloudflare**, sin puertos abiertos ni registros con la IP del servidor (`infra/docker-compose.produccion.yml`). |
| D-36 | Auditoría de código (2026-12-24) | Revisión de endpoints, backend, web y base de datos ([informe](auditoria/2026-12-24-auditoria-codigo.md)). **Una pantalla, una petición**: un endpoint reúne lo que la pantalla necesita y cada parte respeta su permiso; de 192 endpoints quedan 181. **Acciones simultáneas**: aprobar, rechazar, confirmar o anular bloquea la fila antes de leerla, así dos clics a la vez no se registran los dos. **Base de datos**: índices por empresa y fecha y límites que faltaban. La recomendación principal, importar en segundo plano, se hizo en D-37. |
| D-37 | Importación en segundo plano (2026-12-24) | Confirmar solo deja la importación en la cola y responde de inmediato; un servicio de la API guarda las filas y la pantalla muestra el avance. 20.000 filas tardan minutos y Cloudflare corta las peticiones a los 100 segundos. La **cola es la propia base de datos** (estado `procesando`): si el servidor se reinicia, sigue donde iba sin repetir filas. Las importaciones de una empresa van **de a una**; varias empresas, a la vez. Los productos, el kardex y la auditoría quedan a nombre de **quien confirmó**. No se agregó un servicio de colas aparte: con este volumen no se justifica. |
| D-38 | Búsqueda de productos con índice (2026-12-25) | Cada producto guarda su **texto de búsqueda** (referencia, nombre, marca, categorías, vehículos, referencias de proveedor y atributos) con un índice de trigramas; lo mantienen disparadores de la base. Antes cada búsqueda armaba y comparaba el texto de todo el catálogo. Con 20.000 productos por empresa y 100.000 en total, el 95 % responde en 59 ms o menos (RNF-REN-01 pide 300). Con Row Level Security PostgreSQL no puede usar ese índice, así que busca una función de la base que **toma la empresa de la sesión** y solo devuelve identificadores. Los resultados son los mismos; los parecidos solo se buscan cuando lo escrito tal cual no llena la lista. Guardar un producto tarda unos 2 ms más. |
| D-39 | Dos personas editan el mismo producto (2026-12-25) | El formulario guarda **todos** los campos, así que con datos viejos pisaba lo que otra persona o una recepción habían cambiado. Ahora la consulta trae una `version` y editar la exige: si el producto cambió, la API responde 409 (`producto.cambiado`) y no guarda nada. La web **conserva lo escrito**, trae los datos nuevos que la persona no tocó y muestra qué cambió; si las dos cambiaron el mismo dato, queda lo del formulario y un botón permite usar el otro. Si lo que cambió no está en el formulario (un vehículo, un proveedor), se guarda sin preguntar. No se usó un candado mientras alguien edita: quedaría puesto si cierra la pestaña. |
| D-40 | Cuánto tiempo se guardan los registros (2026-12-25) | Se borran solos una vez al día: **avisos y sus envíos** a los 6 meses, **sesiones y enlaces de cuenta** a los 30 días de vencidos y **auditoría** a los 5 años. Los Excel que elimina una empresa, a los 15 días (D-44). Se conservan los avisos con envíos en cola y los de créditos abiertos, porque ese registro evita avisar dos veces la misma cuota. No se borran ventas, kardex, caja, cartera, gestiones y recordatorios de cobro ni el gasto mensual de WhatsApp. **La API no puede borrar esas tablas**: llama funciones de la base con el plazo escrito adentro, así que ni un error ni una API tomada borran la auditoría reciente. Los plazos los eligió el dueño del producto; **no salen de una norma**: conviene confirmarlos con un abogado antes de vender a otras empresas. |
| D-41 | Un solo comando para instalar y actualizar (2026-12-25) | **Servidor:** `bash infra/desplegar.sh` construye la API, guarda una copia de la base, aplica las migraciones que falten y cambia la API. La versión anterior atiende hasta el último paso: si la copia o una migración falla, sigue funcionando. **Computador:** `./iniciar.ps1` enciende la base, la pone al día y arranca la API y la web. Las migraciones las aplica la misma imagen en modo `migrar`, en **otro contenedor** que se apaga al terminar: entra como administrador por el socket local, sin red ni contraseña, y la API que atiende sigue sin esa conexión. No se unen las migraciones en una: cada base recuerda cuáles tiene. |
| D-42 | Cierre de la fase 1: detalle de venta, pruebas en GitHub y copia diaria (2026-12-27) | **Detalle para facturar** (RF-VEN-10): se copia para pegarlo en Excel o en otro programa y se descarga en PDF, sin costos; aclara que no es una factura electrónica (RNF-LEG-04). **Pruebas automáticas** en GitHub Actions con cada subida a `dev` y `main`: API con PostgreSQL real, web y un ensayo completo del despliegue. **Copia diaria** (RNF-DISP-02) con `infra/respaldar.sh`: base y facturas, cifradas antes de salir, a la nube que se elija; guarda 30 días y prueba sola la restauración cada mes. **Productos pendientes** (RF-IMP-10): la tabla se edita en línea, una fila a la vez, y se conserva el formulario que aplica un dato a varios (RF-IMP-11). |
| D-43 | Autorizaciones y contactos de cobro (2026-12-27) | Salió de comparar el código con las normas al preparar los textos legales. **Autorización de datos**: la casilla empieza sin marcar, con el texto que se le lee al cliente. Cada autorización, cambio de canal o de número, retiro y baja por WhatsApp queda en `autorizaciones_cliente`, que la API no puede editar ni borrar; las anteriores entraron con la fecha que se tenía y la nota de que no quedó quién las registró. Si a una venta a crédito le falta la autorización, la web abre la ficha del cliente sin perder la venta. **Canales**: además de WhatsApp se autorizan llamada y correo; sin número o correo, o sin la autorización de datos, el canal no se puede marcar. **Contactos** (RN-11): se cuentan por persona y por todos los canales. Cambia lo de D-16: una persona recibe máximo un recordatorio al día aunque tenga varios créditos, y ninguno si esa semana ya la contactaron por otro canal; el preventivo y el del vencimiento que no pueden salir quedan omitidos (`ya_contactado_semana`), y las moras se turnan para que ningún crédito se quede sin avisar. **Letras e íconos** servidos desde la propia web, no desde Google. **Falta**, a la espera del abogado: borrar o volver anónimos los datos de una persona, suspender el cobro por suplantación (Ley 2573 de 2026) y aprobar el texto de la autorización (`TextoAutorizacion`), que es provisional. | RNF-LEG-01, RNF-LEG-02, RF-CAR-11, RF-CAR-27 a 31, RN-11 |
| D-44 | Eliminar y deshacer importaciones (2026-12-28) | Salió de probar con el Excel del primer cliente. **Eliminar** se lleva el archivo y los productos que cargó: el dueño del producto aclaró que esa es la idea (la primera versión dejaba los productos). Los que nadie ha usado se borran de verdad, porque la referencia es única por empresa y si solo se ocultaran no se podría importar el archivo corregido; antes se guarda una **copia completa** (producto, existencias, kardex, precios, proveedores y compatibilidades). Los ya usados no se pueden borrar sin dañar ventas y compras: se avisa cuáles son y, si el Dueño marca la casilla, quedan **inactivos y en cero** con un movimiento de ajuste. **Reactivar** (Super Admin) devuelve todo como estaba; si la empresa ya usa una referencia en otro producto, ese no vuelve y se informa. La limpieza diaria borra archivo y copia a los 15 días. **Deshacer** retira solo los productos sin uso y deja el archivo en la vista previa para importarlo otra vez; ahí los cambios hechos a mano se pierden, y la pantalla lo avisa. En los dos casos, lo que la importación **actualizó** no se devuelve (no era suyo) y las categorías y marcas creadas se quedan. Si un Excel trae un producto inactivo y se elige actualizarlo, vuelve a quedar activo. La API sigue sin permiso para borrar el kardex: lo hacen funciones de la base que revisan la regla y la empresa. Todo queda en la auditoría. | RF-IMP-14, RF-IMP-15, RF-PLT-18, RN-04 |

### 9.2 Pendientes
| # | Tema | Impacto |
|---|---|---|
| P-05 | Nombre del producto: depende de la **empresa** (marca paraguas) que respaldará legalmente todos los productos. | Marca, dominio, correo con dominio propio, términos, responsable del tratamiento de datos |
| P-06 | Texto exacto de las plantillas de WhatsApp (aprobación de Meta como *utility*). | Fase 3 |
| P-07 | Contraseña de aplicación de Gmail para la cuenta *no-responder*: el código ya envía correos (D-17); falta crear la cuenta y configurar `Email:SmtpUser` y `Email:SmtpPassword` como secretos. | Antes de producción |
| P-08 | Lectura de facturas PDF: las **digitales** ya se leen con la lectura genérica (D-14). Falta: (1) **OCR** para las escaneadas o fotos (librería local como Tesseract o un servicio en la nube, con su costo por página) y (2) **ajustar la lectura por proveedor** con **muestras reales** de facturas de los proveedores del cliente 1. Alternativa a evaluar: leer el **XML de la factura electrónica** (UBL de la DIAN), que trae los mismos datos sin errores de lectura. | Fase 2 (RF-COM-08 a 12) |
