#!/usr/bin/env bash
# Copias de seguridad fuera del servidor, cifradas. Configuración: docs/manuales/05-despliegue.md, sección 6.
#   bash infra/respaldar.sh             hace la copia de hoy y borra las de más de 30 días
#   bash infra/respaldar.sh listar      muestra las copias que hay
#   bash infra/respaldar.sh probar      restaura la última en una base aparte, la revisa y la borra
#   bash infra/respaldar.sh restaurar [copia]   vuelve a una copia; la base actual se conserva con otro nombre
#   bash infra/respaldar.sh programar   la deja corriendo sola: copia diaria y prueba mensual (lo hace desplegar.sh)
set -euo pipefail
cd "$(dirname "$0")/.."

DIAS=30
RCLONE=rclone/rclone:1.71
# Fuera de infra/secretos: esa carpeta la ve el contenedor de la API, y no necesita llegar a las copias.
CARPETA=infra/respaldo

fallo() { printf '\n✗ %s\n' "$1" >&2; exit 1; }
paso() { printf '> %s\n' "$1"; }
valor() { sed -n "s/^$1=//p" infra/produccion.env 2>/dev/null | tail -1 | tr -d '\r'; }
compose() { docker compose -f infra/docker-compose.produccion.yml --env-file infra/produccion.env "$@"; }
sql() { compose exec -T postgres psql -v ON_ERROR_STOP=1 -U inventario_admin -d "${BASE:-postgres}" -Atqc "$1"; }

destino="$(valor RESPALDO_DESTINO)"; clave="$(valor RESPALDO_CLAVE)"
[ -n "$destino" ] && [ -n "$clave" ] || fallo "Falta RESPALDO_DESTINO o RESPALDO_CLAVE en infra/produccion.env."
[ -f "$CARPETA/rclone.conf" ] || fallo "Falta $CARPETA/rclone.conf: la cuenta de la nube se configura una sola vez (manual de despliegue, sección 6)."

umask 077
temporal="$PWD/$CARPETA/tmp"
rm -rf "$temporal"; mkdir -p "$temporal"
trap 'rm -rf "$temporal"' EXIT

# "copias:" es el destino visto a través del cifrado: lo que llega a la nube no se puede leer sin la clave.
rclone() {
  docker run --rm -v "$PWD/$CARPETA:/config/rclone" -v "$temporal:/copia" -v inventario-produccion_archivos:/archivos \
    -e RCLONE_CONFIG_COPIAS_TYPE=crypt -e RCLONE_CONFIG_COPIAS_REMOTE="$destino" -e RCLONE_CONFIG_COPIAS_PASSWORD="$oculta" \
    -e RCLONE_CONFIG_COPIAS_FILENAME_ENCRYPTION=off -e RCLONE_CONFIG_COPIAS_DIRECTORY_NAME_ENCRYPTION=false \
    "$RCLONE" "$@"
}
oculta="$(printf '%s' "$clave" | docker run --rm -i "$RCLONE" obscure -)"

ultima() { rclone lsf copias:base --files-only | sort | tail -1; }

crear() {
  local archivo="inventario-$(date +%Y-%m-%d-%H%M%S).dump"
  paso "Copiando la base de datos"
  compose exec -T postgres pg_dump -U inventario_admin --format=custom inventario > "$temporal/$archivo"
  # Una copia cortada a la mitad no se puede listar: mejor saberlo ahora.
  compose exec -T postgres pg_restore --list < "$temporal/$archivo" > /dev/null
  paso "Subiendo la base y las facturas ($(du -h "$temporal/$archivo" | cut -f1))"
  rclone copy /copia copias:base
  rclone copy /archivos copias:archivos
  rclone lsf "copias:base/$archivo" > /dev/null
  rclone delete copias:base --min-age "${DIAS}d"
  # Aviso opcional de que salió bien; el servicio que lo recibe escribe si un día no llega.
  local aviso; aviso="$(valor RESPALDO_AVISO)"
  [ -z "$aviso" ] || curl -fsS -m 20 --retry 3 -o /dev/null "$aviso" || echo "No se pudo enviar el aviso de copia hecha."
  echo "✓ Copia lista: $archivo"
}

