# Manual técnico

Para desarrolladores que mantienen o amplían el sistema. Complementa la [especificación de requisitos](../01-SRS-especificacion-requisitos.md) (qué hace y por qué; las decisiones D-xx), la [arquitectura](../02-arquitectura-y-src.md) y el [modelo de datos](../03-modelo-de-datos.md). Para dejarlo corriendo, ver el [manual de instalación](01-instalacion-y-ejecucion.md).

---

## 1. Visión general

SaaS multiempresa de inventario, ventas de contado y a crédito, cartera, caja, compras, calendario de pagos, finanzas y notificaciones. El primer cliente es un almacén de repuestos de carro en Colombia, pero nada del núcleo depende de esa industria: lo propio de cada tipo de negocio (atributos del producto, compatibilidades vehiculares) sale de una **plantilla de industria**.

| Pieza | Tecnología |
|---|---|
| API | .NET 10, ASP.NET Core Minimal APIs |
| Datos | PostgreSQL 18 con Row Level Security; EF Core 10 + Npgsql 10, nombres en `snake_case` (EFCore.NamingConventions) |
| Excel | ClosedXML (importación, plantillas y reportes) |
| PDF | PdfPig (lectura de facturas digitales de proveedores) |
| Push / WhatsApp | Firebase Cloud Messaging HTTP v1 / Twilio (Content Templates) |
| Pruebas | xUnit v3 + Testcontainers (PostgreSQL real) + `WebApplicationFactory` |
| Web (pendiente) | Angular 22 + Angular Material |

---

## 2. Arquitectura

**Monolito modular** con Clean Architecture por módulo: un solo proceso y una sola base de datos, pero cada módulo es dueño de sus tablas y de sus reglas.

```
backend/
├── src/
│   ├── Api/                          # Endpoints, seguridad (JWT, permisos), Program.cs, fábricas de diseño de EF
│   ├── SharedKernel/                 # Núcleo compartido sin infraestructura
│   │   ├── Domain/                   # Entity (UUIDv7), DomainException, FechaEmpresa, Festivos, Telefonos, Texto…
│   │   └── Application/              # Result/AppError, ITenantContext, IUnidadDeTrabajo, contratos entre módulos
│   ├── SharedKernel.Infrastructure/  # ModuleDbContext, interceptores (RLS y auditoría), almacén de archivos
│   └── Modules/<Módulo>/
│       ├── Inventario.<Módulo>.Domain          # Entidades y reglas (sin EF ni HTTP)
│       ├── Inventario.<Módulo>.Application     # Casos de uso (handlers), DTOs, contratos públicos del módulo
│       └── Inventario.<Módulo>.Infrastructure  # DbContext, configuraciones EF, migraciones, integraciones
└── tests/Inventario.IntegrationTests/  # Pruebas de punta a punta contra la API real
```

### Módulos

| Módulo | Responsabilidad | Tablas principales |
|---|---|---|
| Plataforma | Empresas (tenants), planes, plantillas de industria, sucursales, usuarios (invitación, bloqueo, recuperación de contraseña), roles y permisos, sesión, UVT, tasa de usura, festivos, configuración, auditoría | `tenants`, `usuarios`, `usuario_sucursales`, `roles`, `permisos`, `refresh_tokens`, `tokens_cuenta`, `festivos`, `auditoria`… |
| Proveedores | Proveedores, alias y marcas que manejan | `proveedores`, `proveedor_marcas` |
| Catálogo | Productos, categorías, marcas, atributos de la plantilla, compatibilidades, precios y su historial | `productos`, `categorias`, `marcas`, `historial_precios`… |
| Existencias | Kardex inmutable y stock por sucursal | `movimientos_inventario`, `existencias` |
| Importación | Carga de Excel con vista previa, duplicados y bandeja de pendientes | `importaciones`, `importacion_filas` |
| Caja | Cajas, sesiones con arqueo, libro de caja, gastos | `cajas`, `sesiones_caja`, `movimientos_caja`, `gastos` |
| Ventas | Clientes, ventas de contado y a crédito, anulación, facturación manual, solicitudes del primer crédito | `clientes`, `ventas`, `venta_detalles`, `venta_pagos`, `solicitudes_credito` |
| Cartera | Política de crédito, créditos y cuotas, abonos, gestiones de cobro, recordatorios por WhatsApp | `politicas_credito`, `creditos`, `credito_cuotas`, `abonos`, `gestiones_cobro`, `recordatorios_cobro` |
| Compras | Faltantes, órdenes de compra, recepciones (a mano o desde la factura PDF) | `ordenes_compra`, `recepciones`… |
| Calendario | Obligaciones de pago únicas y recurrentes y sus ocurrencias | `obligaciones`, `obligacion_pagos` |
| Finanzas | Panel y flujo de caja (lee de los demás; sin tablas propias) | — |
| Notificaciones | Campanita, push, WhatsApp, reglas, preferencias, horario de silencio, cola de envíos, tope de WhatsApp | `notificaciones`, `envios_notificacion`, `reglas_notificacion`… |

