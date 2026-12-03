param([switch]$Confirm)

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

if (-not $Confirm) {
    throw "This permanently discards demo activity. Rerun with -Confirm to reset only InternalMaintenanceDemoDb."
}
if (-not (Test-Path -LiteralPath $EnvFile)) { throw "Missing .env.demo." }

$SaPassword = Get-EnvValue "MSSQL_DEMO_SA_PASSWORD"
$DbUser = Get-EnvValue "DEMO_DB_USER"
if ([string]::IsNullOrWhiteSpace($SaPassword) -or [string]::IsNullOrWhiteSpace($DbUser)) {
    throw ".env.demo is missing demo SQL credentials."
}

# Resetting can recreate seeded users with the same IDs. Rotate the isolated signing key so
# previously issued stateless demo tokens cannot become valid against the freshly seeded rows.
$newJwtKey = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(64))
$envText = Get-Content -LiteralPath $EnvFile -Raw
if ($envText -notmatch '(?m)^Jwt__Key=') { throw ".env.demo must define Jwt__Key." }
$envText = [regex]::Replace($envText, '(?m)^Jwt__Key=.*$', "Jwt__Key=$newJwtKey")
Set-Content -LiteralPath $EnvFile -Value $envText -NoNewline -Encoding utf8

docker compose -f $ComposeFile --env-file $EnvFile stop api-demo
if ($LASTEXITCODE -ne 0) { throw "Could not stop demo API before reset." }

$escapedUser = $DbUser.Replace("'", "''").Replace("]", "]]" )
$resetSql = @"
IF DB_ID(N'InternalMaintenanceDemoDb') IS NOT NULL
BEGIN
    ALTER DATABASE [InternalMaintenanceDemoDb] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [InternalMaintenanceDemoDb];
END;
CREATE DATABASE [InternalMaintenanceDemoDb];
USE [InternalMaintenanceDemoDb];
CREATE USER [$escapedUser] FOR LOGIN [$escapedUser];
ALTER ROLE db_datareader ADD MEMBER [$escapedUser];
ALTER ROLE db_datawriter ADD MEMBER [$escapedUser];
ALTER ROLE db_ddladmin ADD MEMBER [$escapedUser];
"@

docker exec imm-sqlserver-demo /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $SaPassword -C -b -Q $resetSql
if ($LASTEXITCODE -ne 0) { throw "Could not reset the isolated demo database." }

docker compose -f $ComposeFile --env-file $EnvFile up -d --force-recreate api-demo
if ($LASTEXITCODE -ne 0) { throw "Could not restart demo API after database reset." }

$healthy = $false
for ($i = 0; $i -lt 50; $i++) {
    if ((docker inspect -f "{{.State.Health.Status}}" imm-api-demo 2>$null) -eq "healthy") {
        $healthy = $true
        break
    }
    Start-Sleep -Seconds 3
}
if (-not $healthy) { throw "Demo API did not become healthy after re-seeding." }
Write-Host "[Demo Reset] Demo database was recreated and demo fixtures were seeded." -ForegroundColor Green
