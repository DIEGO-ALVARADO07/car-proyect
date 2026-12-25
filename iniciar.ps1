<#
.SYNOPSIS
    Un solo comando para trabajar en este computador: enciende la base de datos, la pone al día y
    arranca la API y la web, cada una en su ventana.
.DESCRIPTION
    La primera vez también crea infra/.env y los secretos que falten, con contraseñas al azar. Nunca
    cambia los que ya existen. Se puede repetir cada vez que se descarguen cambios (git pull).
    Para detener: cerrar las dos ventanas. La base de datos queda encendida; se apaga con
    docker compose -f infra/docker-compose.yml stop
.PARAMETER SoloPreparar
    Deja todo listo (base de datos, migraciones y paquetes) sin arrancar la API ni la web.
.EXAMPLE
    ./iniciar.ps1
#>
param([switch]$SoloPreparar)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$api = 'backend/src/Api'
$compose = 'infra/docker-compose.yml'

function Write-Paso([string]$texto) { Write-Host "`n> $texto" -ForegroundColor Cyan }
function Assert-Exito([string]$mensaje) { if ($LASTEXITCODE -ne 0) { throw $mensaje } }
# Lo que un programa escribe en la salida de errores no detiene el script: decide su código de salida.
function Test-Comando([scriptblock]$comando) {
    $anterior = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try { & $comando *> $null; return $LASTEXITCODE -eq 0 } catch { return $false } finally { $ErrorActionPreference = $anterior }
}
function Test-Puerto([int]$puerto) { return [bool](Get-NetTCPConnection -State Listen -LocalPort $puerto -ErrorAction SilentlyContinue) }
function New-Clave([int]$bytes = 24) {
    $datos = New-Object byte[] $bytes
    $azar = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $azar.GetBytes($datos) } finally { $azar.Dispose() }
    return -join ($datos | ForEach-Object { $_.ToString('x2') })
}

