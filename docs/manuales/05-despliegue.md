# Manual de despliegue (producción)

Cómo instalar la API en un servidor y mantenerla. Para el entorno de desarrollo, ver el [manual de instalación](01-instalacion-y-ejecucion.md).

---

## 1. Antes de salir a producción

El backend está listo para desplegarse, pero estas piezas faltan para atender clientes reales:

| Pendiente | Por qué importa |
|---|---|
| **Pantallas de la web** | La web cubre todas las tareas del Dueño, el vendedor y el Super Admin. Los avisos push (celular y navegador) necesitan el proyecto de Firebase: ver la sección 3.11 |
| **Cuenta de correo** de la plataforma (P-07): Gmail *no-responder* con verificación en dos pasos y contraseña de aplicación | Sin ella, las invitaciones devuelven el enlace para entregarlo a mano y no hay recuperación de contraseña por correo |
| Plantillas de WhatsApp aprobadas por Meta (P-06) | Sin ellas los WhatsApp quedan "omitidos" (la campanita y el push funcionan) |
| CI/CD (GitHub Actions) y registro centralizado (logs) | Hoy la imagen se construye a mano y los logs salen por la consola del contenedor |
| Almacenamiento de archivos en la nube (Cloudflare R2) | Hoy las facturas PDF van a un disco/volumen del servidor |

---

## 2. Arquitectura de producción

```
Usuarios ──HTTPS──► Proxy (Caddy / Nginx / balanceador) ──HTTP 8080──► Contenedor API (.NET 10)
                                                                         │      │
Twilio ──webhooks HTTPS──────────────────────────────────────────────────┘      ├──► PostgreSQL 18
                                                                                └──► Volumen /datos (facturas PDF)
API ──► Firebase Cloud Messaging (push) · Twilio (WhatsApp)
```

Opción recomendada (≈ US$15–30 al mes, ver la [arquitectura](../02-arquitectura-y-src.md)):

| Pieza | Opción |
|---|---|
| API | VPS (Hetzner o DigitalOcean, 2 vCPU y 4 GB) con Docker, o un servicio de contenedores (Railway, Render) |
| Base de datos | PostgreSQL 18 administrado con copias automáticas (Neon, Railway, DigitalOcean) o en el mismo VPS |
| HTTPS y dominio | Cloudflare (DNS) + Caddy en el VPS, que obtiene el certificado solo |

Requisitos:

- PostgreSQL **18**. El usuario administrador debe poder **crear roles** (`CREATEROLE`): la primera migración crea `inventario_app`.
- Docker 24 o superior en el servidor (o un servicio que ejecute imágenes de Docker).
- Una máquina con el repositorio y el **.NET SDK 10** para aplicar las migraciones (puede ser el computador del desarrollador o el mismo servidor).
- Dominio para la API, por ejemplo `api.midominio.com`.

---

## 3. Paso a paso

### 3.1 Base de datos

1. Crear la base de datos `inventario` y un usuario administrador, dueño de la base (en un servicio administrado, el que entrega el proveedor).
2. Guardar su cadena de conexión: será `ConnectionStrings__InventarioMigraciones`. Usar `SSL Mode=Require` si el proveedor lo exige:
   `Host=<servidor>;Port=5432;Database=inventario;Username=<admin>;Password=<clave>;SSL Mode=Require`

### 3.2 Migraciones

Desde `backend/` en la máquina con el SDK, con la conexión del administrador en una variable de entorno (no queda guardada en ningún archivo):

```powershell
$env:ConnectionStrings__InventarioMigraciones = "Host=<servidor>;Port=5432;Database=inventario;Username=<admin>;Password=<clave>;SSL Mode=Require"
dotnet tool restore
foreach ($m in "Plataforma","Proveedores","Catalogo","Existencias","Importacion","Caja","Ventas","Cartera","Compras","Calendario","Notificaciones") {
  dotnet ef database update --project "src/Modules/$m/Inventario.$m.Infrastructure" --startup-project src/Api --context "${m}DbContext"
}
Remove-Item Env:ConnectionStrings__InventarioMigraciones
```