### Reglas entre módulos

- Un módulo **no** modifica tablas de otro. Para leerlas usa entidades `*Ref` de solo lectura mapeadas con `ExcludeFromMigrations()` (por ejemplo `ClienteRef` en Cartera).
- Para pedir algo a otro módulo usa un **contrato**: una interfaz en `SharedKernel/Application` o en el `Application` del módulo dueño (`IRegistroMovimientos`, `IRegistroCaja`, `IRegistroCreditos`, `INotificador`, `IWhatsAppClientes`, `IBajaWhatsApp`…).
- **Una conexión por petición** compartida por todos los `ModuleDbContext`. `IUnidadDeTrabajo.EjecutarAsync` abre una transacción y la une a todos los contextos del alcance: una venta descuenta stock, mueve la caja, crea el crédito y deja el aviso en una sola transacción; si algo falla, se deshace todo.

---

## 3. Multiempresa y seguridad de los datos

Cada tabla de negocio tiene `tenant_id`. El aislamiento tiene **dos capas**:

1. **Filtro global de EF Core** en `ModuleDbContext`: toda consulta lleva `tenant_id = <empresa de la sesión>`.
2. **Row Level Security en PostgreSQL**: cada tabla tiene la política `p_tenant`:
   `USING (app_es_bypass() OR tenant_id = app_tenant_actual())`. Aunque el código olvidara el filtro, la base de datos no devuelve ni acepta filas de otra empresa.

Piezas:

- La API se conecta como **`inventario_app`** (sin superusuario ni `BYPASSRLS`). Las migraciones corren como administrador. `GuardiaBaseDatos` lo comprueba al arrancar: con un usuario privilegiado, la API no arranca.
- `inventario_app` tampoco puede cambiar `roles` ni `rol_permisos`, ni borrar empresas, usuarios, sucursales o tokens (migración `PermisosMinimos`). Una función nueva que lo necesite debe devolver el permiso en su migración.
- `RlsSessionInterceptor` fija `app.tenant_id` y `app.bypass` en la sesión de PostgreSQL antes de cada comando (y los vuelve a fijar si el contexto cambió).
- `ITenantContext.ElevarAccesoSistema()` activa el *bypass* solo para procesos del sistema (despachador de envíos, webhooks, Super Admin) y se cierra con `using`.
- Las migraciones escriben **a mano** la llave a `tenants`, la política RLS y los `REVOKE` (por ejemplo, el kardex y la auditoría son de solo inserción; las tablas de historia no se borran).
- Prueba de referencia: `AislamientoEntreEmpresasTests`.

### Autenticación y autorización

- JWT HMAC-SHA256 de 15 minutos con claims `sub`, `tenant_id`, `role` y `permiso`. Token de renovación de 7 días, **rotativo**: reusar uno ya usado revoca todas las sesiones del usuario.
- 5 contraseñas erradas seguidas bloquean la cuenta 15 minutos; el login, la activación y la recuperación tienen un límite de 10 por minuto por IP (`Seguridad:LoginIntentosPorMinuto`) y la renovación de la sesión uno propio de 60 (`Seguridad:RenovacionesPorMinuto`), porque todos los empleados de una tienda suelen salir por la misma IP. Además hay un límite general por usuario (`Seguridad:PeticionesPorMinuto`) y otro para subir archivos (`Seguridad:ArchivosPorMinuto`, política `Limites.Archivos`).
- El login responde **igual** si el correo no existe, la contraseña está errada o la cuenta está bloqueada, y hace el mismo trabajo en los tres casos; así no revela qué correos están registrados.
- Los endpoints piden **permisos**, no roles: `.RequirePermiso(Permisos.X)`; el Super Admin usa `.RequireSuperAdmin()`. El catálogo de permisos está en `Plataforma.Domain/Seguridad/Permisos.cs` y los roles base son DUEÑO (todos) y VENDEDOR (`Permisos.DeVendedor`).
- Contraseñas con `PasswordHasher` de ASP.NET Core Identity (mínimo 8 caracteres con letras y números).
- Cuentas: el Dueño crea usuarios **invitados**; el enlace de invitación (72 h) y el de recuperación (1 h) son de un solo uso y solo se guarda su hash (`tokens_cuenta`, `EmisorTokensCuenta`). Bloquear, restablecer o cambiar la contraseña revoca los tokens de renovación. Ver D-17.
- Correo: `IEnviadorCorreo` (SharedKernel) con MailKit (`EnviadorCorreoSmtp`). Nunca tumba la operación: devuelve `false` si no salió.

