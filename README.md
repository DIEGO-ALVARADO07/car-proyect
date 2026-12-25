# Plataforma SaaS de Inventario, Ventas, Cartera y Caja

Aplicación multiempresa (multitenant) para controlar inventario, ventas de contado y a crédito, cartera, caja, proveedores, pedidos, calendario de pagos y notificaciones. Primer cliente: almacén de repuestos de carro (Colombia).

> Nombre comercial pendiente. Estado: Fase 0 (base técnica) completa; **Fase 1 — MVP operativo** en construcción (listos: Proveedores; Catálogo con marcas por proveedor, atributos por industria, compatibilidades y búsqueda; Inventario con kardex, existencias por sucursal y ajustes; Importación desde Excel con vista previa y bandeja de pendientes; Caja por vendedor con arqueo; Ventas de contado y a crédito con clientes, anulación y facturación manual; Cartera con aprobación del primer crédito, plan de cuotas con intereses y tope de usura, abonos y gestiones de cobro; Compras con faltantes, órdenes de compra y recepción de mercancía con revisión del precio; Gastos y Calendario de pagos con obligaciones recurrentes y pago que registra el gasto; Auditoría con bitácora en la misma transacción de cada cambio; panel de Finanzas con flujo de caja en Excel; lectura de la factura PDF digital del proveedor; Notificaciones en la campanita, push y WhatsApp con reglas, preferencias, horario de silencio y tope del plan; recordatorios de pago al cliente por WhatsApp con la Ley 2300 y festivos, y webhooks de Twilio; gestión de usuarios con invitación y recuperación de contraseña por correo. Sucursales y suspensión de empresas; exportaciones a Excel de cada listado; recargos por mora con condonación, agenda de cobro y comprobante del abono; conteo físico de inventario; devoluciones parciales o totales; reporte de inventario quieto. Web: entrar, recuperar la contraseña, panel, productos e inventario, caja, ventas, clientes, cartera, compras, proveedores, usuarios, ajustes, campanita, gastos, calendario de pagos, importación desde Excel, avisos, auditoría y las pantallas del Super Admin. Siguen: las demás pantallas de la web, el texto de las plantillas de WhatsApp, y el OCR y el ajuste por proveedor de la factura PDF).

## Estructura del repositorio

```
car-proyect/
├── backend/     API .NET 10 (monolito modular) — Inventario.slnx
├── frontend/    Web Angular 22 + Angular Material (Android con Capacitor, más adelante)
├── infra/       docker-compose de desarrollo, Dockerfile de la API y scripts
└── docs/        Requisitos, arquitectura, modelo de datos, vigilancia tecnológica y manuales
```

La documentación completa está en [docs/README.md](docs/README.md).

## Manuales

| Manual | Para quién |
|---|---|
| [Instalación y ejecución](docs/manuales/01-instalacion-y-ejecucion.md) | Desarrolladores: dejar el proyecto corriendo en un computador, migraciones, pruebas y problemas frecuentes |
| [Manual técnico](docs/manuales/02-manual-tecnico.md) | Desarrolladores: arquitectura, módulos, seguridad por empresa, notificaciones, configuración y cómo ampliar el sistema |
| [Manual del administrador](docs/manuales/03-manual-administrador.md) | Super Admin y Dueño: empresas, datos legales (usura, UVT, festivos), roles, reglas y auditoría |
| [Manual de usuario](docs/manuales/04-manual-usuario.md) | Vendedores y Dueño: caja, ventas, cartera, inventario, compras, calendario, finanzas y notificaciones |
| [Despliegue](docs/manuales/05-despliegue.md) | Quien instala en producción: imagen Docker, variables de entorno, HTTPS, Twilio, actualizaciones y copias de seguridad |
| [Informe de seguridad](docs/seguridad/2026-12-24-revision-seguridad.md) | Revisión de diciembre de 2026: qué se probó, qué se corrigió y qué queda pendiente |

## Requisitos para desarrollar

| Herramienta | Versión | Para qué |
|---|---|---|
| .NET SDK | 10 (LTS) | API |
| Docker Desktop | reciente | PostgreSQL local |
| Node.js | 24 LTS | Frontend |
| Git | reciente | Control de versiones |

## Backend

Primera vez (con PostgreSQL de desarrollo encendido, ver abajo):