En Linux o macOS (bash):

```bash
export ConnectionStrings__InventarioMigraciones="Host=<servidor>;Port=5432;Database=inventario;Username=<admin>;Password=<clave>;SSL Mode=Require"
dotnet tool restore
for m in Plataforma Proveedores Catalogo Existencias Importacion Caja Ventas Cartera Compras Calendario Notificaciones; do
  dotnet ef database update --project "src/Modules/$m/Inventario.$m.Infrastructure" --startup-project src/Api --context "${m}DbContext"
done
unset ConnectionStrings__InventarioMigraciones
```

**Siempre con el mismo usuario administrador:** los permisos que reciben las tablas nuevas dependen de quién las crea.

### 3.3 Usuario de la API

La migración crea `inventario_app` sin poder iniciar sesión. Darle una contraseña larga y aleatoria (con el administrador, en `psql` o en la consola del proveedor):

```sql
ALTER ROLE inventario_app LOGIN PASSWORD '<clave larga y aleatoria>';
```

Su cadena de conexión será `ConnectionStrings__Inventario`. La API **nunca** debe usar la conexión del administrador: con ella se salta la seguridad por empresa (Row Level Security).

### 3.4 Construir la imagen

Desde la raíz del repositorio:

```powershell
docker build -f infra/api.Dockerfile -t inventario-api:1.0.0 backend
```

La imagen (≈ 380 MB) corre la API en el puerto **8080**, sin privilegios de administrador (usuario 1654), con la zona horaria de Bogotá y la carpeta de archivos en `/datos/almacen`.

Para llevarla al servidor, subirla a un registro (por ejemplo, GitHub Container Registry) o construirla allá mismo con el repositorio clonado.

### 3.5 Variables de entorno

Crear en el servidor un archivo `inventario.env` (permisos `600`, **nunca** en Git):

```ini
ASPNETCORE_ENVIRONMENT=Production
ConnectionStrings__Inventario=Host=<servidor>;Port=5432;Database=inventario;Username=inventario_app;Password=<clave>;SSL Mode=Require
Jwt__SigningKey=<64 caracteres aleatorios>
SuperAdmin__Email=<correo del Super Admin>
SuperAdmin__Password=<contraseña larga>
Proxy__ConfiarEncabezados=true

# WhatsApp (Twilio)
Twilio__AccountSid=AC...
Twilio__AuthToken=...
Twilio__NumeroWhatsapp=whatsapp:+57...
Twilio__UrlPublica=https://api.midominio.com
Twilio__Plantillas__PAGO_PROXIMO=HX...
Twilio__Plantillas__PAGO_VENCIDO=HX...
Twilio__Plantillas__DIA_SIN_GANANCIA=HX...
Twilio__Plantillas__RESUMEN_PERIODICO=HX...
Twilio__Plantillas__RECORDATORIO_PAGO_CLIENTE=HX...

# Correo (invitaciones y recuperación de contraseña) y dirección de la web
Email__SmtpUser=no-responder@gmail.com
Email__SmtpPassword=<contraseña de aplicación>
Web__UrlBase=https://app.midominio.com
Web__OrigenesPermitidos__0=https://app.midominio.com

# Push (Firebase): ruta del JSON de la cuenta de servicio dentro del contenedor (secreto)
Firebase__CuentaServicioRuta=/secretos/firebase.json
# Push en el navegador: configuración de la app web de Firebase (pública, ver la sección 3.11)
Firebase__Web__ApiKey=AIza...
Firebase__Web__AuthDomain=mi-proyecto.firebaseapp.com
Firebase__Web__ProjectId=mi-proyecto
Firebase__Web__MessagingSenderId=123456789012
Firebase__Web__AppId=1:123456789012:web:abc123
Firebase__Web__VapidKey=B...
```