### Entradas y respuestas

- Una petición **nunca** recibe lo que decide el servidor (empresa, usuario, precio de venta, totales, estado, permisos): sale del token o de la base de datos. `SeguridadTests.Peticiones_NingunaRecibeUnDatoQuePoneElServidor` revisa todos los cuerpos de la API; si una función nueva rompe la regla, la prueba falla.
- Lo que depende del rol se decide en el handler: costos y márgenes con `VerCostos`; ventas y devoluciones ajenas con `VerTodas` (un vendedor recibe 404).
- **Editar un producto exige su `version`** (la trae la consulta). `ActualizarProductoHandler` bloquea la fila, la compara y responde 409 `producto.cambiado` si el producto cambió. El formulario de la web resuelve ese 409 en `traerCambios` (`formulario-producto.ts`). Todo cambio de `Producto` debe actualizar `ActualizadoEn`: de ahí sale la versión.
- `EncabezadosSeguridad` pone `nosniff`, CSP, `X-Frame-Options` y `no-store` en todas las respuestas. Los de la web están en `frontend/public/_headers`.
- Revisión completa: [informe de seguridad](../seguridad/2026-12-24-revision-seguridad.md).

### Auditoría

`AuditoriaInterceptor` escribe en `auditoria`, en la misma transacción, los cambios de las entidades marcadas con `IAuditable`: quién, cuándo, IP y valores antes y después (sin contraseñas ni tokens). Ver D-12.

Se guarda 5 años (D-40). La API puede agregar registros, pero no cambiarlos ni borrarlos.

---

## 4. Convenciones de código

- **Advertencias = errores** (`TreatWarningsAsErrors`, `AnalysisLevel latest-recommended`). Las carpetas `Migrations` tienen su propio `.editorconfig` para el código generado.
- **Ids** UUIDv7 generados en la aplicación (`Entity`).
- **Enums** como texto `snake_case` en la base de datos (`.ComoTexto()`) y en JSON (`JsonStringEnumConverter` con `SnakeCaseLower`). Las columnas tienen `CHECK` con los valores válidos.
- **Errores**: los handlers devuelven `Result<T>`; un `AppError` se convierte en *ProblemDetails* con `code` (por ejemplo `caja.sin_sesion`). Las reglas de dominio lanzan `DomainException` y el handler la traduce.
- **Una pantalla, una petición**: si una pantalla necesita datos de varios casos de uso, un endpoint de `PantallasEndpoints.cs` los reúne, y cada parte llega solo si el usuario tiene su permiso (si no, `null`). Una acción que cambia varias cosas es **un** endpoint en una transacción, no varias llamadas de la web.
- **Acciones simultáneas**: un handler que cambia el estado de algo bloquea primero la fila y después la lee; si no, dos clics a la vez pasan los dos la validación. Un duplicado real responde 409 (`datos.duplicado`). Pruebas en `SimultaneidadTests`.
- **Listados**: un número fijo de consultas, nunca una por fila; el filtro va por empresa y fecha, con un índice que empiece por `tenant_id`.
- **Fechas**: se guarda UTC (`timestamptz`); "hoy" es el de la zona horaria de la empresa (`FechaEmpresa.Hoy/Local`).
- **Dinero**: `numeric(14,2)`; los textos de los avisos con `Formato.Pesos` ($1.234.567).
- Idioma: el dominio, los mensajes y los comentarios van en español.
- Commits en español, en la rama `dev`; `main` no se reescribe.

---

## 5. Notificaciones y trabajos en segundo plano

```
Caso de uso ──INotificador──► notificaciones + envios_notificacion (misma transacción)
                                        │
ServicioNotificaciones (BackgroundService) ─ cada 20 s ─► DespachadorEnvios ─► FCM / Twilio
                                         └ cada 30 min ─► PlanificadorTareas ─► ITareaProgramada (por empresa)
Twilio ──webhooks firmados──► /api/v1/webhooks/twilio/estado · /entrante
```

