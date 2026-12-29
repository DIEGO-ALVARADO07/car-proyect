# Manual del administrador

Para quienes administran el sistema. Hay dos niveles:

- **Super Admin** (de la plataforma): crea y atiende a las empresas clientes y carga los datos legales que valen para todas.
- **Dueño** (de cada empresa): configura su negocio, su gente y sus reglas.

> **Estado (diciembre de 2026):** todavía no hay pantallas; lo que aquí se describe se hace con la API (los ejemplos están en `backend/src/Api/Inventario.Api.http`). Cuando exista la interfaz web, cada operación tendrá su pantalla con el mismo nombre. Lo que todavía no está construido se marca como **Pendiente**.

---

## 1. Cuentas y seguridad

| Regla | Detalle |
|---|---|
| Inicio de sesión | Correo y contraseña (`POST /api/v1/auth/login`). La sesión dura 15 minutos y se renueva sola hasta por 7 días |
| Contraseña errada | Tras 5 intentos seguidos la cuenta se bloquea 15 minutos |
| Demasiados intentos | Más de 10 intentos por minuto desde la misma conexión reciben "demasiadas solicitudes"; esperar un minuto |
| Cerrar sesión | `POST /api/v1/auth/logout`. Si alguien reutiliza un token de renovación robado, el sistema cierra **todas** las sesiones de ese usuario |
| Mis datos | Nombre, empresa, roles y permisos llegan con el inicio de sesión; en la web se ven en **Mi cuenta** |

Recomendaciones: contraseñas de 12 caracteres o más, una cuenta por persona (nunca compartida) y cerrar sesión en equipos compartidos.

---

## 2. Super Admin

### 2.1 El primer Super Admin

No se crea desde la aplicación: al arrancar, la API lo crea con los secretos `SuperAdmin:Email` y `SuperAdmin:Password` si todavía no existe ninguno (ver el [manual de despliegue](05-despliegue.md)). Después de crearlo se pueden borrar esos secretos.

### 2.2 Crear una empresa cliente

En la web, con el Super Admin: menú **Plataforma → Empresas → Empresa nueva**. El formulario trae una contraseña inicial al azar para el Dueño (el dado genera otra); al crear, aparece el acceso (dirección, correo y contraseña) con el botón **Copiar**, para entregarlo por un canal privado. La contraseña no se vuelve a mostrar.


`POST /api/v1/admin/empresas` crea en un solo paso la empresa, su sucursal principal y el usuario **Dueño**.

| Dato | Obligatorio | Notas |
|---|---|---|
| `nombreComercial` | Sí | Aparece en los mensajes al cliente (recordatorios de pago) |
| `nit`, `razonSocial`, `emailContacto`, `telefonoContacto` | No | |
| `planCodigo` | No | `BASICO` (por defecto) o `PRO` |
| `plantillaCodigo` | No | `REPUESTOS_AUTO` (atributos de repuestos y compatibilidad vehicular) o `GENERICO` |
| `nombreSucursal` | No | Por defecto, "Principal" |
| `duenoNombre`, `duenoEmail`, `duenoPassword` | Sí | Entregar la contraseña al Dueño por un canal seguro y pedirle que la cambie al entrar (`POST /api/v1/auth/cambiar-password`) |

Planes actuales:

| Plan | Usuarios | Sucursales | Productos | WhatsApp al mes |
|---|---|---|---|---|
| Básico | 3 | 1 | 3.000 | 60 |
| Pro | 10 | 3 | 20.000 | 300 |

### 2.3 Datos legales que carga el Super Admin

En la web: **Plataforma → Datos legales**, con las pestañas **Tasa de usura** (la vigente se resalta), **UVT** (con el tope de factura electrónica de cada año) y **Festivos** (por año: ver los calculados, **Guardar los calculados**, quitar o agregar uno y **Guardar los cambios**).


Valen para **todas** las empresas. Sin ellos algunas funciones no operan bien, así que se cargan con esta frecuencia:

