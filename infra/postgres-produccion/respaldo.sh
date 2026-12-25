#!/bin/sh
# Copia la base antes de cada actualización. Si algo falla aquí, no se migra ni se cambia la API.
# Se guardan las 10 últimas en el volumen "respaldos". NO reemplaza la copia diaria fuera del servidor.
set -eu
umask 077
bd="-h /var/run/postgresql -U inventario_admin"

if [ "$(psql $bd -d inventario -Atc "SELECT count(*) FROM pg_tables WHERE schemaname = 'public'")" = "0" ]; then
  echo "Base nueva: no hay nada que copiar."
  exit 0
fi

archivo="/respaldos/antes-de-actualizar-$(date +%Y-%m-%d-%H%M%S).dump"
rm -f /respaldos/*.parcial
pg_dump $bd --format=custom --file="$archivo.parcial" inventario
mv "$archivo.parcial" "$archivo"
ls -1 /respaldos/*.dump | sort -r | tail -n +11 | xargs -r rm --
echo "Copia lista: $archivo ($(du -h "$archivo" | cut -f1))"