- **`INotificador.NotificarAsync(Aviso)`**: decide los destinatarios por el catálogo del evento (Dueño, vendedores, solicitante, responsable), aplica la regla de la empresa y las preferencias del usuario, excluye a quien hizo el cambio y deja en cola un envío push por dispositivo y uno por WhatsApp (solo eventos que lo admiten). Con horario de silencio, el envío se programa para cuando termine.
- **`DespachadorEnvios`**: toma lotes con `FOR UPDATE SKIP LOCKED` (dos instancias nunca envían lo mismo), reintenta a 1, 2, 4 y 8 minutos (máximo 5 intentos) y deja **omitido** lo que no tiene canal configurado, plantilla o cupo.
- **`CupoWhatsApp`**: tope mensual del plan compartido por avisos y recordatorios; bloquea la fila del mes y avisa al 80 % y al 100 %.
- **Tareas programadas** (`ITareaProgramada`, registradas con `AddScoped<ITareaProgramada, X>()`): pagos próximos y vencidos (Calendario), recargos por mora, créditos vencidos y recordatorios de pago al cliente (Cartera), stock bajo (Compras), día sin ganancia y resumen periódico (Finanzas). Corren en el contexto de cada empresa (`ContextoTrabajo`) y deben ser **idempotentes**: un aviso lleva `Clave` y un recordatorio es único por crédito, tipo y día.
- **Mantenimiento** (`ITareaMantenimiento`, una vez al día para toda la plataforma): borra los registros viejos (D-40) y los Excel eliminados hace más de 15 días (D-44). Para otra tabla: una función `app_borrar_…` con el plazo escrito adentro, en una migración del módulo, y una clase que herede de `BorradoPorLotes`. **Antes de borrar avisos**, revisar si alguna tarea usa su `Clave` para no repetirse. Cambiar un plazo es otra migración. Con `Notificaciones:Trabajos:Activo` en `false` tampoco corre.
- **Recordatorios al cliente** (D-16, D-43): respetan la Ley 2300 (`HorarioCobro`, festivos con `FestivosColombia` si el Super Admin no los cargó) y crean una gestión de cobro automática al enviarse. `LimiteContactos` decide si ya no conviene otro contacto; lo usan los recordatorios y las advertencias de las gestiones a mano, así que la regla se cambia en un solo lugar.
- **Autorizaciones del cliente** (D-43): `Cliente` agrega una fila a `autorizaciones_cliente` cada vez que cambia lo autorizado; ningún caso de uso la escribe aparte. El texto está en `TextoAutorizacion`: al cambiarlo, las filas anteriores conservan el que se mostró ese día.
- **Webhooks**: se validan con `FirmaTwilio` (HMAC-SHA1 de la URL pública + parámetros con el Auth Token). El estado se reparte entre los módulos que implementan `IEstadoWhatsApp`; "NO/BAJA/STOP/CANCELAR" llama a `IBajaWhatsApp` (Ventas).

### Importaciones en segundo plano

```
POST /importaciones/{id}/confirmar ─► estado "procesando" (202) ─► AvisoImportaciones
ServicioImportaciones ─ al avisarle o cada 15 s ─► ProcesadorImportaciones ─► GuardarImportacionHandler (fila por fila)
```

- **La cola es la tabla**: todo lo que está en `procesando` falta por guardar. El aviso solo evita esperar la siguiente revisión, así que perderlo no pierde nada.
- **Reinicio o caída**: cada fila se guarda en su transacción y queda marcada; al volver se siguen las que faltan. Una caída momentánea de la base (`EsPasajero`) no marca la fila como fallida: la importación se retoma a los 15 s.
- **De a una por empresa**, aunque haya varias instancias: `ProcesadorImportaciones` toma un bloqueo de PostgreSQL (`pg_try_advisory_lock`) que se suelta solo si el proceso muere.
- **A nombre de quien confirmó**: `ContextoTrabajo` lleva la empresa, el usuario y la IP; `IUsuarioActual` e `IContextoAuditoria` los usan cuando no hay petición. Sirve para cualquier otro trabajo que pida un usuario.

### Eliminar y deshacer importaciones (D-44)

