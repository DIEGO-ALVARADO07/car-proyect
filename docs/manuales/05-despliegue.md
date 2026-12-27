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
Usuarios ──HTTPS──► Cloudflare ◄──túnel (conexión de salida)── cloudflared ──HTTP 8080──► API (.NET 10)
Twilio ──webhooks HTTPS──► Cloudflare                          └────────── servidor sin puertos abiertos ──────────┐
                                                                    API ──► PostgreSQL 18 (red interna, sin puerto) │
                                                                    API ──► Volumen /datos (facturas PDF)           │
API ──► Firebase Cloud Messaging (push) · Twilio (WhatsApp)  ◄─────────────────────────────────────────────────────┘
```

El dominio **no apunta al servidor**: el DNS lleva a Cloudflare y es el servidor el que abre la conexión hacia allá. Nadie puede averiguar su IP por el dominio ni conectarse directamente a la API o a la base de datos.

Opción recomendada (≈ US$15–30 al mes, ver la [arquitectura](../02-arquitectura-y-src.md)):

| Pieza | Opción |
|---|---|
| API | VPS (Hetzner o DigitalOcean, 2 vCPU y 4 GB) con Docker, o un servicio de contenedores (Railway, Render) |
| Base de datos | En el mismo VPS (`infra/docker-compose.produccion.yml`) o PostgreSQL 18 administrado con copias automáticas (Neon, Railway, DigitalOcean) |
| HTTPS y dominio | Dominio y DNS en Cloudflare con un **túnel** (gratis); el certificado lo pone Cloudflare |

Requisitos:

- PostgreSQL **18**. El usuario administrador debe poder **crear roles** (`CREATEROLE`): la primera migración crea `inventario_app`.
- Docker 24 o superior en el servidor (o un servicio que ejecute imágenes de Docker).
- Git en el servidor. No hace falta el .NET SDK: la imagen se construye dentro de Docker. Conviene tener 4 GB de memoria para construirla.
- Dominio para la API, por ejemplo `api.midominio.com`.

---

## 3. Paso a paso

Hay dos caminos. En los dos, los pasos 3.5 y 3.7 a 3.11 son iguales:

- **A. Todo en un servidor** (recomendado): un solo comando, `bash infra/desplegar.sh`, para instalar y para actualizar. Seguir el paso 3.0; reemplaza los pasos 3.1 a 3.4 y 3.6.
- **B. Base de datos administrada** o servicios sueltos: pasos 3.1 a 3.6.

### 3.0 Todo en un servidor con Docker Compose

**1. Una sola vez**, clonar el repositorio en el servidor y llenar los archivos de secretos (Git los ignora):

```bash
cp infra/produccion.env.example infra/produccion.env
cp infra/api.produccion.env.example infra/api.produccion.env
chmod 600 infra/produccion.env infra/api.produccion.env
mkdir -p infra/secretos
```

| Archivo | Qué lleva |
|---|---|
| `infra/produccion.env` | Contraseñas de PostgreSQL (`openssl rand -hex 32` para cada una) y token del túnel (paso 3.7) |
| `infra/api.produccion.env` | Variables de la API (paso 3.5), **sin** las conexiones a la base: la de la API la pone Compose y la del administrador no debe estar ahí |
| `infra/secretos/` | `firebase.json`, si se usan los avisos push |

**2. Instalar.** Es el mismo comando que después se usa para actualizar:

```bash
bash infra/desplegar.sh
```

| Paso | Qué hace | Si falla |
|---|---|---|
| 1 | Construye la imagen de la API | No cambia nada |
| 2 | Enciende la base, guarda una copia y aplica las migraciones que falten | La API anterior sigue atendiendo. La migración que falló se deshace; las que ya se aplicaron quedan, y al repetir continúa desde ahí |
| 3 | Cambia la API, enciende el túnel y espera a que responda | Muestra los últimos mensajes de la API |

Las migraciones entran como administrador por el socket local de PostgreSQL, desde un contenedor sin red que se apaga al terminar. El administrador **no puede entrar por la red**, ni siquiera con la contraseña correcta, y la API nunca tiene su conexión.

No usar `docker compose up` para actualizar: quita la API antes de migrar, y si una migración falla el sistema queda caído.

**3. Comprobar** que ningún servicio publica puertos: en la columna *PORTS* no debe aparecer `0.0.0.0` ni `->`.

```bash
docker compose -f infra/docker-compose.produccion.yml --env-file infra/produccion.env ps
```

**Entrar a la base como administrador** (mantenimiento): por SSH al servidor y desde el contenedor, nunca abriendo el puerto.

```bash
docker compose -f infra/docker-compose.produccion.yml --env-file infra/produccion.env exec postgres psql -U inventario_admin -d inventario
```

### 3.1 Base de datos

1. Crear la base de datos `inventario` y un usuario administrador, dueño de la base (en un servicio administrado, el que entrega el proveedor). No tiene que ser superusuario. El servicio debe permitir las extensiones `pg_trgm`, `unaccent` y `btree_gin`, que vienen con PostgreSQL y las crean las migraciones.
2. Guardar su cadena de conexión: será `ConnectionStrings__InventarioMigraciones`. Usar `SSL Mode=Require` si el proveedor lo exige:
   `Host=<servidor>;Port=5432;Database=inventario;Username=<admin>;Password=<clave>;SSL Mode=Require`

### 3.2 Migraciones

Con la imagen construida (paso 3.4) y la conexión del administrador, desde una máquina que llegue a la base:

```bash
docker run --rm -e ConnectionStrings__InventarioMigraciones="Host=<servidor>;Port=5432;Database=inventario;Username=<admin>;Password=<clave>;SSL Mode=Require" inventario-api:1.0.0 migrar
```

Aplica las migraciones que falten de todos los módulos y termina. Si devuelve un error, no cambiar la API.

**Siempre con el mismo usuario administrador:** los permisos que reciben las tablas nuevas dependen de quién las crea.

### 3.3 Usuario de la API

La migración crea `inventario_app` sin poder iniciar sesión. Darle una contraseña larga y aleatoria (con el administrador, en `psql` o en la consola del proveedor):

```sql
ALTER ROLE inventario_app LOGIN PASSWORD '<clave larga y aleatoria>';
```

Su cadena de conexión será `ConnectionStrings__Inventario`. La API **nunca** debe usar la conexión del administrador: con ella se salta la seguridad por empresa (Row Level Security). Lo comprueba al arrancar y, si el usuario tiene privilegios de más, **no arranca**.

En un servicio administrado, permitir conexiones **solo desde la IP del servidor** y con SSL. La base nunca debe quedar abierta a internet.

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
AllowedHosts=api.midominio.com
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
| `AllowedHosts` | El dominio de la API. Por cualquier otro nombre, o por la IP, responde 400 |
| `Jwt__SigningKey` | Generar una nueva para producción; cambiarla cierra todas las sesiones |
| `SuperAdmin__*` | Solo para el primer arranque: crea el Super Admin si no hay ninguno. Después se pueden quitar |
| `Proxy__ConfiarEncabezados` | `true` solo si hay un proxy delante (túnel de Cloudflare, Caddy, Nginx, balanceador). Sin proxy, dejarlo en `false`: cualquiera podría falsear su IP |
| `Twilio__*`, `Firebase__*` | Opcionales. Sin ellos, los WhatsApp y los push quedan "omitidos" y todo lo demás funciona. Los `Firebase__Web__*` no son secretos (los recibe el navegador); sin ellos, o sin la cuenta de servicio, Mi cuenta no ofrece los avisos en el navegador |
| `Email__*` | Con Gmail: `smtp.gmail.com:587` por defecto; cambiar `Email__SmtpHost`/`Email__SmtpPort` para otro proveedor |
| `Web__OrigenesPermitidos__0` (`__1`, `__2`…) | Orígenes que pueden llamar a la API desde el navegador (CORS): el dominio de la aplicación web, con `https` y sin barra al final. Sin él, la web no puede usar la API |
| `Web__UrlBase` | Dirección de la aplicación web; los enlaces de los correos llevan a sus pantallas `/activar-cuenta` y `/restablecer-contrasena` |
| `Seguridad__LoginIntentosPorMinuto` | Opcional (10 por defecto) |
| `Seguridad__RenovacionesPorMinuto` | Opcional (60 por defecto): renovaciones de sesión por minuto por IP |
| `Seguridad__PeticionesPorMinuto` / `Seguridad__ArchivosPorMinuto` | Opcionales (600 y 20 por defecto): peticiones y archivos por minuto por usuario, o por IP sin sesión |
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

### 3.7 Dominio y túnel

Al comprar el dominio:

1. Registrarlo con **verificación en dos pasos** en la cuenta, **bloqueo de transferencia** y privacidad WHOIS. Encender la renovación automática: un dominio vencido lo puede comprar otra persona.
2. Pasar el DNS a **Cloudflare** y activar **DNSSEC**.
3. En Cloudflare: *Zero Trust → Networks → Tunnels → Create a tunnel → Cloudflared*. Copiar el **token** (es secreto) a `TUNNEL_TOKEN` en `infra/produccion.env`.
4. En ese túnel, agregar el nombre público `api.midominio.com` con el servicio `http://api:8080`. Cloudflare crea el registro DNS solo: apunta al túnel, no al servidor.
5. La web (`app.midominio.com`) va en Cloudflare Pages (sección 3.10), que tampoco usa el servidor.
6. En *SSL/TLS → Edge Certificates*: **Always Use HTTPS** encendido y versión mínima **TLS 1.2**.