| Dato | Cuándo | Endpoint | Para qué |
|---|---|---|---|
| **Tasa de usura** | Cada mes, cuando la Superintendencia Financiera la certifica | `PUT /api/v1/admin/tasas-usura/{desde}` con `vigenciaHasta`, `tasaEfectivaAnualPct` y `fuente` | Ningún crédito puede cobrar intereses por encima. Sin una tasa vigente, la política de crédito con intereses no se puede guardar |
| **UVT** | Cada año, en enero (la fija la DIAN) | `PUT /api/v1/admin/uvt/{año}` con `valor` | Marca las ventas de 5 UVT o más que requieren factura electrónica |
| **Festivos** | Cada año (opcional) | `GET` · `PUT /api/v1/admin/festivos/{año}` | Los recordatorios de cobro no salen en festivo. Si no se cargan, el sistema usa los **calculados por la Ley Emiliani**; `PUT` sin lista guarda los calculados y con lista los reemplaza (por ejemplo, si el Gobierno decreta uno nuevo) |

### 2.4 Soporte y vigilancia

En la web: **Plataforma → Auditoría global**, la bitácora de todas las empresas con filtro por empresa, fechas, qué y acción.


| Tarea | Cómo |
|---|---|
| Ver qué pasó en una empresa | `GET /api/v1/admin/auditoria?tenantId=<id>&desde=&hasta=&entidad=&accion=`: quién hizo qué, cuándo, desde qué IP y con qué valores antes y después |
| Tope de WhatsApp | Al 80 % y al 100 % del tope mensual de una empresa, el Super Admin y el Dueño reciben un aviso en la campanita. Al llegar al tope el WhatsApp se detiene hasta el mes siguiente; la campanita y el push siguen |
| Credenciales de Twilio y Firebase | Son del servidor (no de cada empresa): ver el manual de despliegue |

### 2.5 Empresas: ver, suspender y reactivar

En la web: **Plataforma → Empresas**, con búsqueda por nombre o NIT, filtro por estado, el plan y el uso (usuarios y sucursales frente al tope, en rojo si ya llegó) y los botones **Suspender** (pide confirmación) y **Reactivar**.


| Tarea | Cómo |
|---|---|
| Ver las empresas con su plan, estado, usuarios y sucursales activas frente al tope | `GET /api/v1/admin/empresas?buscar=&estado=` (busca por nombre, sin importar tildes ni mayúsculas, o por NIT; estado `activo`, `suspendido` o `cancelado`) |
| **Suspender** (por ejemplo, por falta de pago) | `POST /api/v1/admin/empresas/{id}/suspender`: nadie de la empresa puede entrar, se cierran sus sesiones (quien estaba usando el sistema lo pierde en máximo 15 minutos) y se detienen sus avisos programados. Los datos se conservan |
| **Reactivar** | `POST /api/v1/admin/empresas/{id}/reactivar`: todo vuelve a funcionar |

### 2.6 Excel eliminados por las empresas

En la web: **Plataforma → Excel eliminados**, con filtro por empresa. Muestra el archivo, quién lo eliminó, cuándo y la fecha en que se borra solo (15 días después). **Reactivar** le devuelve a la empresa el archivo y los productos que se borraron con él, con sus cantidades, precios y los cambios que se les habían hecho. Si la empresa ya creó otro producto con la misma referencia (por ejemplo, porque importó el archivo corregido), ese no vuelve y el mensaje dice cuántos fueron.

En la API: `GET /api/v1/admin/importaciones-eliminadas?empresaId=` y `POST /api/v1/admin/importaciones-eliminadas/{id}/reactivar`.

### 2.7 Pendiente para el Super Admin

- Entrar a una empresa en modo soporte con auditoría (RF-PLT-04).
- Ver por empresa usuarios, productos, ventas del mes y consumo de WhatsApp en un solo lugar (RF-PLT-13).
- Cambiar el plan de una empresa.