- **Eliminar** marca `eliminada_en` y llama `app_eliminar_productos_de_importacion`: copia en `importacion_productos_eliminados` cada producto sin uso con todo lo suyo y lo borra; con `incluirUsados`, a los ya usados les deja el stock en cero (un `ajuste_manual`) y los inactiva. El filtro de EF Core `QueryFilters.Eliminadas` oculta la importación en todas las consultas; solo los casos de uso del Super Admin lo desactivan.
- **Reactivar** llama `app_restaurar_productos_de_importacion`: inserta las filas copiadas con los mismos ids (`jsonb_populate_record`). Si la referencia ya la usa otro producto, ese no vuelve (`sinRestaurar`). Si alguien activó a mano un producto inactivado, no se le suma el stock.
- **El borrado definitivo** lo hace `BorradoDeImportaciones` en el mantenimiento diario. El plazo está en dos lugares: la función de la base y `ImportacionInventario.DiasParaReactivar` (la fecha que se muestra).
- **Deshacer** llama `app_retirar_productos_de_importacion`, que reserva los productos, vuelve a revisar que nadie los use y los borra con su carga inicial, existencias e historial de precios. Lo que otra persona tiene tomado en ese instante se conserva (`SKIP LOCKED`), así no hay esperas cruzadas. Si una venta llega tarde, la llave foránea la rechaza y responde 409 `datos.ya_no_existe`.
- **Al crear una tabla que guarde productos** (con llave o dentro de un JSON, como el carrito de las solicitudes), agregarla a `app_productos_de_importacion` en una migración: con llave, olvidarla hace fallar el deshacer; en un JSON, dejaría una referencia perdida.
- **Al agregar una columna obligatoria** a `productos`, `existencias`, `movimientos_inventario`, `historial_precios`, `producto_proveedores` o `compatibilidades_producto`: las copias de los últimos 15 días no la traen. En la misma migración, agregarla también al JSON de `importacion_productos_eliminados`. **Una tabla nueva que cuelgue de productos** se agrega a la copia, al borrado y a la restauración.
- Las filas de productos conservados quedan con `procesada = true` en la vista previa: no se validan ni se importan otra vez.

Para agregar un aviso: crear la constante en `EventosNotificacion`, agregarlo al catálogo (`Notificaciones.Domain/Catalogo.cs`, que siembra `eventos_notificacion`) con su migración, y llamar a `INotificador` dentro de la transacción del caso de uso.

---

## 6. Archivos y exportaciones

Excel: `IGeneradorExcel` (SharedKernel, implementado con ClosedXML) arma libros de una o varias `HojaExcel`. Para leer un Excel subido (por ejemplo, el del conteo físico) está `ILectorExcel` (`TablaExcel.Columna("encabezado")` ubica la columna sin importar mayúsculas ni tildes). Para exportar un listado, su consulta tiene `Exportar = true` (página 1 con hasta `Exportacion.MaxFilas` = 50.000 filas) y el handler de exportación arma las filas desde los mismos DTO; las fechas se pasan a la hora de la empresa con `IZonaHorariaEmpresa`.


**Todo archivo subido** pasa por dos revisiones antes de leerse:

1. `NombreArchivoSubido.Problema(nombre, ".xlsx")`: una sola extensión permitida, sin otra peligrosa antes (`archivo.php.xlsx`), sin rutas ni caracteres invisibles.
2. El contenido: `RevisorExcel` (dentro de `ILectorExcel` y `IArchivosExcel`) exige un libro `.xlsx` real, sin macros ni objetos incrustados y de máximo 100 MB descomprimido; el PDF, la firma `%PDF-`.

Un endpoint nuevo que reciba archivos debe usar las dos y `.RequireRateLimiting(Limites.Archivos)`.

`IAlmacenArchivos` guarda los archivos que suben los usuarios (hoy, las facturas PDF). La implementación actual es en disco (`AlmacenArchivosLocal`, carpeta `Almacenamiento:Ruta`) con claves `{tenant}/{carpeta}/{uuid}.ext` y escritura sin sobrescribir. Cambiar a Cloudflare R2 u otro almacenamiento es implementar esa interfaz.

---

## 7. Configuración

Se lee de `appsettings.json`, *user-secrets* (desarrollo) y variables de entorno (producción; `:` se escribe `__`, por ejemplo `Jwt__SigningKey`).