| Variable | Notas |
|---|---|
| `Jwt__SigningKey` | Generar una nueva para producción; cambiarla cierra todas las sesiones |
| `SuperAdmin__*` | Solo para el primer arranque: crea el Super Admin si no hay ninguno. Después se pueden quitar |
| `Proxy__ConfiarEncabezados` | `true` solo si hay un proxy delante (Caddy, Nginx, balanceador). Sin proxy, dejarlo en `false`: cualquiera podría falsear su IP |
| `Twilio__*`, `Firebase__*` | Opcionales. Sin ellos, los WhatsApp y los push quedan "omitidos" y todo lo demás funciona. Los `Firebase__Web__*` no son secretos (los recibe el navegador); sin ellos, o sin la cuenta de servicio, Mi cuenta no ofrece los avisos en el navegador |
| `Email__*` | Con Gmail: `smtp.gmail.com:587` por defecto; cambiar `Email__SmtpHost`/`Email__SmtpPort` para otro proveedor |
| `Web__OrigenesPermitidos__0` (`__1`, `__2`…) | Orígenes que pueden llamar a la API desde el navegador (CORS): el dominio de la aplicación web, con `https` y sin barra al final. Sin él, la web no puede usar la API |
| `Web__UrlBase` | Dirección de la aplicación web; los enlaces de los correos llevan a sus pantallas `/activar-cuenta` y `/restablecer-contrasena` |
| `Seguridad__LoginIntentosPorMinuto` | Opcional (10 por defecto) |
| `Seguridad__RenovacionesPorMinuto` | Opcional (60 por defecto): renovaciones de sesión por minuto por IP |
| `Notificaciones__Trabajos__Activo` | `true` por defecto. Con varias instancias, se puede dejar encendido solo en una (ver la sección 5) |

