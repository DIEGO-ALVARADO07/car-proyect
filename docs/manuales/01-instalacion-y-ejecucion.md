# Manual de instalación y ejecución (entorno de desarrollo)

Este manual deja el proyecto corriendo en un computador de desarrollo: base de datos, API y pruebas automáticas. Para instalarlo en un servidor, ver el [manual de despliegue](05-despliegue.md).

> **Estado del proyecto (diciembre de 2026):** el backend (API) está construido y la web (Angular 22 + Angular Material) tiene sus primeras pantallas (sección 7). Lo que la web aún no tiene se usa con el archivo de ejemplos `.http`.

---

## 1. Requisitos

| Programa | Versión | Para qué |
|---|---|---|
| Git | cualquiera reciente | Descargar el código |
| .NET SDK | **10.0** | Compilar y correr la API y las pruebas |
| Node.js | **24 LTS** | La web (Angular). En Windows, el instalador de nodejs.org; sin permisos de administrador sirve el .zip oficial descomprimido en una carpeta del usuario y agregado al PATH |
| Docker Desktop | 4.x o superior | PostgreSQL 18 de desarrollo y las pruebas automáticas (Testcontainers) |
| PowerShell | 5.1 (Windows) o 7+ | Los comandos de este manual y el script de validación |
| Editor | Visual Studio 2026, Rider o VS Code con C# Dev Kit | Opcional; VS Code con la extensión *REST Client* ejecuta el archivo `.http` |

Comprobar:

```powershell
dotnet --version
```

```powershell
docker info --format '{{.ServerVersion}}'
```

`dotnet --version` debe mostrar `10.0.x`. Si `docker info` da error, Docker Desktop no está encendido: abrirlo y esperar a que diga *Engine running*.

---

## 2. Descargar el código

```powershell
git clone https://github.com/DIEGO-ALVARADO07/car-proyect.git
```

```powershell
cd car-proyect
```

```powershell
git switch dev
```

Se trabaja en la rama `dev`; `main` es la rama estable.

Estructura:

| Carpeta | Contenido |
|---|---|
| `backend/` | Solución .NET (`Inventario.slnx`): `src/` (API, núcleo compartido y módulos) y `tests/` |
| `infra/` | `docker-compose.yml` de desarrollo, `api.Dockerfile` y scripts |
| `docs/` | Requisitos (SRS), arquitectura, modelo de datos, diagramas y estos manuales |

### Arrancar todo con un solo comando

Desde la raíz del repositorio:

```powershell
./iniciar.ps1
```

Enciende Docker Desktop si está apagado (4.37 o posterior), enciende la base de datos, aplica las migraciones que falten, instala los paquetes de la web si hace falta y arranca la API y la web, cada una en su ventana. Al terminar abre `http://localhost:4200`.

- **La primera vez** crea `infra/.env` y los secretos de la API con contraseñas al azar. Nunca cambia los que ya existen. El usuario y la contraseña del Super Admin se ven con `dotnet user-secrets list --project backend/src/Api`.
- **Después de un `git pull`** es el mismo comando.
- **Para detener**, cerrar las dos ventanas.
- `./iniciar.ps1 -SoloPreparar` deja todo listo sin arrancar la API ni la web.

Las secciones 3 a 7 explican cada paso por separado, por si algo falla o se quiere cambiar.

---

## 3. Base de datos de desarrollo (PostgreSQL 18 en Docker)

1. Crear el archivo de variables (no se sube a Git) y cambiar las dos contraseñas:

   ```powershell
   Copy-Item infra/.env.example infra/.env
   ```

   | Variable | Qué es |
   |---|---|
   | `POSTGRES_USER` / `POSTGRES_PASSWORD` | Administrador (`inventario_admin`): dueño de las tablas; solo para migraciones |
   | `APP_DB_USER` / `APP_DB_PASSWORD` | Usuario de la API (`inventario_app`): sin privilegios y sujeto a Row Level Security. **El nombre debe ser `inventario_app`** |
   | `POSTGRES_PORT` | Puerto en el computador (5432 por defecto). Solo responde en `localhost`: desde otros equipos de la red no se llega a la base |

2. Encender la base de datos:

   ```powershell
   docker compose -f infra/docker-compose.yml up -d
   ```

   La primera vez el contenedor ejecuta `infra/postgres-init/01-crear-rol-app.sh`, que crea el usuario `inventario_app`. Los datos quedan en el volumen `inventario_pgdata`.

3. Verificar que está sano:

   ```powershell
   docker ps --filter name=inventario-postgres
   ```

   La columna *STATUS* debe decir `healthy`.