Qué **no** hacer en el DNS:

- **Ningún registro `A` o `AAAA` con la IP del servidor**, tampoco `ftp`, `mail`, `ssh`, `db` o `*`. Uno solo basta para descubrirlo. Para SSH se usa la IP directamente.
- Ningún registro que apunte a un servicio que ya no se usa: alguien podría reclamarlo y publicar con su dominio. Al dar de baja un servicio, borrar primero su registro.
- Mientras el dominio esté sin uso, dejarlo sin registros (o solo con los de correo del punto siguiente).

Registros que sí conviene poner:

| Registro | Valor | Para qué |
|---|---|---|
| `TXT` en `@` | `v=spf1 -all` si el dominio no envía correo; si envía, el que indique el proveedor | Que nadie envíe correos a su nombre |
| `TXT` en `_dmarc` | `v=DMARC1; p=reject;` | Rechazar los correos falsificados |
| `CAA` en `@` | Las autoridades que indique Cloudflare | Solo ellas pueden emitir certificados |

En el **firewall** del servidor y del proveedor: cerrar todas las entradas salvo SSH, y SSH solo con llave y, si se puede, solo desde su IP. No abrir 80, 443, 8080 ni 5432. Docker publica puertos por encima de `ufw`: por eso el Compose de producción no tiene ninguno.