---

## 3. Dueño (administrador de la empresa)

### 3.1 Roles y permisos

Hay dos roles base. El Dueño tiene todos los permisos; el Vendedor solo los operativos.

| Permiso | Dueño | Vendedor | Qué permite |
|---|:-:|:-:|---|
| `productos.ver` | ✔ | ✔ | Consultar productos, precios y stock |
| `ventas.registrar` | ✔ | ✔ | Vender de contado y a crédito, clientes |
| `caja.operar` | ✔ | ✔ | Abrir y cerrar **su** caja |
| `cartera.ver` · `cartera.abonar` | ✔ | ✔ | Ver créditos, registrar abonos y gestiones de cobro |
| `gastos.registrar` | ✔ | ✔ | Registrar gastos |
| `calendario.ver` | ✔ | ✔ | Ver el calendario de pagos |
| `inventario.contar` | ✔ | ✔ | Conteos de inventario |
| `productos.gestionar` · `productos.ver_costos` | ✔ | | Crear y editar productos y precios; ver costos y márgenes |
| `inventario.importar` · `inventario.ajustar` | ✔ | | Importar Excel; ajustar stock |
| `proveedores.gestionar` · `compras.gestionar` | ✔ | | Proveedores, faltantes, órdenes y recepciones |
| `ventas.anular` · `ventas.facturacion` · `ventas.descuento_libre` | ✔ | | Anular ventas, marcarlas facturadas, descuentos sin tope |
| `cartera.gestionar` · `cartera.aprobar` · `cartera.politicas` · `cartera.condonar` | ✔ | | Cupos, aprobar el primer crédito, política de crédito |
| `caja.supervisar` | ✔ | | Ver y operar las cajas de todos |
| `finanzas.ver` · `reportes.ver` | ✔ | | Panel de finanzas y flujo de caja |
| `calendario.gestionar` | ✔ | | Crear y ajustar obligaciones de pago |
| `usuarios.gestionar` · `sucursales.gestionar` · `empresa.configurar` | ✔ | | Usuarios, sucursales y reglas del negocio |
| `notificaciones.configurar` · `auditoria.ver` | ✔ | | Reglas de avisos y bitácora |

### 3.2 Usuarios

En la web, menú **Usuarios**: la lista con rol, sucursales y estado (y cuándo entró por última vez). **Invitar usuario** pide nombre, correo, teléfono, rol, sucursales (si hay varias; ninguna = todas) y, para vendedores, el descuento máximo. Si el correo no está configurado, aparece el enlace de la invitación con un botón para copiarlo. En los tres puntos de cada usuario: **Editar**, **Reenviar invitación** (solo invitados) y **Quitar el acceso** / **Devolver el acceso**. Las sucursales se manejan en **Ajustes del negocio → Sucursales** (menú de la cuenta, arriba a la derecha).

| Tarea | Cómo (API) |
|---|---|
| Ver los usuarios con su estado, rol y sucursales | `GET /api/v1/usuarios` · `GET /api/v1/usuarios/{id}` |
| Usuarios, roles disponibles con sus permisos y sucursales, en una sola consulta | `GET /api/v1/usuarios/gestion` |
| **Crear un usuario** | `POST /api/v1/usuarios` con nombre, correo, teléfono, `rol` (`DUENO` o `VENDEDOR`), `sucursales` (vacío = todas) y, si se quiere, `descuentoMaximoPct` |
| Editar nombre, teléfono, rol, sucursales y el **% máximo de descuento** | `PUT /api/v1/usuarios/{id}` (sin `descuentoMaximoPct`, el descuento no cambia) |
| **Bloquear** / desbloquear | `POST /api/v1/usuarios/{id}/bloquear` · `/desbloquear` |
| Reenviar la invitación | `POST /api/v1/usuarios/{id}/invitacion` |
| Ver las sucursales | `GET /api/v1/sucursales` |
| Crear, editar, inactivar y reactivar sucursales | `POST` · `PUT /api/v1/sucursales[/{id}]` · `POST /api/v1/sucursales/{id}/inactivar` · `/activar` (permiso `sucursales.gestionar`). El plan limita las sucursales **activas** (Básico 1, Pro 3); el nombre no se repite; la principal no se inactiva |

