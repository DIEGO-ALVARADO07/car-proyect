#!/bin/sh
# Se ejecuta SOLO la primera vez que se crea el volumen de datos de PostgreSQL.
# Crea el usuario con el que se conecta la API: sin superusuario ni BYPASSRLS, así las
# políticas Row Level Security siempre le aplican. Las tablas y permisos los crean las
# migraciones (que corren con el usuario administrador).
set -e

if [ -z "$APP_DB_USER" ] || [ -z "$APP_DB_PASSWORD" ]; then
  echo "APP_DB_USER/APP_DB_PASSWORD no definidos: no se crea el usuario de la aplicación." >&2
  exit 0
fi

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  -v app_user="$APP_DB_USER" -v app_password="$APP_DB_PASSWORD" <<'EOSQL'
SELECT format('CREATE ROLE %I LOGIN PASSWORD %L NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS',
              :'app_user', :'app_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'app_user') \gexec
SELECT format('GRANT CONNECT ON DATABASE %I TO %I', current_database(), :'app_user') \gexec
SELECT format('GRANT USAGE ON SCHEMA public TO %I', :'app_user') \gexec
EOSQL