Comprobarlo desde **otra red** (por ejemplo, con los datos del celular):

```bash
nslookup api.midominio.com
nmap -Pn -p 80,443,5432,8080 <IP del servidor>
```

El primero debe dar direcciones de Cloudflare, no la del servidor. El segundo, todos los puertos `filtered` o `closed`.

**Sin Cloudflare (Caddy en el mismo VPS).** Sirve, pero el dominio sí muestra la IP del servidor y hay que abrir los puertos 80 y 443:

```
api.midominio.com {
    reverse_proxy 127.0.0.1:8080
}
```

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

1. En `frontend/src/environments/environment.production.ts`, poner la dirección pública de la API: `apiUrl: 'https://api.midominio.com'`. Poner **la misma** en `connect-src` de `frontend/public/_headers`: el navegador bloquea cualquier otra.
2. Compilar:

   ```powershell
   cd frontend
   npm ci
   npm run build
   ```

3. Publicar la carpeta `frontend/dist/frontend/browser`. En Cloudflare Pages: comando de compilación `npm run build`, directorio raíz `frontend`, carpeta de salida `dist/frontend/browser`. El archivo `_redirects` ya hace que rutas como `/productos` funcionen al recargar, y `_headers` pone los encabezados de seguridad. Otro servicio puede no leer `_headers`: en ese caso, configurar allá los mismos encabezados.
4. En la API, permitir ese dominio: `Web__OrigenesPermitidos__0=https://app.midominio.com`, y `Web__UrlBase` con la misma dirección (para los enlaces de los correos).

## 4. Actualizar a una versión nueva

**Con Docker Compose** (paso 3.0), en el servidor:

```bash
git pull && bash infra/desplegar.sh
```

