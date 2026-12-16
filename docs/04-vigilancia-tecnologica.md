# Vigilancia tecnológica

**Fecha de corte:** 2026-12-08 · **Versión:** 0.1
**Objetivo:** revisar el estado de las tecnologías elegidas, la competencia, la normativa y los costos externos para decidir **qué ampliar** y **qué minimizar** antes de empezar a construir.

> Método: búsqueda en fuentes oficiales (Microsoft, PostgreSQL, Angular, Capacitor, Twilio/Meta, DIAN, normogramas del Estado) y en fuentes secundarias (blogs de proveedores, comparativas, prensa). Los precios de la competencia vienen en su mayoría de blogs de los propios proveedores o de comparativas no independientes: **hay que confirmarlos** en cada sitio antes de usarlos comercialmente.

---

## 1. Resumen ejecutivo

| # | Hallazgo | Acción |
|---|---|---|
| 1 | **.NET 9 y .NET 8 quedaron sin soporte el 10-nov-2026.** .NET 10 es LTS hasta nov-2028. | Usar **.NET 10** (corrige el plan inicial que decía .NET 9). |
| 2 | **PostgreSQL 19** salió el 19-nov-2026 (mejor mantenimiento, inserciones con FK hasta 2× más rápidas). | Empezar en **PostgreSQL 18** (más disponible en proveedores administrados) y migrar a 19 durante 2027. |
| 3 | **Angular 22** es la versión actual; Angular pasó a un ciclo de 12 meses (v23 en jun-2027). | Usar **Angular 22**: menos migraciones durante el desarrollo. |
| 4 | **EF Core 10** trae *named query filters*: filtros "Tenant" y "SoftDelete" independientes. | Simplifica el multitenant; combinar con RLS de PostgreSQL. |
| 5 | Web push en iOS **solo funciona si la web se instala en la pantalla de inicio**; Safari no muestra imágenes ni botones en notificaciones. | La PWA sirve para iOS mientras tanto, pero hay que **guiar la instalación**. La app iOS nativa sigue en fase 4. |
| 6 | La competencia local (Alegra, Siigo, Loggro, World Office) gira en torno a **facturación y contabilidad**; las apps de micronegocio (Treinta) cubren fiados y ventas pero **sin profundidad en inventario de repuestos**. | Diferenciarse en: **compatibilidad vehicular, importación con pendientes, pedidos por proveedor/alias, cartera con seguimiento y alertas de negocio**. |
| 7 | Ventas ≥ **5 UVT (COP 261.870 en 2026)** requieren factura electrónica de venta; por debajo puede usarse documento equivalente POS electrónico. | Marcar automáticamente en la venta si **requiere factura electrónica** (ayuda al negocio sin facturar nosotros). |
| 8 | **Ley 2300 de 2023** limita horarios, canales y frecuencia de cobro. | Incorporada en Cartera (RN-11). Los recordatorios al cliente final (decisión D-03) son **informativos**, solo con autorización, en horario legal y máximo uno por semana en mora. |
| 10 | **Tasa de usura** dic-2026 (consumo y ordinario): **29,27 % E.A.** (nov-2026: 28,34 %). Cambia cada mes. | Los intereses que define el Dueño se validan contra la tabla `tasas_usura` que actualiza el Super Admin. |
| 11 | Meta clasifica los **recordatorios de pago** como plantillas *utility* (no marketing) si no incluyen promociones; puede recategorizarlas en revisiones. | Plantilla de recordatorio 100 % transaccional, sin ofertas. |
| 12 | **Gmail SMTP** personal: requiere contraseña de aplicación con verificación en dos pasos; ~500 destinatarios/día (fuentes secundarias). | Suficiente para el inicio; migrar a correo con dominio propio cuando exista la empresa. |
| 9 | WhatsApp: Meta cobra por plantilla según categoría y país; Twilio suma una tarifa por mensaje; los mensajes *utility* dentro de una ventana de servicio abierta no tienen cargo de Meta. Twilio publicó cambios de precios para oct-2026. | Mantener WhatsApp solo para 4 eventos y con tope por plan; revisar el costo real en la calculadora de Twilio antes de fijar precios del SaaS. |
| 13 | **PrimeNG 22 dejó de ser MIT** (dic-2026): pide una clave de licencia PrimeUI y sin ella muestra un aviso "Invalid PrimeUI License". La licencia *Community* es gratis y anual para organizaciones con menos de US$1M de ingresos, menos de 5 desarrolladores y menos de 10 empleados; la comercial cuesta US$599–799 por desarrollador, pago único. Los términos prohíben publicar la clave (el repositorio no debe contenerla). PrimeNG 21 y anteriores siguen siendo MIT. | **Decidido (2026-12-16): Angular Material (MIT)** para car-proyect y clean-proyect. La licencia *Community* se renueva gratis cada año mientras la empresa sea pequeña, pero los SaaS buscan crecer y la licencia ya cambió de reglas una vez; Material no tiene costo ni trámites y pesa menos (124 kB contra 166 kB al iniciar). clean-proyect ya migró y está probado. [Términos Community](https://primeui.dev/licenses/community) |

---

## 2. Estado de las tecnologías

| Tecnología | Estado a dic-2026 | Soporte / ciclo | Decisión | Fuente |
|---|---|---|---|---|
| .NET | .NET 10 LTS (nov-2025); .NET 11 STS (nov-2026) | 10 → nov-2028; 8 y 9 terminaron el 10-nov-2026 | **.NET 10 LTS** | [Microsoft .NET Support Policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) |
| EF Core | 10 con *named query filters* | Acompaña a .NET 10 | Filtro "Tenant" + RLS | [Microsoft Learn — Global/Named Query Filters](https://learn.microsoft.com/en-us/EF/core/querying/filters) |
| PostgreSQL | 19 (19-nov-2026); 18 estable | 5 años por versión mayor | **18 ahora, 19 en 2027** | [PostgreSQL 19 released](https://postgresql.org/about/news/postgresql-19-released-3449), [Release notes 19](https://www.postgresql.org/docs/19/release-19.html) |
| Angular | 22 (jun-2026); 22.3 prevista nov-2026 | Ciclo de 12 meses; v23 en jun-2027 | **Angular 22** | [InfoQ — Angular v22](https://infoq.com/news/2026/08/angular-v22-released), [endoflife.date/angular](https://endoflife.date/angular), [angular.love — nuevo ciclo](https://angular.love/angular-new-release-cycle-release-schedule-change-explained) |
| Capacitor | 8 (guía oficial de push con Firebase) | — | **Capacitor 8** | [Capacitor v8 — Push con Firebase](https://capacitorjs.com/docs/v8/guides/push-notifications-firebase) |
| FCM | Gratis | — | Push Android/web | [Capawesome — guía push 2026](https://capawesome.io/blog/capacitor-push-notifications-guide/) |
| Web Push iOS | Desde iOS 16.4, solo web apps en pantalla de inicio | — | PWA con guía de instalación | [WebKit — Web Push para iOS](https://webkit.org/?p=13878), [MagicBell — límites PWA iOS](https://www.magicbell.com/blog/pwa-ios-limitations-safari-support-complete-guide) |
| Twilio WhatsApp | Tarifa Twilio por mensaje + tarifa Meta por plantilla | Cambios de precio Meta oct-2026 | Solo 4 eventos, tope por plan | [Twilio WhatsApp pricing](https://www.twilio.com/en-us/whatsapp/pricing), [Twilio — cambios oct-2026](https://support.twilio.com/hc/en-us/articles/53100480177819-Notice-Changes-to-WhatsApp-s-Pricing-October-2026), [Meta — pricing](https://developers.facebook.com/docs/whatsapp/pricing) |

### 2.1 Puntos de atención técnicos
| Riesgo | Detalle | Mitigación |
|---|---|---|
| RLS con *connection pooling* | `SET` de sesión puede "filtrarse" a otra petición si se reutiliza la conexión. | Usar **`SET LOCAL`** dentro de la transacción (se borra al terminarla). Pruebas de integración que lo verifiquen. |
| Push en Android con ahorro de batería | Algunos fabricantes retrasan o bloquean notificaciones de apps en segundo plano. | Mensajes FCM de prioridad alta para eventos clave + centro in-app como respaldo. |
| iOS sin app nativa | Push solo con la PWA instalada; menos funciones en la notificación. | Pantalla de onboarding que enseñe "Agregar a inicio"; WhatsApp cubre lo crítico. |
| Plantillas de WhatsApp rechazadas | Meta puede rechazar o recategorizar plantillas (utility → marketing, más caro). | Redactar plantillas puramente transaccionales; tener texto alterno aprobado. |
| PostgreSQL 19 recién salido | Proveedores administrados tardan en ofrecerlo; primeras versiones menores corrigen errores. | Empezar en 18; el esquema no usa nada exclusivo de 19. |

---

## 3. Competencia

| Producto | Enfoque | Precio de referencia (COP/mes) | Fortalezas | Debilidades frente a nuestra propuesta |
|---|---|---|---|---|
| **Alegra** | Facturación electrónica, contabilidad, POS e inventario | Emprendedor 74.900; Pyme 163.900 (blog de Alegra). Terceros: ≈ 89.000 | Marca fuerte, facturación DIAN integrada | Inventario genérico; sin compatibilidad vehicular ni flujo de pedidos por proveedor/alias |
| **Siigo** | Contabilidad y facturación; POS por separado | Emprendedor ≈ 191.327 (blog de Siigo); terceros ≈ 139.000 | Muy extendido en contadores | Costo alto para un almacén pequeño; módulos separados |
| **Loggro** | POS y gestión para comercio y restaurantes | 98.990 – 253.990 (según blog de Alegra) | Enfoque en punto de venta | Funciones menos completas en planes equivalentes (según comparativa) |
| **World Office** | ERP con inventario avanzado (lotes, series, kardex valorizado) | 200.000 – 400.000 (según comparativa) | Inventario complejo | Pesado y costoso para una pyme de repuestos |
| **Treinta** | App gratuita para micronegocios: ventas, gastos, **fiados**, inventario, conteos | App gratuita con planes pagos (precio en Colombia no confirmado) | Muy simple, móvil, millones de usuarios | Pensada para tienda de barrio; sin proveedores con alias, pedidos, compatibilidad ni control de márgenes por vendedor |
| ERP internacionales para autopartes (Odoo con módulos, Easy WMS) | Distribuidores grandes | Alto (implementación) | Catálogos con estándares ACES/VCdb, WMS | Fuera del alcance y presupuesto de un almacén pequeño |

Fuentes: [Alegra vs Loggro](https://blog.alegra.com/colombia/alegra-vs-loggro-colombia/), [Alegra vs Siigo](https://blog.alegra.com/colombia/alegra-vs-siigo-colombia/), [Guía de software contable Colombia](https://www.guiadesoftware.com/blog/mejor-software-contabilidad-colombia), [La República — costos de software de gestión](https://www.larepublica.co/empresas/implementar-software-de-gestion-empresarial-puede-costar-desde-us-1-000-4511556), [Treinta en App Store](https://apps.apple.com/app/id1644703591), [La República — Treinta](https://www.larepublica.co/empresas/contamos-1-4-millones-de-micronegocios-que-estan-presentes-en-nuestra-plataforma-3974531), [ERP para repuestos — ACES/VCdb](https://ecosire.com/es/blog/erp-for-automotive-parts-distribution), [Mecalux — Distrimotos](https://interlakemecalux.com/case-studies/warehouses-distrimotos-integrando).

### 3.1 Posicionamiento sugerido
- **"El control del almacén, no la contabilidad"**: complementa al facturador que el negocio ya usa.
- Precio de entrada por debajo de los ERP (ej. COP 60.000–120.000/mes por empresa, a validar), con WhatsApp limitado por plan.
- Diferenciadores: búsqueda por **vehículo compatible**, **importación sin perder productos**, **faltantes por proveedor/alias a Excel**, **cartera con seguimiento legal**, **alertas de negocio** (día sin ganancia, pagos próximos).

---

## 4. Normativa colombiana relevante

| Norma | Qué dice (resumen) | Impacto en el producto | Fuente |
|---|---|---|---|
| Resolución DIAN 000165 de 2023 (compilada en la Res. 000227 de 2025) | Documento equivalente electrónico POS. Ventas ≥ 5 UVT (COP 261.870 en 2026) exigen factura electrónica de venta. | No facturamos, pero podemos **marcar la venta como "requiere factura electrónica"** cuando supere 5 UVT y llevar el control *Por facturar / Facturada*. | [DIAN — Documento equivalente electrónico](https://micrositios.dian.gov.co/sistema-de-facturacion-electronica/documento-equivalente-electronico), [Colombia Tramita — POS electrónico](https://colombiatramita.co/?p=1366), [Siempre al Día — facturación 2026](https://siemprealdia.co/colombia/impuestos/sistema-de-facturacion-electronica-en-colombia/) |
| Ley 2300 de 2023 ("Dejen de fregar") | Cobranza: L–V 7 a. m.–7 p. m., sáb. 8 a. m.–3 p. m., nunca domingos/festivos; no varios canales en la misma semana; solo canales autorizados; no contactar referencias personales; no visitas a domicilio o trabajo. Vigila la SIC. | Reglas en el módulo de Cartera (RN-11, RF-CAR-02, RF-CAR-11). **No** enviar recordatorios automáticos de cobro al cliente final sin control. | [Función Pública — Ley 2300](https://www.funcionpublica.gov.co/eva/gestornormativo/norma.php?i=213990), [Forvis Mazars — resumen](https://www.forvismazars.com/co/es/acerca-de-nosotros/noticias-publicaciones-y-media/nuestras-noticias-y-publicaciones/actualidad-juridica-y-tributaria/2024/conozca-la-ley-2300-de-2023), [CRC](https://www.crcom.gov.co/sites/default/files/normatividad/2024537299.pdf) |
| Tasa de usura (Superintendencia Financiera, certificación mensual) | Tope máximo de interés. Dic-2026, consumo y ordinario: 29,27 % E.A. Cobros adicionales sin contraprestación pueden computarse como interés. | Validación de las tasas que configura cada Dueño (RN-19); tabla `tasas_usura`. Recomendar a los clientes validar sus condiciones con un contador o abogado. | [La República — usura dic-2026](https://www.larepublica.co/finanzas/las-compras-con-tarjetas-de-credito-tendran-tasa-de-usura-de-29-27-durante-diciembre-4536849), [abceconomia — usura dic-2026](https://abceconomia.co/2026/12/01/tasa-de-usura-diciembre-2026-sube-29-27/), [Superfinanciera — IBC](https://www.superfinanciera.gov.co/publicaciones/10115946/superfinanciera-certifica-el-interes-bancario-corriente/) |
| Ley 1581 de 2012 (Habeas Data) | Autorización previa del titular, finalidad, derechos de consulta/rectificación/supresión. | Autorización registrada en `clientes`; política de tratamiento; contrato de encargo con cada empresa cliente. | Normativa vigente |

---

## 5. Costos de servicios externos (estimado inicial)

| Servicio | Modelo de cobro | Estimado para 1 cliente | Nota |
|---|---|---|---|
| Hosting API + BD + archivos | Mensual fijo | US$15–30 | Escala por réplicas, sin reescribir. |
| Firebase Cloud Messaging | Gratis | US$0 | Sin límite práctico de mensajes. |
| Twilio WhatsApp | Tarifa Twilio por mensaje (US$0,005) + tarifa Meta por plantilla según país/categoría | Con ~60 mensajes/mes por empresa, el orden es de **pocos dólares al mes** | Confirmar tarifa *utility* para Colombia en la calculadora de Twilio; cambios de Meta desde oct-2026. |
| Correo (Gmail SMTP) | Gratis con cuenta Gmail dedicada | US$0 | Invitaciones y recuperación de contraseña; ~500 destinatarios/día. Fuentes: [serversmtp — límites Gmail 2026](https://serversmtp.com/limits-of-gmail-smtp-server/), [Nylas — Gmail SMTP](https://developer.nylas.com/docs/cookbook/email/gmail-smtp-settings/). |
| WhatsApp a clientes finales | Igual que al empresario (plantilla *utility*) | Depende del número de créditos activos | Cuenta para el tope mensual del plan; se puede cobrar como adicional del plan Pro. |
| Google Play (publicar Android) | Pago único | US$25 | Cuenta de desarrollador. |
| Apple Developer (fase 4) | Anual | US$99/año | Solo cuando se haga iOS. |

---

## 6. Qué **ampliar** (oportunidades)

| # | Oportunidad | Valor para el negocio | Esfuerzo | Cuándo |
|---|---|---|---|---|
| A-1 | **Marca "requiere factura electrónica"** en ventas ≥ 5 UVT (valor UVT configurable por año) | Evita multas al cliente; refuerza el filtro *Por facturar* | Bajo | Fase 1 |
| A-2 | **Búsqueda tolerante a errores** con `pg_trgm` (trigramas) y sinónimos de repuestos ("pastillas" = "balatas") | Venta más rápida en mostrador | Bajo | Fase 1 |
| A-3 | **Sugerencia de pedido inteligente**: cantidad sugerida según rotación de las últimas N semanas, no solo stock mínimo | Menos faltantes y menos capital quieto | Medio | Fase 2–3 |
| A-4 | **Clasificación ABC** y productos sin movimiento | Decide qué pedir y qué liquidar | Bajo | Fase 2 |
| A-5 | **Asistente con IA** en lenguaje natural para el Dueño ("¿cuánto gané esta semana?", "¿qué le debo a Bosch?") sobre los resúmenes ya calculados | Diferenciador comercial fuerte | Medio | Fase 4 |
| A-6 | **Importación asistida por IA**: mapear automáticamente columnas de cualquier Excel a la plantilla y proponer categoría/marca | Menos fricción al vender a nuevos clientes | Medio | Fase 4 |
| A-7 | **Integración con facturadores** (API de Alegra/Siigo u otros) para enviar el detalle de la venta y traer el n.º de factura | Elimina la doble digitación | Medio–alto | Fase 4+ |
| A-8 | **Catálogo de compatibilidad estándar** (estilo ACES/VCdb, adaptado a marcas comunes en Colombia) compartido entre clientes de repuestos | Ahorra la carga de compatibilidades | Alto | Futuro |
| A-9 | **Traslados entre sucursales** (el modelo ya tiene los tipos de movimiento) | Necesario cuando haya clientes con varias sedes | Bajo–medio | Fase 4 |
| A-10 | **Modo offline** en Android (ventas en cola local y sincronización) | Continuidad sin internet | Alto | Fase 4 |
| A-11 | **Pedido al proveedor por WhatsApp** con el Excel/PDF adjunto desde el celular (compartir nativo, sin costo Twilio) | Agiliza compras | Bajo | Fase 2 |

## 7. Qué **minimizar** o aplazar

| # | Elemento | Por qué | Alternativa |
|---|---|---|---|
| M-1 | App **iOS nativa** | Costo (cuenta Apple, revisiones) y poco uso inicial | PWA instalable + WhatsApp para lo crítico |
| M-2 | **SignalR** en el MVP | Agrega complejidad de infraestructura | Push FCM + refresco al abrir la campanita; SignalR en fase 3 |
| M-3 | **Generación de PDF** del lado servidor (QuestPDF) | La impresión desde el navegador con CSS de impresión cubre el "detalle para facturar" | Vista de impresión; PDF solo para órdenes de compra si se pide |
| M-4 | **Fotos de productos** | Poco valor en repuestos para el día a día; costo de almacenamiento | Fase 2 opcional |
| M-5 | **Roles personalizados** | El cliente 1 solo necesita Dueño y Vendedor | Roles base; personalizados en fase 4 |
| M-6 | **Conteo por re-importación de Excel** | Duplica la lógica de importación | Conteo desde el celular primero |
| M-7 | **Comprobantes por WhatsApp al cliente** vía Twilio | Costo por mensaje sin mucho valor (los recordatorios de pago **sí** se hacen, decisión D-03) | El vendedor comparte el comprobante desde su propio WhatsApp (botón compartir) |
| M-8 | **Microservicios / Kubernetes** | Sobrecosto sin beneficio con pocos clientes | Monolito modular en un contenedor |
| M-9 | **Seq / Grafana propios** | Otro servicio que mantener | Sentry free + logs del proveedor de hosting al inicio |
| M-10 | **Multi-moneda** | Todos los clientes previstos usan COP | Campo `moneda` existe en `tenants` para el futuro |

---

## 8. Matriz de priorización (impacto vs esfuerzo)

```mermaid
quadrantChart
    title Oportunidades: impacto vs esfuerzo
    x-axis Bajo esfuerzo --> Alto esfuerzo
    y-axis Bajo impacto --> Alto impacto
    quadrant-1 Planificar
    quadrant-2 Hacer ya
    quadrant-3 Si sobra tiempo
    quadrant-4 Evitar por ahora
    A1 Factura 5 UVT: [0.15, 0.7]
    A2 Busqueda tolerante: [0.25, 0.85]
    A3 Pedido inteligente: [0.5, 0.8]
    A4 ABC: [0.2, 0.5]
    A5 Asistente IA: [0.6, 0.75]
    A6 Importacion IA: [0.55, 0.65]
    A7 Integracion facturador: [0.75, 0.7]
    A8 Catalogo compatibilidad: [0.9, 0.6]
    A10 Offline: [0.85, 0.55]
    A11 Pedido por WhatsApp: [0.15, 0.45]
```

---

## 9. Próxima revisión
Repetir esta vigilancia **cada 6 meses** o antes de cada fase: versiones (.NET 11/12, Angular 23, PostgreSQL 19.x), tarifas de WhatsApp, cambios de la DIAN y movimientos de la competencia.