La lista completa está en el [manual técnico](02-manual-tecnico.md#7-configuración).

### 3.6 Ejecutar

```bash
docker volume create inventario-datos
docker run -d --name inventario-api --restart unless-stopped \
  --env-file /opt/inventario/inventario.env \
  -v inventario-datos:/datos \
  -v /opt/inventario/firebase.json:/secretos/firebase.json:ro \
  -p 127.0.0.1:8080:8080 \
  inventario-api:1.0.0
```

El puerto queda solo en `127.0.0.1`: el único que lo expone a internet es el proxy.

### 3.7 HTTPS con Caddy (en el mismo VPS)

`/etc/caddy/Caddyfile`:

```
api.midominio.com {
    reverse_proxy 127.0.0.1:8080
}
```

```bash
sudo systemctl reload caddy
```

Caddy obtiene y renueva el certificado solo. El DNS de `api.midominio.com` debe apuntar a la IP del servidor.

### 3.8 Twilio

En la consola de Twilio, en el remitente de WhatsApp (*Senders → WhatsApp senders*):

- **Webhook URL for incoming messages**: `https://api.midominio.com/api/v1/webhooks/twilio/entrante` (método POST). Así llegan las respuestas "NO" o "BAJA" de los clientes.
- El estado de entrega no se configura en la consola: la API lo pide en cada mensaje con `Twilio__UrlPublica`.

Los webhooks se rechazan si la firma de Twilio no coincide; por eso `Twilio__UrlPublica` debe ser exactamente la dirección pública (con `https`).

### 3.9 Verificar

```bash
curl https://api.midominio.com/salud
```

Debe responder `Healthy`. Luego iniciar sesión con el Super Admin (`POST /api/v1/auth/login`) y crear la primera empresa (ver el [manual del administrador](03-manual-administrador.md)).

```bash
docker logs --tail 50 inventario-api
```

Al primer arranque el registro dice `Se creó el Super Admin inicial.`

### 3.11 Push en el navegador y el celular (Firebase)

Una sola vez, en [console.firebase.google.com](https://console.firebase.google.com) con la cuenta de la plataforma:

1. **Crear el proyecto** (Google Analytics no hace falta).
2. **Agregar una app web** (ícono `</>`), con cualquier apodo y sin Hosting. Firebase muestra un `firebaseConfig`: sus valores `apiKey`, `authDomain`, `projectId`, `messagingSenderId` y `appId` van en `Firebase__Web__ApiKey`, `__AuthDomain`, `__ProjectId`, `__MessagingSenderId` y `__AppId`.
3. **Clave Web Push**: *Configuración del proyecto → Cloud Messaging → Certificados push web → Generar par de claves*. La clave pública va en `Firebase__Web__VapidKey`.
4. **Cuenta de servicio**: *Configuración del proyecto → Cuentas de servicio → Generar nueva clave privada*. Ese JSON es **secreto**: va al servidor (`/secretos/firebase.json`, con `Firebase__CuentaServicioRuta`), nunca al repositorio ni a la web.
5. Reiniciar la API. `GET /api/v1/notificaciones/push/configuracion` (con sesión) debe responder `"activo": true`.

Requisitos y límites:

- La web debe estar en **https** (en desarrollo, `localhost` también sirve). El archivo `sw-avisos.js` debe quedar en la raíz del sitio; la compilación ya lo deja ahí.
- En **iPhone y iPad** (iOS 16.4 o posterior) el push solo funciona con la web agregada a la pantalla de inicio.
- Cada usuario lo enciende en **Mi cuenta → Avisos en este navegador**; el navegador pide el permiso en ese momento.

Comprobarlo:

1. Con el Dueño, encender el interruptor en Mi cuenta y aceptar el permiso.
2. Cerrar la pestaña y, con un vendedor (en otro navegador), registrar una venta.
3. Al Dueño le debe llegar el aviso del sistema; al pulsarlo se abre la venta.
4. En **Ajustes → Envíos** el envío push aparece como enviado; si dice fallido, el detalle muestra el error de Firebase.

---

## 3.10 La web (Cloudflare Pages u otro sitio estático)

1. En `frontend/src/environments/environment.production.ts`, poner la dirección pública de la API: `apiUrl: 'https://api.midominio.com'`.
2. Compilar:

   ```powershell
   cd frontend
   npm ci
   npm run build
   ```

3. Publicar la carpeta `frontend/dist/frontend/browser`. En Cloudflare Pages: comando de compilación `npm run build`, directorio raíz `frontend`, carpeta de salida `dist/frontend/browser`. El archivo `_redirects` ya hace que rutas como `/productos` funcionen al recargar.
4. En la API, permitir ese dominio: `Web__OrigenesPermitidos__0=https://app.midominio.com`, y `Web__UrlBase` con la misma dirección (para los enlaces de los correos).

## 4. Actualizar a una versión nueva

1. **Copia de seguridad** de la base de datos (sección 6).
2. `git pull` en la máquina de migraciones y aplicar las migraciones (paso 3.2). Hasta hoy las migraciones solo agregan tablas, columnas e índices, así que la versión anterior sigue funcionando mientras tanto; si una versión trae una migración que cambia o quita algo, su nota lo dirá y habrá que detener la API antes de migrar.
3. Construir la imagen nueva con otra etiqueta (`inventario-api:1.1.0`).
4. Reemplazar el contenedor:

   ```bash
   docker stop inventario-api && docker rm inventario-api
   docker run -d --name inventario-api ... inventario-api:1.1.0
   ```

   (los mismos parámetros del paso 3.6).
5. Verificar `/salud`. Para volver atrás, arrancar la etiqueta anterior.

---

## 5. Varias instancias

- La cola de envíos usa `FOR UPDATE SKIP LOCKED` y los avisos programados no se repiten (clave única por aviso y por recordatorio), así que dos instancias no envían lo mismo.
- Las facturas PDF están en el volumen de cada servidor: con más de una instancia se necesita un volumen compartido o el almacenamiento en la nube (pendiente).
- Para que solo una instancia corra los trabajos programados: `Notificaciones__Trabajos__Activo=false` en las demás.

---

## 6. Copias de seguridad y restauración

| Qué | Cómo | Frecuencia |
|---|---|---|
| Base de datos | Copias automáticas del proveedor administrado, o `pg_dump` | Diaria, conservando al menos 30 días |
| Archivos (facturas PDF) | Copia del volumen `inventario-datos` | Diaria |
| Secretos (`inventario.env`, JSON de Firebase) | Gestor de contraseñas o bóveda | Cada vez que cambien |

Copia manual de la base de datos (con el administrador):

```bash
pg_dump --format=custom --no-owner --dbname "postgresql://<admin>:<clave>@<servidor>:5432/inventario?sslmode=require" --file inventario-$(date +%F).dump
```

Copia del volumen de archivos:

```bash
docker run --rm -v inventario-datos:/datos -v "$PWD":/copia alpine tar czf /copia/archivos-$(date +%F).tgz -C /datos .
```

Restaurar en una base vacía (los roles, incluido `inventario_app`, deben existir antes):

```bash
pg_restore --no-owner --dbname "postgresql://<admin>:<clave>@<servidor>:5432/inventario" inventario-AAAA-MM-DD.dump
```

Probar la restauración en un servidor aparte al menos una vez al mes.

---

## 7. Lista de seguridad

- [ ] La API se conecta con `inventario_app`, nunca con el administrador.
- [ ] `Jwt__SigningKey` propia de producción, de 64 caracteres o más.
- [ ] Secretos solo en `inventario.env` (permisos 600) o en el gestor de secretos del proveedor; nada en Git ni en la imagen.
- [ ] Solo el proxy expone la API; el puerto 8080 escucha en `127.0.0.1`.
- [ ] HTTPS en el dominio de la API; `Proxy__ConfiarEncabezados=true` solo con proxy.
- [ ] La base de datos no acepta conexiones desde internet (o solo con SSL y lista de IP permitidas).
- [ ] Copias de seguridad diarias y una restauración probada.
- [ ] El Super Admin con contraseña larga; los secretos `SuperAdmin__*` retirados después del primer arranque.
- [ ] Twilio con la URL de mensajes entrantes y `Twilio__UrlPublica` correctos.
- [ ] La cuenta de correo con verificación en dos pasos; `Web__UrlBase` con `https`.

---

## 8. Problemas frecuentes

| Síntoma | Causa y solución |
|---|---|
| El contenedor se detiene al arrancar: `Falta la cadena de conexión` o `SigningKey` | Falta una variable en `inventario.env` o tiene menos de 32 caracteres |
| `/salud` responde `Unhealthy` | La API no llega a PostgreSQL: revisar host, puerto, SSL y la contraseña de `inventario_app` |
| `permission denied` al migrar | El usuario de la migración no es el dueño de la base o no tiene `CREATEROLE` |
| Todos los usuarios reciben "demasiadas solicitudes" al iniciar sesión | Hay un proxy y falta `Proxy__ConfiarEncabezados=true`: el sistema ve a todos con la IP del proxy |
| Los webhooks de Twilio responden 403 | `Twilio__AuthToken` errado o `Twilio__UrlPublica` distinta de la dirección configurada en Twilio |
| Los WhatsApp quedan "omitidos" | Falta configurar Twilio, falta la plantilla del evento (`Twilio__Plantillas__<EVENTO>`) o se alcanzó el tope del plan. El motivo está en `GET /api/v1/notificaciones/envios` |
| Las fechas o los "hoy" no cuadran | La zona horaria se toma de cada empresa (`America/Bogota` por defecto); el reloj del servidor debe estar sincronizado (NTP) |