Antes de migrar guarda una copia en el volumen `inventario-produccion_respaldos`, donde quedan las 10 últimas. **No reemplaza la copia diaria** fuera del servidor (sección 6, un solo comando): si se pierde el servidor, se pierden las dos.

Para volver atrás se pone el código anterior y se repite el comando. Las migraciones ya aplicadas quedan; hasta hoy casi todas solo agregan cosas y la versión anterior funciona con ellas. Si una versión trae una que cambia o quita algo, su nota lo dirá.

```bash
git switch --detach <commit anterior> && bash infra/desplegar.sh
```

Cada versión deja una imagen de unos 390 MB. `docker image prune -a` borra las que no se usan.

**Con servicios sueltos** (camino B): copia de seguridad (sección 6), construir la imagen nueva (3.4), migrar (3.2) y reemplazar el contenedor:

```bash
docker stop inventario-api && docker rm inventario-api
docker run -d --name inventario-api ... inventario-api:1.1.0
```

(los mismos parámetros del paso 3.6). Verificar `/salud`. Para volver atrás, arrancar la etiqueta anterior.

---

## 5. Varias instancias

- La cola de envíos usa `FOR UPDATE SKIP LOCKED` y los avisos programados no se repiten (clave única por aviso y por recordatorio), así que dos instancias no envían lo mismo.
- Las importaciones de una empresa las atiende una sola instancia a la vez (bloqueo de PostgreSQL). Si se reinicia la API en medio de una, por ejemplo al actualizar, continúa sola al arrancar.
- Las facturas PDF están en el volumen de cada servidor: con más de una instancia se necesita un volumen compartido o el almacenamiento en la nube (pendiente).
- Para que solo una instancia corra los trabajos programados: `Notificaciones__Trabajos__Activo=false` en las demás.

---

## 6. Copias de seguridad y restauración

**Con Docker Compose** (paso 3.0) la copia diaria sale sola del servidor, cifrada, después de configurarla una vez. Lleva la base de datos y las facturas PDF, y guarda 30 días.

