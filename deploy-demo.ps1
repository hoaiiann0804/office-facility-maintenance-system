$ErrorActionPreference = "Stop"
$RepoRoot = $PSScriptRoot
$ComposeFile = Join-Path $RepoRoot "docker-compose.demo.yml"
$EnvFile = Join-Path $RepoRoot ".env.demo"

function Get-EnvValue {
    param([string]$Key)
    foreach ($line in Get-Content -LiteralPath $EnvFile) {
        if ($line -match '^\s*#' -or $line -match '^\s*$') { continue }
        $parts = $line -split '=', 2
        if ($parts.Count -eq 2 -and $parts[0].Trim() -eq $Key) { return $parts[1].Trim() }
    }
    return ""
}

if (-not (Test-Path -LiteralPath $EnvFile)) {
    throw "Missing .env.demo. Copy .env.demo.example and configure unique demo-only credentials first."
}

$SaPassword = Get-EnvValue "MSSQL_DEMO_SA_PASSWORD"
$DbPassword = Get-EnvValue "DEMO_DB_PASSWORD"
$DbUser = Get-EnvValue "DEMO_DB_USER"
$JwtKey = Get-EnvValue "Jwt__Key"
$ConnectionString = Get-EnvValue "ConnectionStrings__DefaultConnection"
if ([string]::IsNullOrWhiteSpace($SaPassword) -or $SaPassword.StartsWith("Replace-") -or
    [string]::IsNullOrWhiteSpace($DbPassword) -or $DbPassword.StartsWith("Replace-") -or
    [string]::IsNullOrWhiteSpace($JwtKey) -or $JwtKey.StartsWith("Replace-") -or
    [string]::IsNullOrWhiteSpace($DbUser)) {
    throw ".env.demo still has missing or placeholder demo credentials."
}
if ($JwtKey.Length -lt 32) { throw "Jwt__Key must contain at least 32 characters." }
if ($ConnectionString -notmatch 'Server=sqlserver-demo,1433;Database=InternalMaintenanceDemoDb' -or
    $ConnectionString -notmatch "User Id=$([regex]::Escape($DbUser));Password=$([regex]::Escape($DbPassword))(;|$)") {
    throw "ConnectionStrings__DefaultConnection must target the demo SQL service/database and use DEMO_DB_PASSWORD."
}

# Detect accidental reuse against the local real-stack environment without printing secrets.
$ProductionEnvFile = Join-Path $RepoRoot ".env.selfhost"
if (Test-Path -LiteralPath $ProductionEnvFile) {
    $productionValues = @{}
    foreach ($line in Get-Content -LiteralPath $ProductionEnvFile) {
        if ($line -match '^\s*#' -or $line -match '^\s*$') { continue }
        $parts = $line -split '=', 2
        if ($parts.Count -eq 2) { $productionValues[$parts[0].Trim()] = $parts[1].Trim() }
    }
    foreach ($pair in @(
        @{ Demo = $SaPassword; ProductionKey = "MSSQL_SA_PASSWORD" },
        @{ Demo = $DbPassword; ProductionKey = "APP_DB_PASSWORD" },
        @{ Demo = $JwtKey; ProductionKey = "Jwt__Key" },
        @{ Demo = (Get-EnvValue "R2__AccessKeyId"); ProductionKey = "R2__AccessKeyId" },
        @{ Demo = (Get-EnvValue "R2__SecretAccessKey"); ProductionKey = "R2__SecretAccessKey" },
        @{ Demo = (Get-EnvValue "Resend__ApiKey"); ProductionKey = "Resend__ApiKey" }
    )) {
        if (-not [string]::IsNullOrWhiteSpace($pair.Demo) -and
            $productionValues.ContainsKey($pair.ProductionKey) -and
            $pair.Demo -eq $productionValues[$pair.ProductionKey]) {
            throw "A demo secret matches production setting '$($pair.ProductionKey)'. Generate a separate value."
        }
    }
}

Write-Host "[Demo Deploy] Starting the demo-only SQL Server..." -ForegroundColor Cyan
docker compose -f $ComposeFile --env-file $EnvFile up -d sqlserver-demo
if ($LASTEXITCODE -ne 0) { throw "Could not start demo SQL Server." }

$healthy = $false
for ($i = 0; $i -lt 40; $i++) {
    if ((docker inspect -f "{{.State.Health.Status}}" imm-sqlserver-demo 2>$null) -eq "healthy") {
        $healthy = $true
        break
    }
    Start-Sleep -Seconds 3
}
if (-not $healthy) { throw "Demo SQL Server did not become healthy." }

$escapedPassword = $DbPassword.Replace("'", "''")
$escapedUser = $DbUser.Replace("'", "''").Replace("]", "]]" )
$createDatabaseSql = "IF DB_ID(N'InternalMaintenanceDemoDb') IS NULL CREATE DATABASE [InternalMaintenanceDemoDb];"
$createLoginSql = @"
IF SUSER_ID(N'$escapedUser') IS NULL
    CREATE LOGIN [$escapedUser] WITH PASSWORD = N'$escapedPassword', CHECK_POLICY = ON;
ELSE
    ALTER LOGIN [$escapedUser] WITH PASSWORD = N'$escapedPassword';
"@
$initializeUserSql = @"
USE [InternalMaintenanceDemoDb];
IF DATABASE_PRINCIPAL_ID(N'$escapedUser') IS NULL CREATE USER [$escapedUser] FOR LOGIN [$escapedUser];
ALTER ROLE db_datareader ADD MEMBER [$escapedUser];
ALTER ROLE db_datawriter ADD MEMBER [$escapedUser];
ALTER ROLE db_ddladmin ADD MEMBER [$escapedUser];
"@

docker exec imm-sqlserver-demo /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $SaPassword -C -b -Q $createDatabaseSql
if ($LASTEXITCODE -ne 0) { throw "Could not create the isolated demo database." }

docker exec imm-sqlserver-demo /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $SaPassword -C -b -Q $createLoginSql
if ($LASTEXITCODE -ne 0) { throw "Could not create the isolated demo application login." }

docker exec imm-sqlserver-demo /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $SaPassword -C -b -Q $initializeUserSql
if ($LASTEXITCODE -ne 0) { throw "Could not initialize the isolated demo database user and roles." }

Write-Host "[Demo Deploy] Building and starting the demo API and web stack..." -ForegroundColor Cyan
docker compose -f $ComposeFile --env-file $EnvFile up -d --build
if ($LASTEXITCODE -ne 0) { throw "Could not build or start the demo stack." }

$healthy = $false
for ($i = 0; $i -lt 50; $i++) {
    $apiHealth = docker inspect -f "{{.State.Health.Status}}" imm-api-demo 2>$null
    $webHealth = docker inspect -f "{{.State.Health.Status}}" imm-web-demo 2>$null
    if ($apiHealth -eq "healthy" -and $webHealth -eq "healthy") {
        $healthy = $true
        break
    }
    Start-Sleep -Seconds 3
}
if (-not $healthy) { throw "The demo stack did not pass health checks." }

$port = Get-EnvValue "DEMO_WEB_PORT"
if ([string]::IsNullOrWhiteSpace($port)) { $port = "5181" }
Write-Host "[Demo Deploy] Demo stack is healthy at http://127.0.0.1:$port" -ForegroundColor Green
Write-Host "Route the demo hostname through the reverse proxy or Cloudflare Tunnel to this loopback port." -ForegroundColor Yellow
