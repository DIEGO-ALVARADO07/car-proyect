#!/usr/bin/env bash
# Reúne las migraciones de todos los módulos en artifacts/migraciones.sql, para aplicarlas en producción
# desde dentro del contenedor de PostgreSQL (el administrador no entra por la red).
# Se puede aplicar varias veces: cada migración revisa antes si ya está. Necesita el .NET SDK 10.
#   bash infra/scripts/generar-sql-migraciones.sh
set -euo pipefail
cd "$(dirname "$0")/../../backend"
mkdir -p ../artifacts
salida=../artifacts/migraciones.sql
# Solo para crear el contexto: generar el SQL no se conecta a ninguna base.
export ConnectionStrings__InventarioMigraciones="Host=localhost;Database=inventario;Username=nadie"

dotnet tool restore >/dev/null
dotnet build src/Api -v q -nologo
: > "$salida"
for m in Plataforma Proveedores Catalogo Existencias Importacion Caja Ventas Cartera Compras Calendario Notificaciones; do
  echo "· $m"
  dotnet ef migrations script --idempotent --no-build --project "src/Modules/$m/Inventario.$m.Infrastructure" \
    --startup-project src/Api --context "${m}DbContext" --output "../artifacts/$m.sql" >/dev/null
  # dotnet ef escribe la marca BOM y psql no la entiende.
  sed '1s/^\xEF\xBB\xBF//' "../artifacts/$m.sql" >> "$salida"
  echo >> "$salida"
  rm "../artifacts/$m.sql"
done
echo "Listo: artifacts/migraciones.sql"
