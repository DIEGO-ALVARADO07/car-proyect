#!/usr/bin/env bash
# Un solo comando para instalar y para actualizar el servidor:
#   bash infra/desplegar.sh
#
# Construye la API, enciende la base de datos, guarda una copia, aplica las migraciones que falten y cambia
# la API. Mientras tanto la versión anterior sigue atendiendo: si algo falla antes del último paso, queda
# como estaba. Se puede repetir sin problema. Paso a paso: docs/manuales/05-despliegue.md
set -euo pipefail
cd "$(dirname "$0")/.."

fallo() { printf '\n✗ %s\n' "$1" >&2; exit 1; }
paso() { printf '\n> %s\n' "$1"; }

# ---------- Configuración (se llena una sola vez) ----------
for archivo in infra/produccion.env infra/api.produccion.env; do
  [ -f "$archivo" ] || fallo "Falta $archivo. Copie $archivo.example, llene sus valores y repita."
done
valor() { sed -n "s/^$2=//p" "$1" | tail -1 | tr -d '\r'; }
for clave in POSTGRES_PASSWORD APP_DB_PASSWORD TUNNEL_TOKEN; do
  [ -n "$(valor infra/produccion.env $clave)" ] || fallo "Falta el valor de $clave en infra/produccion.env."
done
[ -n "$(valor infra/api.produccion.env Jwt__SigningKey)" ] || fallo "Falta el valor de Jwt__SigningKey en infra/api.produccion.env."

# Cada imagen lleva el commit del que salió.
VERSION_API="$(git rev-parse --short HEAD)"
export VERSION_API
inicio="$(date -u +%Y-%m-%dT%H:%M:%SZ)" # para mostrar solo los mensajes de esta corrida
compose() { docker compose -f infra/docker-compose.produccion.yml --env-file infra/produccion.env "$@"; }

paso "1/3 Construyendo la versión $VERSION_API"
compose build api

paso "2/3 Copia de seguridad y migraciones (la API actual sigue atendiendo)"
if ! compose up -d migraciones || [ "$(docker wait "$(compose ps -aq migraciones)")" != 0 ]; then
  compose logs --no-log-prefix --since "$inicio" respaldo migraciones >&2 || true
  fallo "No se pudo poner la base de datos al día. La API no se tocó: sigue la versión anterior."
fi
compose logs --no-log-prefix --since "$inicio" respaldo migraciones

paso "3/3 Cambiando la API"
compose up -d --no-deps api tunel

# La API solo responde por su dominio (AllowedHosts); se le pregunta desde la red interna.
dominio="$(valor infra/api.produccion.env AllowedHosts | cut -d';' -f1)"
for _ in $(seq 1 60); do
  if [ "$(compose exec -T postgres wget -qO- --header "Host: ${dominio:-api}" http://api:8080/salud 2>/dev/null)" = Healthy ]; then
    if [ -n "$(valor infra/produccion.env RESPALDO_DESTINO)" ] && [ -f infra/respaldo/rclone.conf ]; then
      bash infra/respaldar.sh programar
    else
      printf '\n⚠ No hay copia diaria fuera del servidor. Configúrela: manual de despliegue, sección 6.\n'
    fi
    printf '\n✓ Listo: la versión %s está funcionando.\n' "$VERSION_API"
    exit 0
  fi
  sleep 1
done
compose logs --tail 40 api >&2
fallo "La API no respondió en un minuto. Arriba están sus últimos mensajes."
