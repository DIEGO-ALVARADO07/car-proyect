<#
.SYNOPSIS
    Ejecuta los scripts de docs/database en un PostgreSQL 18 temporal y limpio
    para comprobar que no tienen errores. El contenedor se borra al terminar.
.EXAMPLE
    ./infra/scripts/validar-esquema.ps1
#>
$ErrorActionPreference = 'Stop'

$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$scripts = Join-Path $repo 'docs\database'
$nombre = "validar-esquema-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
$imagen = 'postgres:18-alpine'

docker info *> $null
if ($LASTEXITCODE -ne 0) { throw 'Docker no está en ejecución. Abre Docker Desktop y vuelve a intentar.' }

Write-Host "Iniciando PostgreSQL temporal ($imagen)..." -ForegroundColor Cyan
docker run -d --rm --name $nombre `
    -e POSTGRES_PASSWORD=validar `
    -v "${scripts}:/scripts:ro" `
    $imagen | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'No se pudo iniciar el contenedor.' }

try {
    # El servidor temporal de inicialización no escucha por TCP; se espera al definitivo.
    $listo = $false
    for ($i = 0; $i -lt 60; $i++) {
        docker exec $nombre pg_isready -h 127.0.0.1 -U postgres *> $null
        if ($LASTEXITCODE -eq 0) { $listo = $true; break }
        Start-Sleep -Seconds 1
    }
    if (-not $listo) { throw 'PostgreSQL no respondió en 60 segundos.' }

    foreach ($archivo in '01_schema.sql', '02_seguridad_rls.sql', '03_datos_iniciales.sql') {
        Write-Host "Ejecutando $archivo..." -ForegroundColor Cyan
        docker exec -e PGOPTIONS='-c client_min_messages=warning' $nombre psql -h 127.0.0.1 -U postgres -d postgres -v ON_ERROR_STOP=1 -q -f "/scripts/$archivo"
        if ($LASTEXITCODE -ne 0) { throw "Error en $archivo" }
    }

    $resumen = docker exec $nombre psql -h 127.0.0.1 -U postgres -d postgres -At -c @"
SELECT 'tablas=' || count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE'
UNION ALL SELECT 'llaves_foraneas=' || count(*) FROM information_schema.table_constraints WHERE table_schema = 'public' AND constraint_type = 'FOREIGN KEY'
UNION ALL SELECT 'tablas_con_rls=' || count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relrowsecurity
UNION ALL SELECT 'permisos=' || count(*) FROM permisos
UNION ALL SELECT 'eventos_notificacion=' || count(*) FROM eventos_notificacion;
"@
    Write-Host ''
    Write-Host 'Esquema válido:' -ForegroundColor Green
    $resumen | ForEach-Object { Write-Host "  $_" }
}
finally {
    docker stop $nombre *> $null
}
