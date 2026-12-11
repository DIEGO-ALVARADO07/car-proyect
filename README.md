# Plataforma SaaS de Inventario, Ventas, Cartera y Caja

Aplicación multiempresa (multitenant) para controlar inventario, ventas de contado y a crédito, cartera, caja, proveedores, pedidos, calendario de pagos y notificaciones. Primer cliente: almacén de repuestos de carro (Colombia).

> Nombre comercial pendiente. Estado: **Fase 0 — base técnica** en construcción.

## Estructura del repositorio

```
car-proyect/
├── backend/     API .NET 10 (monolito modular) — Inventario.slnx
├── frontend/    Angular + Ionic/Capacitor (web y Android) ← más adelante
├── infra/       docker-compose y scripts de desarrollo
└── docs/        Requisitos, arquitectura, modelo de datos y vigilancia tecnológica
```

La documentación completa está en [docs/README.md](docs/README.md).

## Requisitos para desarrollar

| Herramienta | Versión | Para qué |
|---|---|---|
| .NET SDK | 10 (LTS) | API |
| Docker Desktop | reciente | PostgreSQL local |
| Node.js | 24 LTS | Frontend (más adelante) |
| Git | reciente | Control de versiones |

## Backend

```powershell
cd backend
dotnet build Inventario.slnx
dotnet run --project src/Api --launch-profile http
```

La API queda en `http://localhost:5089`. Salud: `GET /salud`. OpenAPI (desarrollo): `GET /openapi/v1.json`.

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
