# Revisión de seguridad — 24 de diciembre de 2026

Alcance: lo que la API recibe y devuelve, los archivos que se suben, el acceso a PostgreSQL y la preparación del dominio.
Método: lectura de los endpoints y sus DTO, y ataques automáticos contra la API real con una base temporal
([SeguridadTests.cs](../../backend/tests/Inventario.IntegrationTests/SeguridadTests.cs)). **Antes de corregir fallaron 19 casos.**

## 1. Lo que ya estaba bien

| Ataque probado | Resultado |
|---|---|
| Mandar de más `tenantId`, `sucursalId`, `vendedorId`, `total`, `precioUnitario` o `costoUnitario` en una venta | Se ignoran: el precio sale del catálogo, y la empresa y el vendedor, del token |
| Crear un cliente con `creditoHabilitado`, `cupoCredito` o `id` | Se ignoran |
| Que un Dueño cree un `SuperAdmin` | Rechazado |
| Que una petición reciba un dato que pone el servidor (revisión automática de todos los cuerpos de la API) | Ninguna |
| Buscar costos o márgenes en 9 consultas del vendedor (productos, kardex, ventas, cartera, caja…) | No aparecen |
| JSON mal formado | Error 400 sin detalles internos |
| Desde el usuario de la API: crear tablas o roles, quitar RLS, leer archivos del servidor, borrar la auditoría | PostgreSQL lo niega |
| Paquetes de NuGet y npm con vulnerabilidades conocidas | Ninguno |

## 2. Hallazgos y cambios

| # | Gravedad | Hallazgo | Cambio |
|---|---|---|---|
| 1 | **Alta** | PostgreSQL de desarrollo escuchaba en todas las interfaces (`0.0.0.0:5432`): desde la red local se podía intentar entrar con el administrador, que es superusuario | Solo escucha en `127.0.0.1`. En producción no publica ningún puerto y el administrador **solo** entra desde dentro del contenedor |
| 2 | **Alta** | Si alguien configuraba la API con el administrador, arrancaba igual y se perdía el aislamiento entre empresas | La API comprueba su usuario al arrancar y **no arranca** con uno privilegiado |
| 3 | **Alta** | El Excel de los conteos no revisaba nombre, extensión ni tamaño: `archivo.php.xlsm` entraba | La misma revisión en todas las cargas (punto 4) |
| 4 | **Alta** | La importación aceptaba `archivo.php.xlsx`, `archivo.exe.xlsx`, nombres con caracteres invisibles que cambian la extensión que se ve, libros con macros u objetos dentro, y archivos comprimidos que se inflan. Un nombre con carácter nulo daba error 500 | Se revisan el **nombre** y el **contenido** antes de leer: firma, tipo real del libro, piezas permitidas, sin macros ni objetos, y máximo 100 MB descomprimido |
| 5 | Media | La factura PDF no revisaba el nombre (`factura.php`) | Debe terminar en `.pdf`, sin otra extensión peligrosa |
| 6 | Media | `GET /ventas/{id}/devoluciones`: un vendedor veía las devoluciones de ventas ajenas | Solo las de sus ventas; el Dueño, todas |
| 7 | Media | El inicio de sesión delataba qué correos existen: mensaje distinto con la cuenta bloqueada y respuesta más rápida si el correo no existe. "Olvidé mi contraseña" también tardaba distinto | Un solo mensaje y el mismo trabajo en todos los casos; el correo de recuperación sale sin hacer esperar la respuesta |
| 8 | Media | El usuario de la API podía cambiar los permisos de los roles y borrar usuarios y empresas, aunque la aplicación nunca lo hace | Se le quitan esos permisos (migración `PermisosMinimos`) |
| 9 | Media | Solo el inicio de sesión tenía límite de peticiones | Límite general por usuario (o IP sin sesión) y otro más estricto para subir archivos; cuerpo máximo de 11 MB |
| 10 | Baja | Faltaban encabezados de seguridad en la API y la web, y el servidor decía qué programa usa | `nosniff`, `X-Frame-Options`, CSP, `no-store`, HSTS; sin `Server` |

## 3. Comprobación después de corregir

| Prueba | Antes | Después |
|---|---|---|
| Suite completa (33 casos nuevos de seguridad) | 19 fallos | 192 de 192 correctas |
| Conectarse a PostgreSQL por la IP de la red local | Conecta | No conecta |
| Entrar como administrador por la red del montaje de producción, con la contraseña correcta | — | Rechazado; `inventario_app` sí entra |
| Puertos publicados por el montaje de producción | — | Ninguno; la base tampoco sale a internet |
| Llamar a la API por otro nombre que no sea su dominio | Responde | 400 |
| Enviar 12 MB | — | 413 |
| Arrancar la API con un usuario que se salta el aislamiento | Arranca | Se detiene con el motivo |
| Web compilada con su CSP: inicio, productos y Mi cuenta | — | Funciona; un script inyectado queda bloqueado |

El montaje de producción se probó en este equipo, sin el túnel (necesita el dominio). La imagen se armó compilando fuera de Docker, porque compilar dentro reinició Docker Desktop dos veces (probablemente por memoria: el equipo tenía 3,5 GB libres); la construcción completa con `infra/api.Dockerfile` pasó el 2026-12-27 en GitHub, donde se ensaya con cada subida (instalar, actualizar, copiar y restaurar).

## 4. Dominio

Todavía no hay dominio; queda preparado para que **no apunte al servidor**:

- La API se publica con un **túnel de Cloudflare**: el servidor abre la conexión hacia afuera, no tiene puertos abiertos y el DNS nunca muestra su IP.
- `infra/docker-compose.produccion.yml` trae base de datos, API y túnel, sin un solo puerto publicado.
- Los pasos y la lista de comprobación están en el [manual de despliegue](../manuales/05-despliegue.md), sección 3.7.

## 5. Riesgos aceptados o pendientes

- El token de renovación (7 días, de un solo uso) vive en `localStorage`. La CSP impide ejecutar scripts ajenos; pasarlo a una cookie `HttpOnly` es una mejora posible cuando exista el dominio.
- Un usuario bloqueado conserva su token de acceso hasta 15 minutos.
- Un Dueño que invita un correo ya registrado ve "ese correo ya está en uso": es necesario, porque el correo es único en la plataforma.
- El vendedor ve el nombre de los proveedores de un producto (sin costos) y toda la cartera de su empresa: así lo definen sus permisos.
- No se analizan los archivos con antivirus. El Excel no se guarda, y el PDF se guarda con nombre propio y solo se entrega como descarga.
- Segundo factor de autenticación, sobre todo para el Super Admin: no existe todavía.
- El firewall, la copia de seguridad y Cloudflare solo se pueden comprobar cuando haya servidor y dominio.