```powershell
cd backend
dotnet tool restore
# Secretos locales (nunca en el repositorio). Dos conexiones con los valores de infra/.env:
#  - InventarioMigraciones: administrador (dueño de las tablas), solo para "dotnet ef".
#  - Inventario: inventario_app, sin privilegios y sujeto a Row Level Security; la usa la API.
dotnet user-secrets set "ConnectionStrings:InventarioMigraciones" "Host=localhost;Port=5432;Database=inventario;Username=inventario_admin;Password=<POSTGRES_PASSWORD>" --project src/Api
dotnet user-secrets set "ConnectionStrings:Inventario" "Host=localhost;Port=5432;Database=inventario;Username=inventario_app;Password=<APP_DB_PASSWORD>" --project src/Api
dotnet user-secrets set "Jwt:SigningKey" "<texto aleatorio de 48+ caracteres>" --project src/Api
# Super Admin que se crea al arrancar si todavía no existe ninguno:
dotnet user-secrets set "SuperAdmin:Email" "superadmin@inventario.test" --project src/Api
dotnet user-secrets set "SuperAdmin:Password" "<contraseña con letras y números, 8+>" --project src/Api
# Opcional: carpeta de los archivos que suben los usuarios (facturas PDF). Por defecto src/Api/almacen (ignorada por Git).
# En producción, Almacenamiento__Ruta debe ser un volumen persistente con copia de seguridad.
# Opcional: notificaciones fuera de la app. Sin estas credenciales los envíos quedan "omitidos" y la campanita sigue funcionando.
#   Push (Firebase): ruta del JSON de la cuenta de servicio y, para el navegador, la app web y su clave Web Push.
#     dotnet user-secrets set "Firebase:CuentaServicioRuta" "C:/ruta/cuenta-servicio.json" --project src/Api
#     dotnet user-secrets set "Firebase:Web:ApiKey" "AIza..." --project src/Api   (y AuthDomain, ProjectId, MessagingSenderId, AppId, VapidKey)
#   WhatsApp (Twilio): cuenta, número remitente y el Content SID aprobado de cada evento.
#     dotnet user-secrets set "Twilio:AccountSid" "AC..." --project src/Api
#     dotnet user-secrets set "Twilio:AuthToken" "<token>" --project src/Api
#     dotnet user-secrets set "Twilio:NumeroWhatsapp" "+57..." --project src/Api
#     dotnet user-secrets set "Twilio:Plantillas:PAGO_PROXIMO" "HX..." --project src/Api
#     dotnet user-secrets set "Twilio:Plantillas:RECORDATORIO_PAGO_CLIENTE" "HX..." --project src/Api
#   URL pública de la API: Twilio informa ahí el estado de cada mensaje y se valida la firma de sus webhooks.
#     dotnet user-secrets set "Twilio:UrlPublica" "https://api.ejemplo.com" --project src/Api
# Opcional: correo del sistema (invitaciones y recuperación de contraseña) con Gmail: verificación en dos pasos y
# contraseña de aplicación. Sin esto, crear un usuario devuelve el enlace de invitación para entregarlo a mano.
#     dotnet user-secrets set "Email:SmtpUser" "no-responder@gmail.com" --project src/Api
#     dotnet user-secrets set "Email:SmtpPassword" "<contraseña de aplicación de 16 caracteres>" --project src/Api
#   Dirección de la aplicación web (los enlaces de los correos llevan ahí). Por defecto http://localhost:4200.
#     dotnet user-secrets set "Web:UrlBase" "http://localhost:4200" --project src/Api
#   Orígenes que pueden llamar a la API desde el navegador (CORS). En desarrollo, http://localhost:4200 por defecto.
#     dotnet user-secrets set "Web:OrigenesPermitidos:0" "http://localhost:4200" --project src/Api
$env:ASPNETCORE_ENVIRONMENT = "Development"
# Cada módulo tiene sus propias migraciones. Plataforma va primero (crea tenants y las funciones de RLS).
dotnet ef database update --project src/Modules/Plataforma/Inventario.Plataforma.Infrastructure --startup-project src/Api --context PlataformaDbContext
dotnet ef database update --project src/Modules/Proveedores/Inventario.Proveedores.Infrastructure --startup-project src/Api --context ProveedoresDbContext
dotnet ef database update --project src/Modules/Catalogo/Inventario.Catalogo.Infrastructure --startup-project src/Api --context CatalogoDbContext
dotnet ef database update --project src/Modules/Existencias/Inventario.Existencias.Infrastructure --startup-project src/Api --context ExistenciasDbContext
dotnet ef database update --project src/Modules/Importacion/Inventario.Importacion.Infrastructure --startup-project src/Api --context ImportacionDbContext
dotnet ef database update --project src/Modules/Caja/Inventario.Caja.Infrastructure --startup-project src/Api --context CajaDbContext
dotnet ef database update --project src/Modules/Ventas/Inventario.Ventas.Infrastructure --startup-project src/Api --context VentasDbContext
dotnet ef database update --project src/Modules/Cartera/Inventario.Cartera.Infrastructure --startup-project src/Api --context CarteraDbContext
dotnet ef database update --project src/Modules/Compras/Inventario.Compras.Infrastructure --startup-project src/Api --context ComprasDbContext
dotnet ef database update --project src/Modules/Calendario/Inventario.Calendario.Infrastructure --startup-project src/Api --context CalendarioDbContext
dotnet ef database update --project src/Modules/Notificaciones/Inventario.Notificaciones.Infrastructure --startup-project src/Api --context NotificacionesDbContext
```

Ejecutar:

```powershell
dotnet run --project src/Api --launch-profile http
```