| Clave | Obligatoria | Por defecto | Descripción |
|---|---|---|---|
| `ConnectionStrings:Inventario` | Sí | — | Conexión de la API (usuario `inventario_app`) |
| `ConnectionStrings:InventarioMigraciones` | Para migrar | — | Conexión del administrador; solo la usa `dotnet ef` |
| `Jwt:SigningKey` | Sí | — | Llave HMAC, 32 caracteres o más (**secreto**) |
| `Jwt:Issuer` / `Jwt:Audience` | No | `inventario-api` / `inventario-app` | |
| `Jwt:AccessTokenMinutes` / `Jwt:RefreshTokenDays` | No | 15 / 7 | |
| `SuperAdmin:Email` / `SuperAdmin:Password` / `SuperAdmin:Nombre` | Primera vez | — | Crea el primer Super Admin al arrancar si no hay ninguno |
| `Seguridad:LoginIntentosPorMinuto` | No | 10 | Límite por IP para login, activación y recuperación de contraseña |
| `Seguridad:RenovacionesPorMinuto` | No | 60 | Límite por IP para renovar la sesión |
| `Seguridad:PeticionesPorMinuto` | No | 600 | Límite general por usuario (o por IP sin sesión) |
| `Seguridad:ArchivosPorMinuto` | No | 20 | Archivos que puede subir un usuario por minuto |
| `AllowedHosts` | Producción | `*` | Nombres con los que responde la API |
| `Email:SmtpUser` / `Email:SmtpPassword` | Para correo | — | Cuenta SMTP (Gmail con contraseña de aplicación) (**secretos**) |
| `Email:SmtpHost` / `Email:SmtpPort` | No | `smtp.gmail.com` / 587 | 587 = STARTTLS; 465 = SSL |
| `Email:Remitente` / `Email:NombreRemitente` | No | la cuenta SMTP / `Inventario` | Remitente que ve el destinatario |
| `Web:OrigenesPermitidos` | Producción | `http://localhost:4200` en desarrollo | Lista de orígenes con permiso CORS (la web en otro dominio) |
| `Web:UrlBase` | Producción | `http://localhost:4200` | Aplicación web: los enlaces de invitación y recuperación llevan a `/activar-cuenta` y `/restablecer-contrasena` |
| `Almacenamiento:Ruta` | Producción | `<ContentRoot>/almacen` | Carpeta de archivos subidos (volumen persistente) |
| `Proxy:ConfiarEncabezados` | Detrás de proxy | `false` | Usa `X-Forwarded-For/Proto` para la IP real; activarlo **solo** si hay un proxy delante |
| `Notificaciones:Trabajos:Activo` | No | `true` | Enciende el despachador y las tareas programadas |
| `Notificaciones:Trabajos:SegundosDespacho` / `MinutosTareas` | No | 20 / 30 | |
| `Importacion:SegundosRevision` / `EmpresasALaVez` | No | 15 / 2 | Cada cuánto se buscan importaciones a medias y cuántas empresas se atienden a la vez |
| `Firebase:CuentaServicioRuta` o `Firebase:CuentaServicioJson` | Para push | — | Cuenta de servicio de Firebase (**secreto**) |
| `Firebase:Web:ApiKey`, `AuthDomain`, `ProjectId`, `MessagingSenderId`, `AppId`, `VapidKey` | Para push en el navegador | — | App web de Firebase y clave Web Push (públicas). Las entrega `GET /api/v1/notificaciones/push/configuracion`, con `activo` solo si están completas y hay cuenta de servicio |
| `Twilio:AccountSid` / `Twilio:AuthToken` / `Twilio:NumeroWhatsapp` | Para WhatsApp | — | **Secretos**; el número con `whatsapp:+57…` o `+57…` |
| `Twilio:Plantillas:<EVENTO>` | Para WhatsApp | — | Content SID aprobado por evento: `PAGO_PROXIMO`, `PAGO_VENCIDO`, `DIA_SIN_GANANCIA`, `RESUMEN_PERIODICO`, `RECORDATORIO_PAGO_CLIENTE` |
| `Twilio:UrlPublica` | Para webhooks | — | `https://api.ejemplo.com`; Twilio informa el estado ahí y con ella se valida la firma |

---

## 8. Base de datos y migraciones

- Cada módulo tiene su `ModuleDbContext` y su tabla de historial `__ef_migraciones_<modulo>`.
- **`Inventario.Api migrar`** (`Api/Persistencia/Migrador.cs`) aplica las que falten de todos los módulos y termina. Es el mismo camino en `iniciar.ps1`, en `infra/desplegar.sh` y en las pruebas.
- Orden de aplicación: Plataforma → Proveedores → Catálogo → Existencias → Importación → Caja → Ventas → Cartera → Compras → Calendario → Notificaciones.
- Las fábricas de diseño (`Api/Persistencia/DesignTimeFactories.cs`) hacen que `dotnet ef` use `InventarioMigraciones`. **Un módulo nuevo necesita su fábrica y su línea en `Migrador`.**