---

## 4. Herramientas y secretos de la API

Todos los comandos siguientes se ejecutan desde `backend/`.

```powershell
cd backend
```

```powershell
dotnet tool restore
```

Eso instala `dotnet-ef` 10 (la versión está fijada en `backend/dotnet-tools.json`).

Los secretos **nunca** van en `appsettings.json` ni en Git. En desarrollo se guardan con *user-secrets*, fuera del repositorio. Reemplace lo que está entre `< >` con los valores de `infra/.env`:

```powershell
dotnet user-secrets set "ConnectionStrings:InventarioMigraciones" "Host=localhost;Port=5432;Database=inventario;Username=inventario_admin;Password=<POSTGRES_PASSWORD>" --project src/Api
```

```powershell
dotnet user-secrets set "ConnectionStrings:Inventario" "Host=localhost;Port=5432;Database=inventario;Username=inventario_app;Password=<APP_DB_PASSWORD>" --project src/Api
```

```powershell
dotnet user-secrets set "Jwt:SigningKey" "<texto aleatorio de 48 caracteres o más>" --project src/Api
```

```powershell
dotnet user-secrets set "SuperAdmin:Email" "superadmin@inventario.test" --project src/Api
```

```powershell
dotnet user-secrets set "SuperAdmin:Password" "<contraseña con letras y números, 8 o más>" --project src/Api
```

Para generar una llave JWT aleatoria:

```powershell
[Convert]::ToBase64String((1..48 | ForEach-Object { Get-Random -Maximum 256 }) -as [byte[]])
```

