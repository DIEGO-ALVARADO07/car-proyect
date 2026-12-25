# Arquitectura, stack y estructura del código fuente (src)

**Versión:** 0.1 · **Fecha:** 2026-12-08 · Complementa al [SRS](01-SRS-especificacion-requisitos.md).

> Este documento describe **cómo** se construirá. Todavía no existe código: la estructura `src/` de la sección 4 es la que se creará al iniciar la Fase 0.

---

## 1. Stack tecnológico (actualizado con la vigilancia tecnológica)

| Capa | Tecnología | Versión objetivo | Por qué |
|---|---|---|---|
| API | ASP.NET Core Web API (C#) | **.NET 10 LTS** (soporte hasta nov-2028) | Lo dominas; liviano (≈100–200 MB RAM); .NET 9 y .NET 8 salieron de soporte el 10-nov-2026, por eso **no** se usa .NET 9 como decía el plan inicial. |
| ORM | Entity Framework Core 10 + Npgsql | 10.x | *Named query filters* (nuevo en EF 10): filtro "Tenant" y "SoftDelete" separados. |
| Base de datos | PostgreSQL | **18** (subir a 19 en 2027) | RLS, JSONB, `uuidv7()`. La 19 salió el 19-nov-2026; se espera a sus primeras versiones menores y a que los proveedores administrados la ofrezcan. |
| Web | Angular + **Angular Material** (MIT) | **Angular 22** | Standalone components, signals, zoneless. Angular pasó a ciclo de 12 meses: la v23 llega en jun-2027. No se usa PrimeNG: desde la v22 exige licencia PrimeUI (ver vigilancia tecnológica, hallazgo 13). Misma librería que clean-proyect. |
| Android (iOS después) | Ionic + Capacitor | **Capacitor 8** | Mismo código Angular → Android hoy, iOS después. |
| Tiempo real | SignalR | incluido en .NET | Notificaciones en la app abierta. |
| Push | Firebase Cloud Messaging | — | Gratis; Android, web y luego iOS (vía APNs). |
| WhatsApp | Twilio WhatsApp API | SDK `Twilio` | Cuenta existente del Super Admin. |
| Trabajos programados | `BackgroundService` de .NET (sin librería) | — | Despacha la cola de envíos y corre los avisos programados (D-15). Hangfire queda como opción si los trabajos crecen. |
| Excel | ClosedXML | — | Licencia MIT. |
| PDF | QuestPDF | — | Licencia Community gratis para empresas con ingresos < US$1M/año. |
| Leer PDF | PdfPig | 0.1.x | Texto de las facturas PDF de los proveedores (D-14). Licencia Apache 2.0, 100 % .NET, local. No hace OCR. |
| Validación | FluentValidation | — | Reglas de entrada por comando. |
| Logs | Serilog + Seq (o Grafana Cloud free) | — | Logs estructurados. |
| Errores | Sentry (plan free) | — | Front y back. |
| Pruebas | xUnit, Testcontainers (PostgreSQL), Playwright | — | Integración con BD real y E2E. |
| Contenedores / CI | Docker + GitHub Actions | — | Mismo contenedor en local y producción. |

### Hosting inicial (≈ US$15–30/mes)
| Componente | Opción recomendada |
|---|---|
| API (contenedor) | VPS Hetzner/DigitalOcean (2 vCPU, 4 GB) o Railway/Render |
| PostgreSQL administrado | Neon, Railway o DigitalOcean Managed (backups automáticos) |
| Web Angular | Cloudflare Pages (gratis, CDN, HTTPS) |
| Archivos | Cloudflare R2 (sin costo de salida) |
| Dominio + DNS | Cloudflare |

---

## 2. Vista de arquitectura

```mermaid
flowchart LR
    subgraph Clientes
        W[Web Angular - PC / iOS PWA]
        A[App Android - Capacitor]
    end
    subgraph Nube
        CF[Cloudflare Pages - archivos web]
        API[API .NET 10 - monolito modular]
        HF[Servicio en segundo plano - envíos y avisos]
        DB[(PostgreSQL 18 + RLS)]
        R2[(Cloudflare R2 - archivos)]
    end
    subgraph Externos
        FCM[Firebase Cloud Messaging]
        TW[Twilio WhatsApp]
    end
    W -- HTTPS --> CF
    W -- REST + SignalR --> API
    A -- REST + SignalR --> API
    API --> DB
    API --> R2
    HF --> DB
    HF --> FCM
    HF --> TW
    FCM -. push .-> A
    FCM -. web push .-> W
    TW -. webhook estado .-> API
```

### 2.1 Monolito modular + Clean Architecture
- Un solo despliegue (rápido y barato), dividido en **módulos** que equivalen a contextos de negocio: Plataforma, Catálogo, Importación, Proveedores, Inventario, Ventas, Cartera, Caja y Finanzas, Compras, Calendario, Notificaciones, Auditoría.
- Cada módulo tiene sus capas: **Domain** (reglas), **Application** (casos de uso), **Infrastructure** (EF Core, integraciones) y expone sus endpoints en la API.
- Los módulos se comunican por **interfaces públicas** o **eventos de dominio internos** (ej. `VentaRegistrada` → Inventario descuenta, Caja registra, Notificaciones avisa). Si un día un módulo necesita escalar aparte, se extrae como servicio.

### 2.2 Multitenancy (aislamiento de empresas)
1. El `tenant_id` viaja dentro del JWT; `HttpTenantContext` lo expone como `ITenantContext` (nunca se toma del cuerpo, la URL ni los encabezados).
2. EF Core 10 aplica el **named query filter** `"Tenant"` a toda entidad con `TenantId`.
3. La API se conecta como **`inventario_app`** (sin superusuario ni `BYPASSRLS`). `RlsSessionInterceptor` ejecuta `set_config('app.tenant_id', …)` y `set_config('app.bypass_rls', …)` al abrir cada conexión y de nuevo si el contexto cambia, y PostgreSQL aplica **Row Level Security** (migración `RowLevelSecurity`). Npgsql limpia la sesión al devolver la conexión al pool, así que los valores no pasan entre peticiones. Las migraciones corren con el administrador, dueño de las tablas, al que RLS no aplica (no se usa `FORCE ROW LEVEL SECURITY`). Cada módulo tiene su propio DbContext e historial de migraciones (`__ef_migraciones_<modulo>`); la migración que crea una tabla de empresa también activa su política `p_tenant` y crea a mano la llave foránea a `tenants`. Plataforma se migra primero.
4. Las operaciones que deben buscar antes de conocer la empresa (login, renovar sesión, Super Admin inicial) usan `ITenantContext.ElevarAccesoSistema()` en un bloque `using` acotado. No existe otra forma de saltarse el filtro.
   - La búsqueda rápida de productos es el único caso en que la base consulta sin RLS: con la política activa PostgreSQL no puede usar el índice de texto. `app_buscar_productos` (`SECURITY DEFINER`) toma la empresa **de la sesión**, no como dato, y solo devuelve identificadores; los productos se leen después con su política (D-38).
5. **Una conexión por petición** (`ConexionCompartida`) la usan los DbContext de todos los módulos. Así `IUnidadDeTrabajo` abre una sola transacción que abarca varios módulos (producto + kardex + fila importada; venta + consecutivo + kardex + caja + crédito; recepción + kardex + costos y precios + orden + obligación de pago; pago de una obligación + gasto + caja): o se guarda todo o nada. Es la base de la consistencia entre módulos sin transacciones distribuidas.
   - Dentro de esa transacción, lo que dos personas pueden tocar a la vez se **bloquea por fila**, siempre en el mismo orden: el consecutivo (`INSERT ... ON CONFLICT`, así el número de una venta fallida se devuelve y no hay saltos), las existencias de cada producto (ordenadas por producto) y la sesión de caja (`SELECT ... FOR UPDATE`: una venta no entra en una caja que se está cerrando). Anular bloquea la venta para no devolver el stock dos veces; abonar y anular bloquean el crédito (dos abonos no superan el saldo y no se anula una venta mientras entra un abono); aprobar bloquea la solicitud de crédito (no se crean dos ventas).
   - Entre abrir un formulario y guardarlo pasan minutos, y ahí un bloqueo no sirve. Editar un producto exige la `version` que se leyó y responde 409 si ya no es la misma (D-39).
   - Cada módulo expone a los demás un contrato pequeño (`IRegistroMovimientos` de Inventario, `IRegistroCaja` e `IRegistroGastos` de Caja, `IRegistroCreditos` de Cartera, `RecepcionCatalogo` de Catálogo, `IRegistroObligaciones` de Calendario, `IConsecutivos` de Plataforma) y lee las tablas ajenas solo con entidades de lectura. Las dependencias van en un solo sentido: Ventas usa Inventario, Caja y Cartera; Cartera usa Caja; Compras usa Inventario (stock), Catálogo (costo promedio, precio y costo del proveedor) y Calendario (agenda el pago de la factura); Calendario usa Caja (el pago crea el gasto). Finanzas no tiene tablas: calcula el panel leyendo ventas, gastos, abonos y el libro de caja con entidades de lectura. Por eso la solicitud del primer crédito vive en Ventas (al aprobarla se registra la venta) y el crédito, sus cuotas y abonos en Cartera.
6. **Auditoría** (RF-AUD-01): `AuditoriaInterceptor` revisa en cada `SaveChanges` las entidades `IAuditable` y escribe en `auditoria` quién, qué, cuándo, desde qué IP y los valores antes y después, en la misma transacción (si no había una, la abre). Cada entidad decide qué cambios no aportan (por ejemplo, el último acceso del usuario). La tabla es de solo inserción y la migra Plataforma.
7. Pruebas automáticas (`tests/Inventario.IntegrationTests`) intentan leer, crear y modificar datos de otra empresa —incluso quitando el filtro de EF Core— y deben fallar.

### 2.3 Flujo de notificaciones
```mermaid
sequenceDiagram
    participant V as Vendedor (app)
    participant API as API
    participant DB as PostgreSQL
    participant N as Enrutador de notificaciones
    participant HF as Despachador de envíos
    participant FCM as FCM
    participant TW as Twilio
    V->>API: POST /ventas
    API->>DB: Guarda venta, kardex, caja (1 transacción)
    API-->>N: Evento VentaRegistrada
    N->>DB: Regla del evento + preferencias + notificación in-app
    N-->>V: SignalR (si el Dueño tiene la app abierta)
    N->>HF: Encola envío push
    HF->>FCM: Push al Dueño
    Note over HF,TW: WhatsApp solo para PAGO_PROXIMO, PAGO_VENCIDO,<br/>DIA_SIN_GANANCIA, RESUMEN_PERIODICO<br/>y recordatorios informativos al cliente
    HF->>TW: Mensaje con plantilla (si aplica y hay cupo)
    TW-->>API: Webhook de estado (entregado/leído/fallido)
```

### 2.4 Trabajos programados

Los corre un `BackgroundService` dentro de la API (D-15): cada 20 s despacha los envíos listos de todas las empresas (`FOR UPDATE SKIP LOCKED`, así dos instancias no envían lo mismo) y cada 30 min corre los avisos programados de cada empresa activa en su zona horaria. Cada aviso lleva una clave para no repetirse. Se apaga con `Notificaciones:Trabajos:Activo = false`. Hoy están: pagos próximos y vencidos, créditos vencidos, recordatorios de pago al cliente (D-16), stock bajo agrupado, día sin ganancia, resumen periódico y reintentos de envío; los demás de la tabla llegan con sus partes. Twilio informa el estado de cada WhatsApp y las respuestas del cliente por webhooks firmados (`/api/v1/webhooks/twilio/estado` y `/entrante`).

| Trabajo | Frecuencia | Qué hace |
|---|---|---|
| Importaciones confirmadas | Al confirmar, y cada 15 s por si quedó alguna a medias | Guarda las filas (producto + kardex), cada una en su transacción (D-37). Es un servicio aparte (`ServicioImportaciones`), para que una importación larga no atrase los avisos |
| Borrado de registros viejos | Al arrancar y cada 24 h, para toda la plataforma | Avisos y envíos de más de 6 meses, accesos vencidos hace más de 30 días y auditoría de más de 5 años, por lotes de 2.000 (D-40) |
| Vencimiento de solicitudes de crédito | Cada 15 min | Marca como *vencidas* las solicitudes no resueltas y avisa al vendedor |
| Recargos por mora | Diario | Aplica el recargo configurado a cuotas vencidas fuera de los días de gracia |
| Recordatorios de pago al cliente | Cada hora (solo L–V 7–19 h y sáb. 8–15 h locales, sin festivos) | Envía los recordatorios informativos programados o los omite con motivo |
| Cierre diario | Cada hora (evalúa empresas cuya medianoche local pasó) | Suma en vivo las ventas y los gastos del día (la tabla `resumenes_diarios` todavía no se crea); dispara DIA_SIN_GANANCIA |
| Ocurrencias de obligaciones | Diario | Genera las próximas ocurrencias recurrentes (90 días adelante) |
| Recordatorios de pago | Diario 8:00 a. m. local | PAGO_PROXIMO y PAGO_VENCIDO |
| Mora de cartera | Diario | Marca cuotas/créditos vencidos; CREDITO_VENCIDO |
| Resumen periódico | Lunes / día 1 del mes | RESUMEN_PERIODICO por WhatsApp |
| Stock bajo agrupado | Cada X horas | Un solo aviso con todos los productos nuevos bajo mínimo |
| Reintentos de envío | Automático | Reintento exponencial de push/WhatsApp fallidos |

### 2.5 Correo electrónico
| Aspecto | Decisión |
|---|---|
| Proveedor inicial | **Gmail SMTP** con una cuenta dedicada tipo *no-responder* del Super Admin |
| Conexión | `smtp.gmail.com`, puerto 587 con STARTTLS (o 465 con SSL) |
| Autenticación | Verificación en dos pasos activa en la cuenta + **contraseña de aplicación** de 16 caracteres (Google ya no acepta la contraseña normal) |
| Límite | ~500 destinatarios por día en cuentas personales (dato de fuentes secundarias); suficiente para invitaciones y recuperación de contraseña |
| Secretos | `Email__SmtpUser` y `Email__SmtpPassword` en *user-secrets* (desarrollo) y variables de entorno (producción). **Nunca** en el repositorio ni en el chat |
| Código | Interfaz `IEnviadorCorreo` (SharedKernel) implementada con **MailKit** (MIT); plantillas HTML y texto de invitación y recuperación de contraseña (D-17). Configuración: `Email:SmtpHost` (smtp.gmail.com), `Email:SmtpPort` (587), `Email:Remitente`, `Email:NombreRemitente`; enlaces hacia `Web:UrlBase` |
| Futuro | Cuando exista la empresa y su dominio: proveedor transaccional (Resend, Amazon SES, etc.) con SPF/DKIM/DMARC, sin cambiar el resto del código |

Correos del sistema: invitación de usuario (RF-PLT-17), recuperación de contraseña (RF-PLT-08), bienvenida de empresa nueva (RF-PLT-01) y, opcionalmente, copia del resumen periódico.

---

## 3. Repositorio: monorepo

Front y back se compilan y despliegan **por separado**, pero viven en **un solo repositorio**: un cambio de funcionalidad (API + pantalla) va en un solo commit/PR, el cliente TypeScript se genera desde el OpenAPI del backend y un solo CI despliega solo lo que cambió (filtros por ruta). Cuando haya equipos separados se puede dividir.

---

## 4. Estructura del código fuente (src) propuesta

```
car-proyect/
├── backend/
│   ├── Inventario.slnx                       # Solución (formato nuevo .slnx de .NET 10)
│   ├── Directory.Build.props                 # net10.0, nullable, advertencias = errores
│   ├── Directory.Packages.props              # Versiones NuGet centralizadas
│   ├── src/
│   │   ├── Api/                              # Host ASP.NET Core
│   │   │   ├── Program.cs
│   │   │   ├── Endpoints/                    # Minimal APIs agrupadas por módulo
│   │   │   ├── Middleware/                   # Tenant, errores, correlación
│   │   │   ├── Hubs/                         # SignalR (NotificacionesHub)
│   │   │   └── appsettings*.json             # Sin secretos
│   │   ├── SharedKernel/                     # Base común SIN dependencias de infraestructura
│   │   │   ├── Domain/                       # Entity, AggregateRoot, IDomainEvent, ITenantEntity
│   │   │   └── Application/                  # ITenantContext, Result, paginación
│   │   ├── SharedKernel.Infrastructure/      # EF Core + PostgreSQL: ModuleDbContext (filtro Tenant),
│   │   │                                     # interceptores (RLS, auditoría), Outbox
│   │   ├── Modules/
│   │   │   ├── Plataforma/                   # Tenants, sucursales, usuarios, roles, permisos, auth
│   │   │   │   ├── Plataforma.Domain/
│   │   │   │   ├── Plataforma.Application/
│   │   │   │   └── Plataforma.Infrastructure/
│   │   │   ├── Catalogo/                     # Productos, categorías, marcas, compatibilidades
│   │   │   ├── Importacion/                  # Plantilla, validación, pendientes
│   │   │   ├── Proveedores/
│   │   │   ├── Existencias/                  # Módulo Inventario: kardex, existencias, conteos
│   │   │   │                                 # (en código se llama Existencias para no chocar
│   │   │   │                                 # con el espacio de nombres raíz Inventario.*)
│   │   │   ├── Ventas/                       # Ventas, devoluciones, detalle para facturar
│   │   │   ├── Cartera/                      # Créditos, cuotas, abonos, gestiones de cobro
│   │   │   ├── Caja/                         # Cajas, sesiones, movimientos, gastos, resúmenes
│   │   │   ├── Compras/                      # Faltantes, órdenes, recepciones
│   │   │   ├── Calendario/                   # Obligaciones y ocurrencias
│   │   │   ├── Notificaciones/               # Notificador, despachador, FCM, Twilio y servicio en segundo plano
│   │   │   └── Auditoria/
│   │   └── (sin Workers por ahora)           # Los trabajos corren en la API (D-15)
│   └── tests/
│       ├── Modules.<Modulo>.UnitTests/
│       ├── IntegrationTests/                 # Testcontainers PostgreSQL + RLS
│       └── ArchitectureTests/                # Reglas: Domain no depende de Infrastructure, etc.
├── frontend/
│   ├── angular.json · capacitor.config.ts · package.json
│   ├── android/                              # Proyecto nativo generado por Capacitor
│   └── src/
│       ├── app/
│       │   ├── core/                         # Auth, interceptores HTTP, guards, tenant, notificaciones
│       │   ├── shared/                       # Componentes y pipes comunes (moneda COP, fechas)
│       │   ├── api/                          # Cliente TypeScript GENERADO desde OpenAPI
│       │   ├── layout/                       # Shell web y móvil, menú por permisos
│       │   └── features/
│       │       ├── super-admin/
│       │       ├── dashboard/                # Panel del Dueño (flujo de caja, márgenes)
│       │       ├── catalogo/
│       │       ├── importacion/              # Plantilla, vista previa, bandeja de pendientes
│       │       ├── proveedores/
│       │       ├── inventario/
│       │       ├── ventas/                   # POS, historial, detalle para facturar
│       │       ├── cartera/
│       │       ├── caja/
│       │       ├── compras/
│       │       ├── calendario/
│       │       └── configuracion/            # Usuarios, roles, notificaciones
│       ├── environments/
│       └── firebase-messaging-sw.js          # Service worker web push
├── infra/
│   ├── docker-compose.yml                    # PostgreSQL, Seq, API local
│   ├── api.Dockerfile                        # Imagen de la API (ver docs/manuales/05-despliegue.md)
│   └── github-workflows/                     # CI: build, test, deploy por ruta
└── docs/                                     # Esta documentación
```

### 4.1 Convenciones
- **Lenguaje ubicuo en español** para el dominio (Venta, Abono, Obligación); términos técnicos en inglés (Repository, Handler).
- Un caso de uso = un comando o consulta (ej. `RegistrarVentaCommand`, `ObtenerFaltantesQuery`).
- Endpoints REST versionados: `/api/v1/...`.
- Dinero como `decimal` en C# y `numeric(14,2)` en BD; nunca `double`.
- Fechas en UTC en BD; conversión a la zona horaria de la empresa solo en reportes y en la interfaz.
- IDs UUIDv7 generados en la aplicación (`Guid.CreateVersion7()`).

---

## 5. Hoja de ruta

| Fase | Contenido | Entregable |
|---|---|---|
| **0 – Base** | Repo, Docker, CI, auth (JWT + refresh), multitenancy (filtros + RLS), roles y permisos, Super Admin mínimo (crear/suspender empresa) | Empresas aisladas con login |
| **1 – MVP operativo** | Proveedores con alias, catálogo, **importación Excel + pendientes**, kardex, POS web **contado y crédito**, **cartera** (aprobación del primer crédito, políticas de interés con tope de usura, cuotas, abonos, gestiones), caja (apertura, cierre), detalle para facturar, auditoría | Piloto con el cliente 1 |
| **2 – Control del dueño** | Faltantes → órdenes → recepción, export Excel, gastos, **panel de flujo de caja y márgenes**, conteos físicos, devoluciones, agenda de cobro y Ley 2300 | El Dueño controla el negocio desde el panel |
| **3 – Movilidad y alertas** | App **Android**, **calendario de pagos**, notificaciones in-app + **push** + **WhatsApp** (empresario y recordatorios informativos al cliente), trabajos programados | App en Play Store (prueba interna) |
| **4 – SaaS comercial** | Más plantillas de industria, planes y límites, roles personalizados, onboarding guiado, cobro de suscripción, iOS, 2FA, **modo offline** | Venta a nuevos clientes |

> Opcional: adelantar a la Fase 1 el centro de notificaciones in-app y el aviso de VENTA_REGISTRADA si el Dueño lo quiere desde el piloto.