La API queda en `http://localhost:5089`. Salud (API + base de datos): `GET /salud`. OpenAPI (desarrollo): `GET /openapi/v1.json`.

| Endpoint | Quién | Para qué |
|---|---|---|
| `POST /api/v1/auth/login` | Cualquiera (máx. 10/min por IP) | Iniciar sesión; bloqueo de 15 min tras 5 intentos fallidos |
| `POST /api/v1/auth/refresh` | Cualquiera | Renovar la sesión (el token se rota; reusarlo cierra todas las sesiones) |
| `POST /api/v1/auth/logout` | Cualquiera | Cerrar sesión |
| `POST /api/v1/auth/activar` | Cualquiera (con el enlace) | El usuario invitado crea su contraseña (enlace de 72 h, un solo uso) y queda con la sesión iniciada |
| `POST /api/v1/auth/recuperar` · `/restablecer` | Cualquiera | Olvidé mi contraseña: enlace de 1 hora por correo (responde igual exista o no el correo); restablecer cierra todas las sesiones |
| `POST /api/v1/auth/cambiar-password` | Usuario con sesión | Cambiar la contraseña con la actual; cierra sus sesiones |
| `GET /api/v1/auth/yo` | Usuario con sesión | Datos, roles y permisos de la sesión |
| `POST /api/v1/admin/empresas` | Super Admin | Crear empresa + sucursal principal + Dueño |
| `GET /api/v1/admin/empresas?buscar=&estado=` | Super Admin | Empresas con plan, estado, usuarios y sucursales activas frente al tope del plan |
| `POST /api/v1/admin/empresas/{id}/suspender` · `/reactivar` | Super Admin | Suspendida: nadie de la empresa entra y se cierran sus sesiones; los datos se conservan |
| `GET /api/v1/sucursales` | Usuario con sesión | Sucursales de **su** empresa |
| `POST` · `PUT /api/v1/sucursales[/{id}]` · `POST /{id}/inactivar` · `/activar` | Permiso `sucursales.gestionar` | Crear y editar sucursales (tope de activas según el plan); la principal no se inactiva |
| `GET /api/v1/proveedores?buscar=&activo=&pagina=&tamano=` | Permiso `proveedores.gestionar` | Buscar por nombre o código/alias, paginado |
| `GET /api/v1/proveedores/{id}` | Permiso `proveedores.gestionar` | Detalle de un proveedor |
| `POST /api/v1/proveedores` | Permiso `proveedores.gestionar` | Crear proveedor (código/alias opcional, único por empresa) |
| `PUT /api/v1/proveedores/{id}` | Permiso `proveedores.gestionar` | Editar proveedor |
| `POST /api/v1/proveedores/{id}/inactivar` · `/activar` | Permiso `proveedores.gestionar` | Inactivar o reactivar (no se borra) |
| `GET /api/v1/categorias` · `GET /api/v1/marcas` | Permiso `productos.ver` | Categorías (con subcategorías) y marcas |
| `POST`/`PUT /api/v1/categorias`, `/api/v1/marcas` | Permiso `productos.gestionar` | Crear, renombrar, mover o inactivar; nombres únicos sin importar mayúsculas |
| `GET /api/v1/productos?buscar=&categoriaId=&marcaId=&estado=&pagina=&tamano=` | Permiso `productos.ver` | Buscar productos; costo y margen solo con `productos.ver_costos` |
| `GET /api/v1/productos/buscar?q=&limite=` | Permiso `productos.ver` | Búsqueda rápida para vender y autocompletar: tolera errores de tipeo y tildes, busca en referencia, nombre, marca, categoría, vehículos, referencias de proveedor y atributos; un año coincide con el rango de los vehículos ("pastillas spark 2015") |
| `GET /api/v1/productos/{id}` | Permiso `productos.ver` | Detalle del producto |
| `GET /api/v1/catalogo/plantilla` | Permiso `productos.ver` | Atributos extra de la plantilla de industria de la empresa y si usa compatibilidad vehicular |
| `GET /api/v1/productos/{id}/compatibilidades` | Permiso `productos.ver` | Vehículos compatibles (marca, línea, años desde-hasta, motor) |
| `POST` · `PUT` · `DELETE /api/v1/productos/{id}/compatibilidades[/{compatibilidadId}]` | Permiso `productos.gestionar` | Agregar, corregir o quitar un vehículo compatible (solo plantillas que lo usan; sin repetir vehículo) |
| `POST /api/v1/productos` · `PUT /api/v1/productos/{id}` | Permiso `productos.gestionar` | Crear o editar; si faltan datos queda `pendiente`. `atributos` se valida contra la plantilla de industria (al editar, sin `atributos` se conservan) |
| `POST /api/v1/productos/{id}/inactivar` · `/activar` | Permiso `productos.gestionar` | Inactivar o reactivar (no se borra) |
| `GET /api/v1/productos/{id}/historial-precios` | Permiso `productos.ver_costos` | Cambios de precio y costo (quién, cuándo, antes y después) |
| `GET /api/v1/productos/{id}/existencias` | Permiso `productos.ver` | Stock del producto en cada sucursal y el total (el detalle y la búsqueda de productos ya traen `stock`) |
| `GET /api/v1/productos/{id}/kardex?sucursalId=&desde=&hasta=&tipo=&pagina=&tamano=` | Permiso `productos.ver` | Movimientos del producto, más reciente primero; costo solo con `productos.ver_costos` |
| `POST /api/v1/inventario/conteos` · `/{id}/aprobar` · `/reabrir` · `/cancelar` | Permiso `inventario.ajustar` | Conteo físico por sucursal (todo, categoría, ubicación o selección) asignado a un usuario; aprobar lleva cada diferencia (contado − foto) al kardex |
| `GET /api/v1/inventario/conteos[/{id}]` · `PUT /{id}/cantidades` · `GET` · `POST /{id}/excel` · `POST /{id}/terminar` | Permiso `inventario.contar` | El asignado cuenta a ciegas, en la app o con el Excel, y lo termina |
| `GET /api/v1/inventario/sin-movimiento?dias=&sucursalId=` · `/excel` | Permiso `reportes.ver` | Inventario quieto: productos con stock sin ventas en N días (90 por defecto) o nunca, con el valor inmovilizado |
| `POST /api/v1/inventario/ajustes` | Permiso `inventario.ajustar` | Ajuste manual con motivo: `cantidadFinal` (lo contado) o `diferencia` (+/−); nunca deja stock negativo |
| `GET /api/v1/importaciones/plantilla` | Permiso `inventario.importar` | Plantilla .xlsx con las columnas de la industria (hojas Productos, Instrucciones y Ejemplos) |
| `POST /api/v1/importaciones` (multipart, campo `archivo`) | Permiso `inventario.importar` | Sube el Excel (máx. 10 MB y 20.000 filas; reconoce encabezados propios como Código, Precio o Stock) y deja la **vista previa** sin guardar nada |
| `GET /api/v1/importaciones/{id}` · `/filas?resultado=` | Permiso `inventario.importar` | Resumen (ok, pendientes, duplicadas, error, proveedores que no existen) y filas con sus observaciones |
| `PUT /api/v1/importaciones/{id}/duplicados` | Permiso `inventario.importar` | Acción para duplicadas: `omitir` (por defecto), `actualizar` o `crear_nuevo`; todas o las `filas` indicadas |
| `POST /api/v1/importaciones/{id}/revalidar` · `/confirmar` · `/cancelar` | Permiso `inventario.importar` | Revalidar (tras crear proveedores), guardar (productos + carga inicial en el kardex, fila por fila) o descartar |
| `GET /api/v1/importaciones/{id}/reporte` | Permiso `inventario.importar` | Excel con las filas con problemas y el motivo |
| `GET /api/v1/productos/pendientes/resumen` | Permiso `productos.ver` | Contador de productos pendientes y qué les falta |
| `PATCH /api/v1/productos/lote` | Permiso `productos.gestionar` | Completar uno o varios productos (categoría, marca, proveedor, precio, costo; nombre solo de a uno); los completos pasan a activo |
| `GET /api/v1/productos/{id}/proveedores` | Permiso `productos.ver` | Proveedores del producto, principal primero (costo solo con `productos.ver_costos`) |
| `PUT` · `DELETE /api/v1/productos/{id}/proveedores/{proveedorId}` | Permiso `productos.gestionar` | Agregar, actualizar o quitar un proveedor (referencia, costo, principal); si no tenía la marca, se le agrega |
| `GET /api/v1/productos/{id}/proveedores/sugeridos` | Permiso `productos.gestionar` | Proveedores que manejan la marca del producto y aún no lo surten |
| `GET` · `PUT /api/v1/proveedores/{id}/marcas` | Permiso `proveedores.gestionar` | Marcas que maneja el proveedor (el PUT reemplaza la lista) |
| `GET /api/v1/proveedores/{id}/productos` | Permiso `proveedores.gestionar` | Productos del proveedor agrupados por marca |
| `GET` · `PUT /api/v1/empresa/configuracion` | Usuario con sesión · permiso `empresa.configurar` | Reglas del negocio: `permitirStockNegativo` (por defecto no se vende sin stock) |
| `GET` · `POST /api/v1/usuarios` · `GET` · `PUT /api/v1/usuarios/{id}` | Permiso `usuarios.gestionar` | Usuarios de la empresa; crear (rol DUENO o VENDEDOR, sucursales; queda invitado y recibe el enlace por correo; tope del plan) y editar nombre, teléfono, rol y sucursales |
| `POST /api/v1/usuarios/{id}/bloquear` · `/desbloquear` · `/invitacion` | Permiso `usuarios.gestionar` | Bloquear (cierra sus sesiones) o desbloquear; reenviar la invitación. Siempre queda un Dueño activo |
| `GET /api/v1/roles` | Permiso `usuarios.gestionar` | Roles que se pueden asignar, con sus permisos |
| `PUT /api/v1/usuarios/{id}/descuento-maximo` | Permiso `usuarios.gestionar` | % máximo de descuento del vendedor (el Dueño tiene `ventas.descuento_libre`) |
| `GET /api/v1/admin/uvt` · `PUT /api/v1/admin/uvt/{anio}` | Super Admin | Valor de la UVT por año; marca las ventas de 5 UVT o más como "requiere factura electrónica" |
| `GET /api/v1/productos/excel` · `/api/v1/inventario/valorizado/excel` · `/api/v1/productos/{id}/kardex/excel` · `/api/v1/ventas/excel` · `/api/v1/cartera/creditos/excel` · `/api/v1/gastos/excel` | Mismos permisos de cada listado (valorizado: `productos.ver_costos`) | Excel con los mismos filtros del listado, hasta 50.000 filas; la cartera trae la hoja por edades de mora |
| `GET /api/v1/finanzas/panel?periodo=dia\|semana\|mes&fecha=` (o `desde`, `hasta`) `&sucursalId=` | Permiso `finanzas.ver` | Panel del Dueño: ventas de contado y crédito, costo, margen, gastos, utilidad, abonos y flujo de efectivo; por día, método de pago, vendedor, top 10 de productos y gastos por categoría; comparado con el periodo anterior |
| `GET /api/v1/finanzas/flujo-caja/excel` (mismos filtros) | Permiso `finanzas.ver` | Flujo de caja en Excel: resumen, por día y cada movimiento de dinero |
| `GET /api/v1/auditoria?desde=&hasta=&usuarioId=&entidad=&entidadId=&accion=` | Permiso `auditoria.ver` | Bitácora de la empresa: quién, qué, cuándo, desde qué IP y valores antes y después |
| `GET /api/v1/admin/auditoria?tenantId=` | Super Admin | Bitácora de todas las empresas o de una (soporte) |
| `GET` · `PUT /api/v1/admin/festivos/{año}` | Super Admin | Festivos de Colombia del año: los cargados o, si no hay, los calculados por la Ley Emiliani; cargar o corregir la lista (sin lista guarda los calculados) |
| `GET /api/v1/admin/tasas-usura` · `PUT /api/v1/admin/tasas-usura/{desde}` | Super Admin | Tasa de usura (efectivo anual) por periodo, sin cruzar periodos; tope para los intereses de todas las empresas |
| `POST /api/v1/caja/sesiones` | Permiso `caja.operar` | Abrir caja con el monto inicial (una caja por vendedor y sucursal; una sola sesión abierta) |
| `GET /api/v1/caja/sesiones/actual` · `/{id}` | Permiso `caja.operar` | Sesión con su libro de caja, totales por método y por tipo y el efectivo esperado |
| `GET /api/v1/caja/sesiones?usuarioId=&sucursalId=&estado=&desde=&hasta=` | Permiso `caja.operar` | Historial de sesiones; el vendedor ve las suyas, `caja.supervisar` (Dueño) ve todas |
| `POST /api/v1/caja/sesiones/{id}/movimientos` | Permiso `caja.operar` | `retiro` o `ingreso_otro` con motivo (no se retira más efectivo del que hay) |
| `POST /api/v1/caja/sesiones/{id}/cerrar` | Permiso `caja.operar` | Arqueo: efectivo esperado contra contado; la diferencia exige justificación |
| `POST /api/v1/ventas` | Permiso `ventas.registrar` | Venta de contado (líneas, descuentos, pagos mixtos, cliente opcional) o a crédito (`tipo=credito`, cliente, cuota inicial en `pagos` y `credito`: cuotas, frecuencia, primer vencimiento). Descuenta stock, entra a la caja, toma el consecutivo (V-000001) y crea el crédito en una sola transacción. `202` = solicitud al Dueño (primer crédito del cliente) |
| `GET /api/v1/ventas?desde=&hasta=&vendedorId=&tipo=&clienteId=&estado=&facturacion=&requiereFacturaElectronica=&numero=` | Permiso `ventas.registrar` | Historial; `facturacion=por_facturar` es la bandeja por facturar. El vendedor ve las suyas |
| `GET /api/v1/ventas/{id}` | Permiso `ventas.registrar` | Detalle para facturar a mano (cliente, líneas, descuentos, pagos); costo y margen solo con `productos.ver_costos` |
| `POST /api/v1/ventas/{id}/anular` | Permiso `ventas.anular` | Anula con motivo: devuelve el stock y registra la salida del dinero; el número se conserva |
| `POST /api/v1/ventas/{id}/devoluciones` · `GET` | `ventas.anular` · `ventas.registrar` | Devolución parcial o total, con o sin reingreso al stock; en contado reembolsa por la caja, a crédito baja el saldo |
| `PUT /api/v1/ventas/{id}/facturacion` | Permiso `ventas.facturacion` | N.º de la factura emitida a mano; la venta queda facturada |
| `GET /api/v1/clientes?q=` · `GET` · `POST` · `PUT /api/v1/clientes[/{id}]` | Permiso `ventas.registrar` | Buscar, ver, crear o editar clientes (documento único; autorización de datos, Ley 1581) |
| `PUT /api/v1/clientes/{id}/credito` | Permiso `cartera.gestionar` | Cupo de crédito (0 = sin tope); habilitar o deshabilitar el crédito exige `cartera.aprobar` |
| `GET /api/v1/solicitudes-credito?estado=&clienteId=` · `GET /{id}` | Permiso `ventas.registrar` | Solicitudes del primer crédito; el vendedor ve las suyas, `cartera.aprobar` (Dueño) ve todas |
| `POST /api/v1/solicitudes-credito/{id}/aprobar` · `/rechazar` | Permiso `cartera.aprobar` | Aprobar registra la venta a crédito y habilita al cliente; rechazar exige motivo |
| `POST /api/v1/solicitudes-credito/{id}/cancelar` | Permiso `ventas.registrar` | El vendedor retira su solicitud pendiente |
| `GET /api/v1/cartera/politica` · `PUT` | `cartera.ver` · `cartera.politicas` | Aprobación del primer crédito, bloqueo por mora, interés (ninguno, sobre saldo, fijo), recargos y recordatorios; la tasa no supera la usura vigente |
| `POST /api/v1/cartera/simulacion` | Permiso `ventas.registrar` | Plan de cuotas con capital, interés y tasa efectiva anual antes de vender |
| `GET /api/v1/cartera/creditos?clienteId=&estado=&responsableId=&moraMinima=&moraMaxima=` | Permiso `cartera.ver` | Cartera con saldo, próxima cuota, días de mora y estado; primero los de más mora |
| `GET /api/v1/cartera/creditos/{id}` · `GET /api/v1/cartera/clientes/{id}` | Permiso `cartera.ver` | Crédito con cuotas, abonos y gestiones; ficha del cliente con su saldo total y cupo disponible |
| `POST /api/v1/cartera/creditos/{id}/abonos` | Permiso `cartera.abonar` | Abono (A-000001) a la cuota más antigua; no supera el saldo y entra a la caja abierta |
| `POST /api/v1/cartera/creditos/{id}/gestiones` | Permiso `cartera.abonar` | Gestión de cobro: canal, resultado y promesa de pago |
| `GET /api/v1/cartera/creditos/{id}/cargos` · `POST /{id}/cargos/{cargoId}/condonar` | `cartera.ver` · `cartera.condonar` | Recargos por mora (automáticos, con las condiciones del crédito); condonar uno no pagado con motivo |
| `GET /api/v1/cartera/agenda?responsableId=` | Permiso `cartera.ver` | Agenda de cobro de hoy: promesas para hoy y cuotas vencidas, con contacto y última gestión |
| `GET /api/v1/cartera/abonos/{id}/comprobante` | Permiso `cartera.ver` | Comprobante del abono: texto para copiar o imprimir y enlace para enviarlo por WhatsApp desde el celular |
| `GET /api/v1/cartera/creditos/{id}/recordatorios` | Permiso `cartera.ver` | Recordatorios por WhatsApp al cliente: enviados, entregados, leídos u omitidos con su motivo |
| `POST /api/v1/webhooks/twilio/estado` · `/entrante` | Twilio (firma `X-Twilio-Signature`) | Estado de entrega de cada WhatsApp; "NO" o "BAJA" del cliente quita su autorización |
| `GET /api/v1/compras/faltantes?sucursalId=&proveedorId=&proveedor=&categoriaId=&marcaId=&agrupado=` | Permiso `compras.gestionar` | Productos con stock ≤ mínimo y cantidad sugerida; `proveedor` busca por nombre o alias; `agrupado=true` los agrupa por proveedor |
| `GET /api/v1/compras/faltantes/excel` · `POST` (seleccionados) | Permiso `compras.gestionar` | Excel de faltantes con código y referencia del proveedor |
| `POST /api/v1/compras/ordenes/desde-faltantes` · `POST /api/v1/compras/ordenes` | Permiso `compras.gestionar` | Una orden por proveedor desde los faltantes seleccionados (cantidad sugerida por defecto) o una orden a mano (OC-000001) |
| `GET` · `PUT /api/v1/compras/ordenes[/{id}]` · `POST /{id}/enviada` · `/cancelar` · `GET /{id}/excel` | Permiso `compras.gestionar` | Consultar, editar en borrador, marcar enviada, cancelar y exportar la orden para el proveedor |
| `POST /api/v1/compras/recepciones` · `PUT /{id}` | Permiso `compras.gestionar` | Recepción en revisión (con orden: lo pendiente por defecto); se corrigen cantidades, costos, precio de venta y líneas que no llegaron. Una factura se carga una sola vez |
| `POST /api/v1/compras/recepciones/factura-pdf` (multipart: `archivo`, `proveedorId`, opcionales `sucursalId` y `ordenCompraId`) | Permiso `compras.gestionar` | Carga la factura PDF del proveedor (máx. 10 MB): lee número, fecha, total y líneas, cruza por la referencia del proveedor y deja la recepción en revisión con advertencias de lo que no pudo leer. El mismo PDF o número no se carga dos veces |
| `GET /api/v1/compras/recepciones/{id}/factura-pdf` | Permiso `compras.gestionar` | Descarga el PDF original guardado con la recepción |
| `POST /api/v1/compras/recepciones/{id}/confirmar` · `/descartar` | Permiso `compras.gestionar` | Guardar: suma stock, costo promedio, precio y costo del proveedor, y agenda el pago de la factura en el calendario (días de crédito, 60 por defecto). Descartar no deja efecto |
| `GET /api/v1/gastos/categorias` · `POST` · `PUT /{id}` | `gastos.registrar` · `empresa.configurar` | Categorías de gasto (la primera vez se crean las de uso común); crear o editar las maneja el Dueño |
| `POST /api/v1/gastos` · `GET /api/v1/gastos?desde=&hasta=&categoriaGastoId=&metodoPago=` · `GET /{id}` | Permiso `gastos.registrar` | Registrar un gasto (en efectivo sale de la caja abierta; `desdeCaja=false` para pagos por fuera) y consultarlos con su total; el vendedor ve los suyos |
| `GET /api/v1/calendario?mes=aaaa-mm` (o `desde`, `hasta`) · `GET /api/v1/calendario/proximos?dias=` | Permiso `calendario.ver` | Vencimientos del mes con totales pendiente, vencido y pagado; lo vencido y lo que vence pronto |
| `GET` · `POST` · `PUT /api/v1/calendario/obligaciones[/{id}]` · `POST /{id}/activar` · `/desactivar` | `calendario.ver` · `calendario.gestionar` | Obligaciones únicas o recurrentes (semanal, quincenal, mensual, bimestral, trimestral, anual) |
| `PUT /api/v1/calendario/obligaciones/{id}/ocurrencias/{fecha}` · `POST .../pagar` · `.../omitir` | Permiso `calendario.gestionar` | Ajustar monto o fecha de una sola ocurrencia; pagarla (registra el gasto) u omitirla |
| `GET /api/v1/notificaciones?soloNoLeidas=` · `GET /no-leidas` · `POST /{id}/leida` · `POST /leidas` | Usuario autenticado | Mi campanita: avisos con el registro al que enlazan, contador y marcar como leídas |
| `POST /api/v1/notificaciones/dispositivos` · `/dispositivos/baja` | Usuario autenticado | Registrar el token de Firebase del celular o navegador al iniciar sesión; darlo de baja al salir |
| `GET /api/v1/notificaciones/push/configuracion` | Usuario autenticado | Configuración web de Firebase para el push en el navegador (`activo` = false si el servidor no la tiene) |
| `GET` · `PUT /api/v1/notificaciones/preferencias` | Usuario autenticado | Push y WhatsApp por evento y horario de silencio |
| `GET` · `PUT /api/v1/notificaciones/reglas` · `GET /envios` · `GET /whatsapp/uso` | Permiso `notificaciones.configurar` | Eventos activos, canales y parámetros de la empresa; registro de envíos; WhatsApp del mes contra el tope del plan |