try {
    # ---------- 1. Programas ----------
    Write-Paso 'Revisando los programas'
    foreach ($p in @(@('docker', 'Docker Desktop'), @('dotnet', '.NET SDK 10'), @('npm', 'Node.js 24'))) {
        if (-not (Get-Command $p[0] -ErrorAction SilentlyContinue)) {
            throw "Falta $($p[1]). Instálelo, abra una terminal nueva y repita (docs/manuales/01-instalacion-y-ejecucion.md)."
        }
    }
    foreach ($p in @(@(5089, 'La API'), @(4200, 'La web'))) {
        if (Test-Puerto $p[0]) { throw "$($p[1]) ya está corriendo (puerto $($p[0])). Cierre su ventana y repita." }
    }
    if (-not (Test-Comando { docker info })) {
        $escritorio = Join-Path $env:ProgramFiles 'Docker\Docker\Docker Desktop.exe'
        if (-not (Test-Path $escritorio)) { throw 'Docker no está encendido. Ábralo y repita.' }
        Write-Host 'Encendiendo Docker Desktop (puede tardar un par de minutos)...'
        Start-Process $escritorio
        $limite = (Get-Date).AddMinutes(4)
        while (-not (Test-Comando { docker info })) {
            if ((Get-Date) -gt $limite) { throw 'Docker no encendió. Revise su ventana y repita.' }
            Start-Sleep -Seconds 3
        }
    }

    # ---------- 2. Contraseñas (solo la primera vez) ----------
    if (-not (Test-Path 'infra/.env')) {
        if (Test-Comando { docker volume inspect inventario_pgdata }) {
            throw 'Falta infra/.env, pero la base de datos ya existe con otras contraseñas. Recupere ese archivo, o borre la base (se pierden los datos) como dice el manual de instalación, sección 9.'
        }
        Write-Paso 'Creando infra/.env con contraseñas al azar'
        $texto = [System.IO.File]::ReadAllText("$PWD/infra/.env.example")
        $texto = $texto.Replace('cambiar_esta_clave_local', (New-Clave)).Replace('cambiar_esta_otra_clave_local', (New-Clave))
        [System.IO.File]::WriteAllText("$PWD/infra/.env", $texto)
    }
    $env_bd = @{}
    foreach ($linea in Get-Content 'infra/.env' -Encoding UTF8) {
        if ($linea -match '^\s*([A-Z_]+)\s*=\s*(.*?)\s*$') { $env_bd[$Matches[1]] = $Matches[2] }
    }
    $puerto = if ($env_bd.POSTGRES_PORT) { $env_bd.POSTGRES_PORT } else { '5432' }
    $base = "Host=localhost;Port=$puerto;Database=$($env_bd.POSTGRES_DB)"

    $guardados = @(dotnet user-secrets list --project $api | ForEach-Object { ($_ -split ' = ', 2)[0] })
    Assert-Exito 'No se pudieron leer los secretos de la API.'
    $secretos = [ordered]@{
        'ConnectionStrings:InventarioMigraciones' = "$base;Username=$($env_bd.POSTGRES_USER);Password=$($env_bd.POSTGRES_PASSWORD)"
        'ConnectionStrings:Inventario'            = "$base;Username=$($env_bd.APP_DB_USER);Password=$($env_bd.APP_DB_PASSWORD)"
        'Jwt:SigningKey'                          = New-Clave 32
        'SuperAdmin:Email'                        = 'superadmin@inventario.test'
        'SuperAdmin:Password'                     = 'Sa1' + (New-Clave 8)
    }
    $faltan = @($secretos.Keys | Where-Object { $guardados -notcontains $_ })
    if ($faltan.Count -gt 0) {
        Write-Paso "Guardando los secretos que faltan: $($faltan -join ', ')"
        foreach ($clave in $faltan) {
            dotnet user-secrets set $clave $secretos[$clave] --project $api | Out-Null
            Assert-Exito "No se pudo guardar el secreto $clave."
        }
    }

    # ---------- 3. Base de datos ----------
    Write-Paso 'Encendiendo la base de datos'
    docker compose -f $compose up -d --wait
    Assert-Exito 'La base de datos no encendió.'

    Write-Paso 'Compilando la API y poniendo la base de datos al día'
    dotnet build $api -v q -nologo -m:4 -nodeReuse:false
    Assert-Exito 'La API no compila.'
    dotnet run --project $api --no-build --no-launch-profile -- migrar
    Assert-Exito 'Las migraciones fallaron: no se arrancó nada.'

    # ---------- 4. Web ----------
    # npm deja node_modules/.package-lock.json al instalar: si el del repositorio es más nuevo, faltan paquetes.
    $instalado = 'frontend/node_modules/.package-lock.json'
    if (-not (Test-Path $instalado) -or (Get-Item 'frontend/package-lock.json').LastWriteTime -gt (Get-Item $instalado).LastWriteTime) {
        Write-Paso 'Instalando los paquetes de la web'
        Push-Location frontend
        try { npm install --no-audit --no-fund; Assert-Exito 'No se pudieron instalar los paquetes de la web.' } finally { Pop-Location }
        (Get-Item $instalado).LastWriteTime = Get-Date
    }

    if ($SoloPreparar) { Write-Host "`nTodo listo. Para arrancar: ./iniciar.ps1" -ForegroundColor Green; exit 0 }

    # ---------- 5. API y web ----------
    Write-Paso 'Arrancando la API y la web, cada una en su ventana'
    Start-Process powershell -ArgumentList '-NoExit', '-NoProfile', '-Command', "`$Host.UI.RawUI.WindowTitle = 'Inventario - API'; dotnet run --project $api --no-build --launch-profile http" -WorkingDirectory $PSScriptRoot
    Start-Process powershell -ArgumentList '-NoExit', '-NoProfile', '-Command', "`$Host.UI.RawUI.WindowTitle = 'Inventario - Web'; npm.cmd start" -WorkingDirectory (Join-Path $PSScriptRoot 'frontend')
    $limite = (Get-Date).AddMinutes(3)
    while (-not ((Test-Puerto 5089) -and (Test-Puerto 4200))) {
        if ((Get-Date) -gt $limite) { throw 'La API o la web no arrancó en 3 minutos. Revise los mensajes de sus ventanas.' }
        Start-Sleep -Seconds 1
    }
    Write-Host "`nListo: http://localhost:4200" -ForegroundColor Green
    Write-Host 'Para detener, cierre las ventanas "Inventario - API" e "Inventario - Web".'
    if ($faltan -contains 'SuperAdmin:Password') { Write-Host "Usuario y contraseña del Super Admin: dotnet user-secrets list --project $api" }
    Start-Process 'http://localhost:4200'
}
catch {
    Write-Host "`n$($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