probar() {
  local archivo; archivo="$(ultima)"
  [ -n "$archivo" ] || fallo "No hay ninguna copia todavía."
  paso "Descargando $archivo y restaurándola en una base aparte"
  rclone copy "copias:base/$archivo" /copia
  sql "DROP DATABASE IF EXISTS prueba_respaldo"
  sql "CREATE DATABASE prueba_respaldo"
  local resultado=0
  compose exec -T postgres pg_restore -U inventario_admin -d prueba_respaldo --exit-on-error < "$temporal/$archivo" || resultado=1
  local contar="SELECT count(*) FROM pg_tables WHERE schemaname = 'public'" tablas esperadas
  tablas="$(BASE=prueba_respaldo sql "$contar")"; esperadas="$(BASE=inventario sql "$contar")"
  local ventas; ventas="$(BASE=prueba_respaldo sql "SELECT count(*) || ' ventas, la última ' || coalesce(max(fecha)::date::text, '—') FROM ventas")" || resultado=1
  sql "DROP DATABASE prueba_respaldo"
  [ "$resultado" = 0 ] && [ "$tablas" -gt 0 ] || fallo "La copia $archivo no se pudo restaurar completa."
  echo "✓ La copia $archivo se restaura bien: $tablas tablas (la base actual tiene $esperadas), $ventas."
}

restaurar() {
  local archivo="${1:-$(ultima)}" anterior
  [ -n "$archivo" ] || fallo "No hay ninguna copia todavía."
  echo "Se va a volver a $archivo. Lo registrado después de esa copia dejará de verse; la base actual se conserva con otro nombre."
  read -r -p "Escriba RESTAURAR para seguir: " respuesta
  [ "$respuesta" = RESTAURAR ] || fallo "No se cambió nada."
  paso "Descargando la copia"
  rclone copy "copias:base/$archivo" /copia
  compose exec -T postgres pg_restore --list < "$temporal/$archivo" > /dev/null
  sql "DROP DATABASE IF EXISTS restaurando"
  sql "CREATE DATABASE restaurando"
  compose exec -T postgres pg_restore -U inventario_admin -d restaurando --exit-on-error < "$temporal/$archivo"
  BASE=restaurando sql "ANALYZE"
  # Las facturas que falten. Un negocio que aún no ha subido ninguna no tiene esa carpeta en la copia.
  if rclone lsf copias: --dirs-only | grep -qx 'archivos/'; then
    rclone copy copias:archivos /archivos
    docker run --rm --network none -v inventario-produccion_archivos:/archivos --entrypoint chown "$RCLONE" -R 1654:1654 /archivos
  fi
  # Todo lo que podía fallar ya pasó: hasta aquí no se ha tocado la base ni la API.
  paso "Cambiando la base (la API se detiene un momento)"
  compose stop api
  anterior="inventario_antes_$(date +%Y%m%d_%H%M%S)"
  sql "ALTER DATABASE inventario RENAME TO $anterior"
  sql "ALTER DATABASE restaurando RENAME TO inventario"
  echo "✓ Base restaurada. La anterior quedó como $anterior."
  # La copia puede ser de una versión más vieja: se migra y se enciende la API.
  bash infra/desplegar.sh
}

programar() {
  command -v crontab > /dev/null || { echo "Este servidor no tiene cron: instálelo para la copia diaria."; return 0; }
  local linea="cd $(printf '%q' "$PWD") && bash infra/respaldar.sh"
  { crontab -l 2>/dev/null | grep -v '# inventario-respaldo' || true
    echo "30 2 * * * $linea >> $CARPETA/respaldo.log 2>&1 # inventario-respaldo"
    echo "30 3 1 * * $linea probar >> $CARPETA/respaldo.log 2>&1 # inventario-respaldo"
  } | crontab -
  echo "Copia diaria programada a las 2:30 a. m. (hora del servidor) y prueba el día 1 de cada mes. Resultado: $CARPETA/respaldo.log"
}

case "${1:-crear}" in
  crear) crear ;;
  listar) rclone lsl copias:base ;;
  probar) probar ;;
  restaurar) restaurar "${2:-}" ;;
  programar) programar ;;
  *) fallo "Opción desconocida: $1. Use listar, probar, restaurar o programar." ;;
esac