Ejemplos listos en `backend/src/Api/Inventario.Api.http`.

### Web (frontend)

Requiere Node.js 24 LTS y la API corriendo en `http://localhost:5089`.

```powershell
cd frontend
npm install
npm start
```

La web queda en `http://localhost:4200`; `ng serve` reenvía `/api` a la API (`proxy.conf.json`), así que en desarrollo no hace falta CORS. Para producción: `npm run build` (sale en `frontend/dist/frontend/browser`); la dirección de la API va en `src/environments/environment.production.ts`. Ver el [manual de despliegue](docs/manuales/05-despliegue.md).

Hoy tiene: entrar, recuperar y crear la contraseña con el enlace del correo, el marco con el menú según los permisos, el panel de inicio (finanzas), la lista de productos, **Mi caja** (abrir, retiros, libro y cierre con arqueo), **Nueva venta** (contado con varios métodos y cambio, o crédito con plan de cuotas) **Ventas** (historial, detalle, anulación, devolución, número de factura y Excel), **Clientes** (ficha, crédito y cupo), **Cartera** (créditos, abonos con comprobante, gestiones de cobro, recargos, agenda del día y Excel), **Solicitudes de crédito** (aprobar o rechazar), ficha de **producto** (crear, editar, proveedores, ajuste de stock y kardex), **Conteos físicos**, **Inventario quieto**, **Compras** (faltantes, órdenes y recepción con revisión de precios o desde la factura PDF), **Proveedores**, **Usuarios** (invitar, rol, sucursales, quitar el acceso), **Ajustes del negocio** (reglas, sucursales y política de crédito), **Mi cuenta** (contraseña y preferencias de notificaciones), la **campanita**, **Gastos** (con Excel) el **Calendario de pagos** (próximos o por mes, pagar, cambiar o saltar un vencimiento, y los pagos recurrentes del negocio), **Importar Excel** (plantilla, vista previa, repetidas, confirmar y reporte), la bandeja de **Pendientes**, los **avisos de la empresa** (canales, ajustes, consumo de WhatsApp y envíos), la **Auditoría** y, para el Super Admin, **Empresas** (crear, suspender, reactivar), **Datos legales** (usura, UVT, festivos) y la **Auditoría global**. Además: vehículos compatibles e historial de precios en la ficha del producto, categorías y marcas, ficha del proveedor, edición de órdenes en borrador, historial de cajas, recordatorios del crédito, categorías de gasto, flujo de caja en Excel la página de notificaciones y los avisos push en el navegador (se encienden en Mi cuenta; requieren el proyecto de Firebase).