Cómo funciona:

1. Al crear el usuario queda **invitado** y le llega un correo con un enlace para crear su contraseña. El enlace sirve **una sola vez** y vence en **72 horas**; al usarlo queda con la sesión iniciada.
2. Si el correo no está configurado o no salió, la respuesta trae `enlaceInvitacion`: entréguelo al usuario por un canal privado (por ejemplo, en persona o por WhatsApp directo). Reenviar la invitación genera un enlace nuevo y anula el anterior.
3. **El correo es único en toda la plataforma**: no se puede usar uno que ya tenga otra cuenta, aunque sea de otra empresa.
4. El plan limita los usuarios (Básico: 3, Pro: 10). Cuentan los invitados, activos y bloqueados.
5. **Bloquear** quita el acceso de inmediato para iniciar sesión y renovar la sesión; si estaba usando el sistema, lo pierde en máximo 15 minutos.
6. Nadie puede bloquearse ni cambiarse el rol a sí mismo, y la empresa conserva siempre **al menos un Dueño activo**.
7. Con sucursales asignadas, el usuario solo abre caja en ellas.

Contraseñas olvidadas: el propio usuario las recupera (ver el [manual de usuario](04-manual-usuario.md#2-iniciar-y-cerrar-sesión)). El Dueño no ve ni fija contraseñas de otros.

### 3.3 Reglas del negocio

En la web, menú de la cuenta (arriba a la derecha) → **Ajustes del negocio**, con las pestañas **Reglas** (vender sin stock), **Sucursales** y **Crédito** (la política completa, agrupada en aprobación, intereses, recargo por mora y recordatorios por WhatsApp; muestra el tope de usura vigente y no deja cobrar interés si no hay uno cargado). El cupo de cada cliente se fija en su ficha (**Clientes**) y los recargos se condonan en el detalle del crédito.

| Configuración | Endpoint | Detalle |
|---|---|---|
| Vender sin stock | `PUT /api/v1/empresa/configuracion` (`permitirStockNegativo`) | Si se permite, el stock puede quedar negativo y se ve en el kardex |
| Política de crédito | `PUT /api/v1/cartera/politica` (se consulta con `GET /api/v1/empresa/ajustes`) | Aprobación del primer crédito de cada cliente, bloqueo si está en mora, horas de validez de la solicitud, tipo y tasa de interés (nunca por encima de la usura), recargo por mora, días de gracia y **recordatorios por WhatsApp** (activar, días antes, el día del vencimiento, cada cuántos días en mora) |
| Cupo de un cliente | `PUT /api/v1/clientes/{id}/credito` | Cupo (0 = sin tope) y si tiene el crédito habilitado |
| Condonar un recargo por mora | `POST /api/v1/cartera/creditos/{id}/cargos/{cargoId}/condonar` con `motivo` (permiso `cartera.condonar`) | Solo si el recargo no se ha pagado; baja de la cuota y del saldo y queda en la auditoría. Los recargos los aplica el sistema cada día según la política **con la que se creó el crédito** |
| Categorías de gasto | `GET` · `POST` · `PUT /api/v1/gastos/categorias` | Vienen unas por defecto (arriendo, servicios, transporte…) |

### 3.4 Notificaciones de la empresa

En la web, **Ajustes del negocio → Avisos**: arriba, el consumo de WhatsApp del mes contra el tope del plan; abajo, cada aviso con a quién le llega, si está activo, si sale por push y por WhatsApp (solo donde se admite) y su ajuste (agrupar el stock bajo cada X horas, el margen mínimo del día sin ganancia y la frecuencia del resumen). **Guardar** envía solo lo que cambió. La pestaña **Envíos** muestra cada push y WhatsApp con su estado, intentos, error y costo.

| Tarea | Endpoint |
|---|---|
| Ver y cambiar qué eventos avisan y por qué canal | `GET` · `PUT /api/v1/notificaciones/reglas` |
| Parámetros | Stock bajo: `horas_agrupacion` (1–168). Día sin ganancia: `umbral_margen_pct` (0–100). Resumen: `frecuencia` (`semanal`, `mensual` o `ambas`) |
| Ver los envíos (push y WhatsApp) con su estado, error y costo | `GET /api/v1/notificaciones/envios?estado=&canal=` |
| Consumo de WhatsApp del mes contra el tope del plan | Viene con las reglas (`GET /api/v1/notificaciones/reglas`, en `whatsapp`) |

El WhatsApp solo está disponible para pagos del negocio (próximo y vencido), día sin ganancia, resumen periódico y recordatorios al cliente, porque cuestan y necesitan plantilla aprobada por Meta.

### 3.5 Recordatorios de pago a los clientes (Ley 2300)

Si se activan en la política de crédito, el sistema le escribe por WhatsApp al cliente que lo autorizó. Lo que conviene saber:

- Los mensajes son **informativos**: negocio, valor y fecha de la cuota y saldo; nunca links de pago. Terminan con "Responde BAJA si no quieres recibir más recordatorios".
- Solo salen de **lunes a viernes de 7 a. m. a 7 p. m. y sábados de 8 a. m. a 3 p. m.**, nunca domingos ni festivos.
- En mora sale como máximo **uno cada 7 días**, y no sale si ya hubo un contacto en la semana por cualquier canal.
- A una persona le llega máximo **un mensaje al día**, aunque tenga varios créditos, y ninguno si esa semana ya la contactaron por llamada o correo. El aviso de antes del vencimiento o del día que no pudo salir queda omitido.
- Si el cliente responde NO o BAJA, se le quita la autorización de WhatsApp.
- Cada recordatorio enviado queda como **gestión de cobro automática** en el crédito. El que no sale queda omitido con su motivo; se ven en el detalle del crédito.
- Cuentan para el tope de WhatsApp del plan.

Al registrar una gestión de cobro a mano, el sistema **advierte** (no bloquea) si es fuera del horario legal, si ya se contactó al cliente ese día o esa semana (por cualquier canal y cualquiera de sus créditos) o si no autorizó ese canal: WhatsApp, llamada o correo.

### 3.6 Bitácora de auditoría

La bitácora se guarda **5 años**; después se borra sola. Los avisos de la campanita y la lista de envíos se guardan **6 meses**. Si necesita algo por más tiempo, guárdelo aparte antes.

En la web, menú **Administración → Auditoría**: filtros por fechas, usuario, qué (producto, venta, crédito…) y acción. Cada registro dice quién, cuándo y qué hizo; al abrirlo se ven la IP, los campos que cambiaron (antes tachado y después) y un enlace al registro cuando tiene pantalla.

`GET /api/v1/auditoria?desde=&hasta=&usuarioId=&entidad=&entidadId=&accion=` muestra quién cambió qué: productos y precios, ajustes de inventario, anulaciones, clientes, cierres de caja, créditos, política, recepciones, usuarios, roles, sucursales y configuración. No se puede editar ni borrar.

---

## 4. Lista de tareas periódicas

| Frecuencia | Quién | Tarea |
|---|---|---|
| Cada mes | Super Admin | Cargar la tasa de usura del mes |
| Cada mes | Dueño | Revisar el consumo de WhatsApp y los envíos fallidos |
| Cada año (enero) | Super Admin | Cargar la UVT; revisar los festivos del año |
| Cada día | Dueño / vendedores | Abrir y cerrar caja con arqueo; revisar la campanita |
| Cada semana | Dueño | Revisar faltantes, cartera vencida y el calendario de pagos |