Crear una migración (desde `backend/`):

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet ef migrations add NombreDelCambio --project src/Modules/Cartera/Inventario.Cartera.Infrastructure --startup-project src/Api --context CarteraDbContext --output-dir Persistence/Migrations
```

Después de generarla, revisar el `.cs` y agregar a mano lo que EF no genera: llave a `tenants`, `ENABLE ROW LEVEL SECURITY` + política `p_tenant`, llaves hacia tablas de otros módulos y `REVOKE`. Luego:

1. Aplicarla en la base de desarrollo (`dotnet run --project src/Api --no-launch-profile -- migrar`). Una migración ya publicada no se edita ni se une con otra: cada base recuerda cuáles tiene.
2. Comprobar que no quedan cambios sin migrar: `dotnet ef migrations has-pending-model-changes …`.
3. Actualizar `docs/database/01_schema.sql` (y `02`/`03` si aplica), el diagrama del módulo y el modelo de datos, y validar con `infra/scripts/validar-esquema.ps1`.

---

### Listas y consultas con totales

- Toda lista que crece con el negocio va por páginas (`Paginacion.Normalizar`, máximo 100). El orden termina en un dato único, para que ninguna fila se repita ni se pierda entre páginas.
- **Medir con volumen, y también sin estadísticas** (recién importado o restaurado). Unir en una sola consulta los totales de varias tablas puede pasar de milisegundos a más de 30 segundos cuando PostgreSQL no sabe cuántas filas hay. Es más seguro buscar por índice para cada fila, como en `ProductosSinMovimientoHandler`.

### Búsqueda rápida de productos

`GET /productos/buscar` usa la tabla `busqueda_productos`: una fila por producto con todo lo que se puede buscar, en mayúsculas, sin tildes y sin palabras repetidas (migración `BusquedaConIndice` del Catálogo).

- **Los disparadores mantienen el texto** cuando cambian el producto, sus vehículos, las referencias de sus proveedores, su marca o su categoría. El código no escribe esa tabla ni tiene permiso para hacerlo.
- **Para buscar por un dato nuevo** se cambian dos cosas en una migración: el texto que arma `app_actualizar_busqueda_productos` y las columnas que vigila su disparador. Después se recalculan los productos existentes:

  ```sql
  SELECT app_actualizar_busqueda_productos(ARRAY(SELECT id FROM productos));
  ```
- **Primero lo exacto.** `app_buscar_productos` busca los productos que contienen todas las palabras. Solo si no llenan la lista la completa con los parecidos (errores de tipeo).
- **Cambiar el nombre de una marca o de una categoría** recalcula todos sus productos en la misma transacción: con miles de productos ese guardado tarda un poco más.

## 9. Cómo agregar una funcionalidad

1. **Dominio**: la entidad y sus reglas en `<Módulo>.Domain` (métodos que validan y lanzan `DomainException`).
2. **Aplicación**: un handler (`XHandler.HandleAsync`) que devuelve `Result<T>`; registrarlo en el `DependencyInjection.cs` del módulo. Si toca varios módulos o avisa, usar `IUnidadDeTrabajo.EjecutarAsync`.
3. **Persistencia**: `DbSet` en la interfaz y el contexto, `IEntityTypeConfiguration` y migración (sección 8).
4. **Endpoint**: en `Api/Endpoints/<Módulo>Endpoints.cs` con `.RequirePermiso(...)` y `.WithSummary(...)`. Antes de crear otro, ver si el dato cabe en el de la pantalla (`PantallasEndpoints.cs`).
5. **Pruebas**: una prueba de integración en `tests/` que cubra la regla y el aislamiento entre empresas cuando aplique.
6. **Documentación**: requisito o decisión en el SRS, README (tabla de endpoints), `Inventario.Api.http` y diagramas si cambió el modelo.

---

## 10. Pruebas

- `ApiFixture` (compartido por todo el ensamblado) levanta PostgreSQL 18 con Testcontainers, aplica todas las migraciones como administrador, le da contraseña a `inventario_app` y arranca la API con `WebApplicationFactory`.
- Los trabajos en segundo plano están apagados en pruebas; se ejecutan a mano con `DespachadorEnvios` y `PlanificadorTareas.EjecutarEmpresaAsync(tenantId, hoy, ct, ahora)` (con fecha y hora fijas).
- `EnviadoresFalsos` reemplaza Firebase y Twilio y `CorreosFalsos` el correo: guardan lo "enviado"; un destino que empieza por `falla` simula un error.
- Cada prueba crea su propia empresa (`fixture.CrearEmpresaAsync`), así corren en paralelo sin chocar.
- **En GitHub** (`.github/workflows/pruebas.yml`) corren solas con cada subida a `dev` o `main` que cambie código: las pruebas de la API, la compilación de la web y un ensayo del despliegue (instalar, actualizar, copiar y restaurar). El resultado se ve en la pestaña *Actions*. Si falla, no se despliega.

---

## 11. Web (frontend)

```
frontend/src/
├── environments/        # apiUrl de desarrollo (vacío: mismo origen con el proxy) y de producción
└── app/
    ├── core/            # api() y mensajes de error, modelos (tipos de la API), Sesion, interceptor, guardas, paginador en español
    ├── layout/          # Estructura (barra, menú lateral según permisos) y la lista del menú (menu.ts)
    └── paginas/         # Una carpeta por pantalla; cada una se carga solo cuando se abre
