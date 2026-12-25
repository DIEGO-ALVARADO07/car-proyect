# Documentación del proyecto

Plataforma SaaS multiempresa de **inventario, ventas (contado y crédito), cartera, caja, proveedores, calendario de pagos y notificaciones**. Primer cliente: almacén de repuestos de carro (Colombia), una sucursal.

> Estado: API y web funcionando en desarrollo; falta publicarlas. La documentación se actualiza con cada entrega.

| # | Documento | Contenido |
|---|---|---|
| 1 | [SRS — Especificación de requisitos](01-SRS-especificacion-requisitos.md) | Alcance, roles, requisitos funcionales por módulo (con prioridad y fase), reglas de negocio, requisitos no funcionales, flujos y criterios de aceptación. |
| 2 | [Arquitectura y estructura src](02-arquitectura-y-src.md) | Stack actualizado, arquitectura, multitenant, notificaciones, trabajos programados, estructura de carpetas del código y hoja de ruta. |
| 3 | [Modelo de datos (MER)](03-modelo-de-datos.md) | Diagramas por módulo, propósito de cada tabla y decisiones de diseño. |
| 4 | [Vigilancia tecnológica](04-vigilancia-tecnologica.md) | Versiones y soporte, competencia, normativa, costos, qué ampliar y qué minimizar. |

## Manuales
| Manual | Contenido |
|---|---|
| [Instalación y ejecución](manuales/01-instalacion-y-ejecucion.md) | Requisitos, base de datos local, secretos, migraciones, ejecutar la API, pruebas y problemas frecuentes. |
| [Manual técnico](manuales/02-manual-tecnico.md) | Arquitectura, módulos, seguridad por empresa, convenciones, notificaciones, configuración, migraciones y cómo ampliar el sistema. |
| [Manual del administrador](manuales/03-manual-administrador.md) | Super Admin (empresas, usura, UVT, festivos, soporte) y Dueño (roles, reglas, notificaciones, auditoría). |
| [Manual de usuario](manuales/04-manual-usuario.md) | Tareas del día a día por rol: caja, ventas, cartera, inventario, compras, calendario, finanzas y notificaciones. |
| [Despliegue](manuales/05-despliegue.md) | Producción con Docker: base de datos, migraciones, variables, HTTPS, Twilio, actualizaciones, copias de seguridad y seguridad. |
| [Informe de seguridad](seguridad/2026-12-24-revision-seguridad.md) | Revisión de diciembre de 2026: qué se probó, qué se corrigió y qué queda pendiente. |
| [Auditoría de código](auditoria/2026-12-24-auditoria-codigo.md) | Endpoints, backend, web y base de datos: fallos corregidos y lo que se recomienda hacer. |

## Base de datos
| Archivo | Uso |
|---|---|
| [database/01_schema.sql](database/01_schema.sql) | Esquema completo (68 tablas; tres están previstas y todavía no se crean). Importable en dbdiagram.io, DBeaver, pgModeler, DataGrip. |
| [database/02_seguridad_rls.sql](database/02_seguridad_rls.sql) | Aislamiento por empresa con Row Level Security. |
| [database/03_datos_iniciales.sql](database/03_datos_iniciales.sql) | Planes, plantillas, permisos, roles y eventos. |
| [database/diagramas/](database/diagramas/) | PNG, SVG y fuente Mermaid de cada diagrama. |

## Decisiones clave
- Sin código de barras: el inventario entra por **Excel con plantilla** y bandeja de **pendientes por completar**.
- Venta **contado o crédito**; el crédito abre el módulo de **Cartera** (cliente, cuotas, abonos, seguimiento).
- La app **registra** ventas y pagos; **no** cobra ni factura (muestra el detalle para facturar a mano).
- Solo en línea por ahora; modo offline en una fase posterior.
- Entidad **sucursales** desde el inicio, aunque el cliente 1 tenga una.
- Push (FCM) para el día a día; WhatsApp (Twilio) solo para pagos próximos/vencidos, día sin ganancia, resumen económico y **recordatorios informativos de pago al cliente**.
- Crédito: el Dueño aprueba **solo el primer crédito** de cada cliente; intereses y recargos los define cada Dueño, con tope en la tasa de usura.
- El cliente es un **registro**, no un usuario: no inicia sesión.
- Correo: Gmail SMTP con cuenta dedicada *no-responder* (credenciales como secreto).
- Nombre del producto: pendiente, depende de la empresa que respaldará los productos.