**1. Elegir la nube.** Sirve cualquiera de las que admite [rclone](https://rclone.org). La más simple para un servidor es Backblaze B2 o un almacenamiento tipo S3: solo pide una llave. Google Drive también sirve, pero hay que autorizarlo desde un navegador.

```bash
mkdir -p infra/respaldo
docker run --rm -it -v "$PWD/infra/respaldo:/config/rclone" rclone/rclone:1.71 config
```

Crear una conexión nueva (`n`) con el nombre `nube` y seguir las preguntas.

**2. Llenar en `infra/produccion.env`:**

| Variable | Qué lleva |
|---|---|
| `RESPALDO_DESTINO` | La conexión y la carpeta: `nube:inventario`. En B2 y S3 la primera carpeta es el *bucket* |
| `RESPALDO_CLAVE` | Cifra las copias (`openssl rand -hex 32`). **Guardarla también en un gestor de contraseñas fuera del servidor: sin ella las copias no se pueden abrir** |
| `RESPALDO_AVISO` | Opcional: una dirección de un servicio como healthchecks.io, que escribe si un día la copia no llega. Sin esto, un fallo solo queda en `infra/respaldo/respaldo.log` |

**3. Encenderla** repitiendo `bash infra/desplegar.sh`: programa la copia diaria (2:30 a. m., hora del servidor) y una prueba de restauración el día 1 de cada mes.

| Comando | Qué hace |
|---|---|
| `bash infra/respaldar.sh` | Una copia ahora |
| `bash infra/respaldar.sh listar` | Las copias que hay |
| `bash infra/respaldar.sh probar` | Restaura la última en una base aparte, la revisa y la borra. **Ejecutarlo al terminar de configurar** |
| `bash infra/respaldar.sh restaurar` | Vuelve a la última copia, o a la que se indique (`restaurar inventario-AAAA-MM-DD-HHMMSS.dump`). Pide confirmación. La base actual no se borra: queda como `inventario_antes_<fecha>` hasta que alguien la elimine |

**Si se pierde el servidor:** en uno nuevo, seguir el paso 3.0 con los mismos `infra/produccion.env`, `infra/api.produccion.env` e `infra/respaldo/rclone.conf`, y después `bash infra/respaldar.sh restaurar`. Por eso esos tres archivos se guardan aparte, en el gestor de contraseñas, cada vez que cambien.

Además, cada actualización guarda una copia en el mismo servidor (sección 4). Sirve para deshacer una actualización, no para reemplazar esta.

**Con la base administrada** (camino B): usar las copias automáticas del proveedor, con al menos 30 días, y copiar cada día el volumen `inventario-datos`. Copia y restauración a mano, con el administrador:

```bash
pg_dump --format=custom --no-owner --dbname "postgresql://<admin>:<clave>@<servidor>:5432/inventario?sslmode=require" --file inventario-$(date +%F).dump
pg_restore --no-owner --dbname "postgresql://<admin>:<clave>@<servidor>:5432/inventario" inventario-AAAA-MM-DD.dump
```

La base de destino debe estar vacía y los roles, incluido `inventario_app`, deben existir antes. Al terminar, ejecutar `ANALYZE;`: sin eso, las consultas grandes van lentas hasta que PostgreSQL lo hace solo. Probar la restauración al menos una vez al mes.

---

## 7. Lista de seguridad

- [ ] La API se conecta con `inventario_app`, nunca con el administrador (si no, no arranca).
- [ ] `Jwt__SigningKey` propia de producción, de 64 caracteres o más.
- [ ] Secretos solo en `inventario.env` (permisos 600) o en el gestor de secretos del proveedor; nada en Git ni en la imagen.
- [ ] `docker ps` no muestra ningún puerto en `0.0.0.0`.
- [ ] Ningún registro DNS tiene la IP del servidor; el dominio, con DNSSEC, bloqueo de transferencia y verificación en dos pasos.
- [ ] Desde otra red, los puertos 80, 443, 5432 y 8080 del servidor no responden.
- [ ] `AllowedHosts` con el dominio de la API, y el mismo dominio en `frontend/public/_headers`.
- [ ] HTTPS en el dominio de la API; `Proxy__ConfiarEncabezados=true` solo con proxy.
- [ ] La base de datos no acepta conexiones desde internet (administrada: solo con SSL y desde la IP del servidor).
- [ ] `bash infra/respaldar.sh probar` termina bien, y `RESPALDO_CLAVE` está guardada fuera del servidor.
- [ ] El Super Admin con contraseña larga; los secretos `SuperAdmin__*` retirados después del primer arranque.
- [ ] Twilio con la URL de mensajes entrantes y `Twilio__UrlPublica` correctos.
- [ ] La cuenta de correo con verificación en dos pasos; `Web__UrlBase` con `https`.

---

## 8. Problemas frecuentes

| Síntoma | Causa y solución |
|---|---|
| El contenedor se detiene al arrancar: `Falta la cadena de conexión` o `SigningKey` | Falta una variable en `inventario.env` o tiene menos de 32 caracteres |
| El contenedor se reinicia y el registro dice `La API no arranca: ... privilegios de administrador` | La conexión usa el administrador de PostgreSQL. Usar `inventario_app` (paso 3.3) |
| Todo responde 400 `Invalid Hostname` | `AllowedHosts` no coincide con el dominio de la API |
| La web carga pero no trae datos; la consola dice `Content Security Policy` | Falta la dirección de la API en `connect-src` de `frontend/public/_headers` |
| `/salud` responde `Unhealthy` | La API no llega a PostgreSQL: revisar host, puerto, SSL y la contraseña de `inventario_app` |
| `permission denied` al migrar | El usuario de la migración no es el dueño de la base o no tiene `CREATEROLE` |
| Todos los usuarios reciben "demasiadas solicitudes" al iniciar sesión | Hay un proxy y falta `Proxy__ConfiarEncabezados=true`: el sistema ve a todos con la IP del proxy |
| Los webhooks de Twilio responden 403 | `Twilio__AuthToken` errado o `Twilio__UrlPublica` distinta de la dirección configurada en Twilio |
| Los WhatsApp quedan "omitidos" | Falta configurar Twilio, falta la plantilla del evento (`Twilio__Plantillas__<EVENTO>`) o se alcanzó el tope del plan. El motivo está en `GET /api/v1/notificaciones/envios` |
| Las fechas o los "hoy" no cuadran | La zona horaria se toma de cada empresa (`America/Bogota` por defecto); el reloj del servidor debe estar sincronizado (NTP) |