```

- Angular 22 sin zone.js: el estado de las pantallas va en **señales**; las consultas con `consulta()` de `core/consulta.ts` (se recargan solas al cambiar un filtro). No usar `rxResource` directamente: leer su valor después de un error lanza una excepción y deja la pantalla en blanco. Los filtros de los listados van con `core/filtros.ts`.
- **Sesión** (`core/sesion.ts`): token de acceso en memoria, el de renovación en `localStorage`; `provideAppInitializer` retoma la sesión al abrir (reintenta si la API no responde). El **interceptor** agrega el token y renueva una sola vez ante un 401. El token de renovación rota en cada uso y lo comparten las pestañas: las renovaciones se hacen de a una con `navigator.locks` y se lee el token dentro del turno (si dos pestañas usaran el mismo, la API lo tomaría por robado y cerraría todas las sesiones). Solo un 400, 401 o 403 borran la sesión; un 429 o una caída no.
- **Permisos**: `sesion.tiene('productos.ver')` decide qué se muestra y `conPermiso(...)` protege la ruta; la API siempre vuelve a validar.
- **Errores**: `mensajeError(e)` muestra el `title` del ProblemDetails de la API; `codigoError(e)` da el código (`caja.sin_sesion`…).
- **Estilo**: Angular Material 3 (tema en `styles.scss`), formularios `outline`, íconos Material Symbols, español es-CO y pesos con `currency: 'COP' : 'symbol-narrow' : '1.0-0'`.
- **Push en el navegador** (`core/push.ts`, `PushNavegador`): pide la configuración a la API, registra el service worker propio `public/sw-avisos.js` y obtiene el token con el SDK de Firebase (cargado con `import()` solo al usarlo); lo registra con `POST /notificaciones/dispositivos` (plataforma `web`). En `localStorage` (`inventario.push`) guarda el usuario y el token: al entrar se vuelve a registrar (el token puede cambiar), al cerrar sesión se da de baja pero se recuerda el usuario, y si entra otro usuario se borra el token del anterior. El service worker no usa Firebase: muestra el mensaje Web Push (o, con la aplicación al frente, solo avisa a la campanita con `postMessage`) y al pulsarlo pide a la pestaña abierta navegar sin recargar. Su tabla de rutas repite `rutaNotificacion()` de `layout/campanita.ts`: si cambia una, cambiar la otra.
- Agregar una pantalla: componente en `paginas/`, ruta perezosa en `app.routes.ts` con su guarda y la opción en `layout/menu.ts` con su permiso.

## 12. Documentación del repositorio

| Archivo | Contenido |
|---|---|
| `docs/01-SRS-especificacion-requisitos.md` | Requisitos (RF, RN, RNF), decisiones D-xx y pendientes P-xx |
| `docs/02-arquitectura-y-src.md` | Stack, hosting, vista de arquitectura y hoja de ruta |
| `docs/03-modelo-de-datos.md` y `docs/database/` | Tablas por módulo, SQL de referencia y diagramas (`.mmd` → `.png`/`.svg`) |
| `docs/04-vigilancia-tecnologica.md` | Versiones y licencias evaluadas (por ejemplo, por qué Angular Material y no PrimeNG) |
| `docs/manuales/` | Estos manuales |
| `backend/src/Api/Inventario.Api.http` | Ejemplos ejecutables de cada endpoint |