Secretos opcionales (sin ellos la API funciona; los avisos por push y WhatsApp quedan "omitidos" y la campanita sigue funcionando). El detalle está en el [manual técnico](02-manual-tecnico.md#7-configuración):

| Clave | Para qué |
|---|---|
| `Almacenamiento:Ruta` | Carpeta de las facturas PDF que suben los usuarios (por defecto `src/Api/almacen`, ignorada por Git) |
| `Firebase:CuentaServicioRuta` | JSON de la cuenta de servicio de Firebase (push) |
| `Firebase:Web:ApiKey`, `:AuthDomain`, `:ProjectId`, `:MessagingSenderId`, `:AppId`, `:VapidKey` | Push en el navegador: la app web de Firebase y su clave Web Push (cómo obtenerlas en la sección 3.11 del [manual de despliegue](05-despliegue.md)). No son secretos, pero van con los demás para no tocar el repositorio |
| `Twilio:AccountSid`, `Twilio:AuthToken`, `Twilio:NumeroWhatsapp` | WhatsApp |
| `Twilio:Plantillas:<EVENTO>` | Content SID (HX…) aprobado de cada evento, por ejemplo `Twilio:Plantillas:PAGO_PROXIMO` |
| `Twilio:UrlPublica` | URL pública de la API (estado de entrega y firma de los webhooks) |
| `Email:SmtpUser`, `Email:SmtpPassword` | Correo del sistema (Gmail con contraseña de aplicación): invitaciones y recuperación de contraseña. Sin esto, al crear un usuario la API devuelve el enlace de invitación |
| `Web:UrlBase` | Dirección de la aplicación web a la que llevan los enlaces de los correos (por defecto `http://localhost:4200`) |

Para ver lo guardado:

```powershell
dotnet user-secrets list --project src/Api
```

---

## 5. Crear las tablas (migraciones)

```powershell
dotnet run --project src/Api --no-launch-profile -- migrar
```

Aplica las migraciones que falten de todos los módulos, en orden, con el usuario administrador (`InventarioMigraciones`), y termina sin arrancar la API. Si no falta ninguna dice `La base de datos ya estaba al día.` Cuando lleguen cambios nuevos del repositorio (`git pull`) se repite el mismo comando.

---

## 6. Ejecutar la API

```powershell
dotnet run --project src/Api --launch-profile http
```

La API queda en `http://localhost:5089` (el perfil `https` usa además `https://localhost:7012`). Al arrancar crea el Super Admin con los secretos `SuperAdmin:*` si todavía no existe ninguno.

| Dirección | Qué muestra |
|---|---|
| `GET http://localhost:5089/salud` | `Healthy` si la API y la base de datos responden |
| `GET http://localhost:5089/openapi/v1.json` | Documento OpenAPI con todos los endpoints (solo en desarrollo) |

En desarrollo los trabajos en segundo plano (despacho de avisos cada 20 s y tareas programadas cada 30 min) están encendidos. Para apagarlos:

```powershell
dotnet user-secrets set "Notificaciones:Trabajos:Activo" "false" --project src/Api
```

### Primer uso

El archivo [`backend/src/Api/Inventario.Api.http`](../../backend/src/Api/Inventario.Api.http) trae las peticiones en orden. Se abre en VS Code (*REST Client*), Visual Studio o Rider y se ejecuta una por una:

1. **Iniciar sesión** con el correo y la contraseña del Super Admin.
2. **Crear empresa** (`POST /api/v1/admin/empresas`): crea la empresa, su sucursal principal y el usuario Dueño.
3. **Iniciar sesión como Dueño** y usar el resto de ejemplos (productos, caja, ventas, cartera…).
4. **Crear un vendedor** (`POST /api/v1/usuarios`). Queda invitado: con el correo configurado le llega el enlace; sin correo, la respuesta trae `enlaceInvitacion`. El `token` de ese enlace se usa en `POST /api/v1/auth/activar` con la contraseña nueva.

Las peticiones llevan `Authorization: Bearer <accessToken>`. El token dura 15 minutos; se renueva con `POST /api/v1/auth/refresh`.

---

## 7. Ejecutar la web

Con la API corriendo (sección 6), en otra terminal:

```powershell
cd frontend
```

```powershell
npm install
```

```powershell
npm start
```

Abrir `http://localhost:4200` y entrar con un usuario (por ejemplo, el Dueño de la empresa creada en el primer uso). `ng serve` reenvía las llamadas `/api` a `http://localhost:5089` (`frontend/proxy.conf.json`), así que en desarrollo no hace falta CORS. Al guardar un archivo la página se recarga sola.

Compilar para producción (revisa los tipos y los tamaños):

```powershell
npm run build
```

## 8. Pruebas automáticas

Necesitan Docker encendido: cada corrida levanta un PostgreSQL 18 temporal, aplica todas las migraciones y arranca la API real conectada con el usuario sin privilegios.

```powershell
dotnet test --solution Inventario.slnx
```

Al final muestra `total`, `correcto` y `error` (hoy: 231 pruebas). Para correr una sola clase y ver el detalle de los errores:

```powershell
dotnet test --solution Inventario.slnx -- --filter-class "Inventario.IntegrationTests.CarteraTests" --output Detailed
```

Las pruebas usan enviadores de push, WhatsApp y correo falsos: nunca envían mensajes reales.

### Validar el modelo de datos documentado

Desde la raíz del repositorio (necesita Docker):

```powershell
./infra/scripts/validar-esquema.ps1
```

Ejecuta `docs/database/01_schema.sql`, `02_seguridad_rls.sql` y `03_datos_iniciales.sql` en un PostgreSQL temporal y muestra cuántas tablas, llaves foráneas y tablas con RLS quedaron.

---

## 9. Problemas frecuentes

| Síntoma | Causa y solución |
|---|---|
| `Falta la cadena de conexión 'Inventario'` | No están los *user-secrets* o falta `ASPNETCORE_ENVIRONMENT=Development`. Revisar con `dotnet user-secrets list --project src/Api`. |
| `42501: permission denied for schema public` al migrar | El secreto `ConnectionStrings:InventarioMigraciones` tiene el usuario de la API en vez del administrador. |
| `password authentication failed for user "inventario_app"` | La contraseña del secreto no coincide con `APP_DB_PASSWORD`. Si se cambió `.env` después de crear el volumen, el usuario conserva la clave anterior: ver la última fila. |
| La API no arranca: `SigningKey` | La llave JWT tiene menos de 32 caracteres. |
| `Bind for 0.0.0.0:5432 failed: port is already allocated` | Hay otro PostgreSQL en el puerto. Cambiar `POSTGRES_PORT` en `infra/.env` y el puerto en las dos cadenas de conexión. |
| Las pruebas fallan con `Docker is either not running…` | Encender Docker Desktop y esperar a que `docker info` responda. |
| `429 Too Many Requests` al iniciar sesión | Más de 10 intentos por minuto desde la misma IP; esperar un minuto. Tras 5 contraseñas erradas la cuenta se bloquea 15 minutos. |
| `npm` o `node` no se reconoce | Node.js no está instalado o la terminal se abrió antes de instalarlo: abrir una terminal nueva |
| La web muestra "No hay conexión con el servidor" | La API no está corriendo en el puerto 5089 |
| Empezar de cero con la base de datos | `docker compose -f infra/docker-compose.yml down -v` (**borra todos los datos**), luego encenderla y migrar otra vez. |