### Pruebas automáticas

Requieren Docker Desktop encendido: cada corrida levanta un PostgreSQL 18 temporal, aplica las migraciones y arranca la API real conectada con el usuario sin privilegios.

```powershell
cd backend
dotnet test --solution Inventario.slnx
```

Cubren el aislamiento entre empresas en sus dos capas (filtro de EF Core y Row Level Security), el login, el bloqueo por intentos fallidos, la renovación de sesión, el módulo Proveedores (código/alias único por empresa, búsqueda, paginación, permisos y aislamiento), el Catálogo (subcategorías, productos pendientes, historial de precios, costos ocultos al vendedor y aislamiento) los proveedores de cada producto (un solo principal, marcas por proveedor, sugerencias y vista por marca), los atributos por plantilla de industria, las compatibilidades vehiculares, la búsqueda tolerante a errores y el inventario (kardex inmutable, existencias por sucursal, ajustes que no dejan stock negativo y movimientos simultáneos sin perder saldo) la importación desde Excel (encabezados propios, vista previa, duplicadas, proveedores por código o nombre, carga inicial, reporte y bandeja de pendientes), la caja (una abierta por vendedor, retiros, arqueo con diferencia justificada) las ventas de contado (stock, caja y consecutivo en una transacción, pagos que suman el total, tope de descuento, stock negativo configurable, anulación, facturación, 5 UVT, visibilidad por vendedor y 10 ventas simultáneas sin repetir número) y la cartera (venta a crédito con solo la cuota inicial en caja, solicitud del primer crédito con aprobación, rechazo, cancelación y vencimiento, abonos a la cuota más antigua, anulación solo sin abonos, mora, cupo, intereses con tope de usura y condiciones congeladas en el crédito) y las compras (faltantes con cantidad sugerida, filtro por alias y Excel, una orden por proveedor, recepción en revisión sin efectos, costo promedio, precio validado, factura sin duplicar y fecha de pago; lectura de la factura PDF con formatos colombiano e internacional, referencias del proveedor y propias, descuentos, PDF escaneado, archivo guardado y referencia recordada para la próxima factura), los gastos (categorías, salida de la caja sin pasar el efectivo disponible) el calendario (recurrencia mensual el mismo día, ajuste de una ocurrencia, pago que crea el gasto sin duplicarse, factura agendada al recibirla) la auditoría (valores antes y después, sin contraseñas ni ruido del login, se deshace con el cambio, aislada por empresa y de solo inserción) y las finanzas (venta a crédito en ventas pero solo lo cobrado en el flujo, anulaciones, gastos de caja y por fuera, desgloses, semana y mes anteriores y Excel del flujo) las sucursales (tope del plan, nombre único, la principal no se inactiva), las empresas (suspender cierra las sesiones y reactivar las devuelve), CORS, la gestión de usuarios (invitación de un solo uso, correo único, tope del plan, siempre un Dueño, bloqueo que cierra sesiones, recuperación y cambio de contraseña, sucursales asignadas) y las notificaciones (a quién le llega cada aviso, sin avisarse a sí mismo, push por dispositivo, evento apagado, preferencias, horario de silencio, avisos programados sin repetir, tope de WhatsApp y reintentos), los festivos (Ley Emiliani y carga del Super Admin) y los recordatorios al cliente (horario y festivos de la Ley 2300, uno por día, mora una vez por semana, omitidos con motivo, gestión automática, webhooks firmados y baja).

Las migraciones de EF Core son la fuente de verdad de la base de datos. Los scripts de `docs/database` son el diseño de referencia completo.

## Base de datos local

```powershell
Copy-Item infra/.env.example infra/.env
docker compose -f infra/docker-compose.yml up -d
```

PostgreSQL queda en `localhost:5432` (usuario, contraseña y base en `infra/.env`).

Para comprobar que los scripts de `docs/database` se ejecutan sin errores en un PostgreSQL limpio:

```powershell
./infra/scripts/validar-esquema.ps1
```

## Secretos
Contraseñas, llaves de Twilio, Firebase y correo **nunca** se suben al repositorio. En desarrollo se usan `infra/.env` (ignorado por Git) y `dotnet user-secrets`; en producción, variables de entorno del servidor.
