param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-fA-F]{40}$')]
    [string]$Tag
)

$ErrorActionPreference = "Stop"
$RepoRoot = $PSScriptRoot
$ComposeFile = Join-Path $RepoRoot "docker-compose.selfhost.yml"
$EnvFile = Join-Path $RepoRoot ".env.selfhost"
$LastTagFile = Join-Path $RepoRoot ".last-deployed-tag"
$CurrentTagFile = Join-Path $RepoRoot ".current-deployed-tag"
$ApiImage = "ghcr.io/hoaiiann0804/office-facility-maintenance-system-api"
$WebImage = "ghcr.io/hoaiiann0804/office-facility-maintenance-system-web"
$Tag = $Tag.ToLowerInvariant()

function Get-EnvValue {
    param([string]$Path, [string]$Key, [string]$Default = "")
    foreach ($line in Get-Content $Path) {
        if ($line -match '^\s*#' -or $line -match '^\s*$') { continue }
        $parts = $line -split '=', 2
        if ($parts.Count -eq 2 -and $parts[0].Trim() -eq $Key) { return $parts[1].Trim() }
    }
    return $Default
}

function Invoke-Compose {
    param([string[]]$ComposeArgs)
    & docker compose -f $ComposeFile --env-file $EnvFile @ComposeArgs
    if ($LASTEXITCODE -ne 0) { throw "docker compose $($ComposeArgs -join ' ') failed." }
}

function Wait-SelfhostHealthy {
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        $apiHealth = docker inspect -f "{{.State.Health.Status}}" imm-api-selfhost 2>$null
        $webHealth = docker inspect -f "{{.State.Health.Status}}" imm-web-selfhost 2>$null
        if ($apiHealth -eq "healthy" -and $webHealth -eq "healthy") { return $true }
        Start-Sleep -Seconds 3
    }
    return $false
}

if (-not (Test-Path $EnvFile)) {
    throw "Missing .env.selfhost. Copy .env.selfhost.example and fill in the host-specific secrets first."
}

# Chỉ deploy từ main đã đồng bộ với origin/main. Các file chưa commit không được đưa vào
# image self-host: script vẫn pull đúng API/web image theo SHA đã publish trên GHCR.
$branch = (git -C $RepoRoot rev-parse --abbrev-ref HEAD).Trim()
if ($branch -ne "main") { throw "Deploy must run from main (current branch: $branch)." }
$dirty = git -C $RepoRoot status --porcelain
if (-not [string]::IsNullOrWhiteSpace($dirty)) {
    Write-Warning "Working tree has uncommitted changes. They will not be included in the immutable GHCR images selected by -Tag. The deploy script and Compose configuration are read from this checkout."
}

Write-Host "[Deploy] Fetching main to verify the selected release..." -ForegroundColor Cyan
git -C $RepoRoot fetch origin main
if ($LASTEXITCODE -ne 0) { throw "git fetch origin main failed." }
$localHead = (git -C $RepoRoot rev-parse HEAD).Trim()
$originHead = (git -C $RepoRoot rev-parse origin/main).Trim()
if ($localHead -ne $originHead) {
    throw "This checkout is not at origin/main. Run 'git pull --ff-only origin main' and retry."
}
git -C $RepoRoot merge-base --is-ancestor $Tag origin/main
if ($LASTEXITCODE -ne 0) { throw "Selected image tag is not a commit contained in origin/main." }

# Compose nội suy IMM_IMAGE_TAG trên toàn bộ file, kể cả khi chỉ thao tác SQL.
$env:IMM_IMAGE_TAG = $Tag
$PrevTag = if (Test-Path $CurrentTagFile) { (Get-Content $CurrentTagFile -Raw).Trim() } else { "" }
if (-not [string]::IsNullOrWhiteSpace($PrevTag) -and $PrevTag -notmatch '^([0-9a-fA-F]{40}|bootstrap-[0-9]{14})$') {
    # SHA rút gọn trong state file cũ có thể vẫn trỏ tới image release đã lưu cục bộ.
    $LegacyRollbackTag = if (Test-Path $LastTagFile) { (Get-Content $LastTagFile -Raw).Trim() } else { "" }
    $PrevTag = ""
}

# Lần chuyển từ image local sang GHCR cần giữ một image rollback trước khi thay container.
if ([string]::IsNullOrWhiteSpace($PrevTag)) {
    $PrevTag = "bootstrap-$(Get-Date -Format 'yyyyMMddHHmmss')"
    $services = @(
        @{ Container = "imm-api-selfhost"; LegacyImage = "imm-api"; Image = $ApiImage },
        @{ Container = "imm-web-selfhost"; LegacyImage = "imm-web"; Image = $WebImage }
    )

    # Khi Docker đã xóa image ID của container đang chạy, dùng cặp image SHA đã lưu ở lần deploy trước.
    $canUsePreviousRelease = $LegacyRollbackTag -match '^[0-9a-fA-F]{7,40}$'
    if ($canUsePreviousRelease) {
        foreach ($service in $services) {
            docker image inspect "$($service.LegacyImage):$LegacyRollbackTag" *> $null
            if ($LASTEXITCODE -ne 0) { $canUsePreviousRelease = $false; break }
        }
    }

    if ($canUsePreviousRelease) {
        Write-Warning "The running image record is unavailable. The bootstrap rollback will use the saved previous release $LegacyRollbackTag, not the current container image."
        foreach ($service in $services) {
            docker image tag "$($service.LegacyImage):$LegacyRollbackTag" "$($service.Image):$PrevTag"
            if ($LASTEXITCODE -ne 0) { throw "Could not retain the saved rollback image for $($service.Container)." }
        }
    } else {
        foreach ($service in $services) {
            $imageId = docker inspect -f "{{.Image}}" $service.Container 2>$null
            if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($imageId)) {
                throw "Cannot inspect the running image for $($service.Container); deployment stopped before changing containers."
            }

            # Chỉ tag Config.Image khi nó thực sự resolve về cùng image ID mà container đang chạy.
            $configuredImage = docker inspect -f "{{.Config.Image}}" $service.Container 2>$null
            $configuredImageId = docker image inspect -f "{{.Id}}" $configuredImage 2>$null
            if ($LASTEXITCODE -ne 0 -or $configuredImageId -ne $imageId) {
                throw "The image used by $($service.Container) is missing locally, and no saved previous release is available. Do not use $configuredImage as a rollback image because it does not match the running container. Deployment stopped before changing containers."
            }

            docker image tag $imageId "$($service.Image):$PrevTag"
            if ($LASTEXITCODE -ne 0) { throw "Could not retain the running image for rollback ($($service.Container))." }
        }
    }
}

# Khởi động SQL hiện hữu và giữ nguyên named volume; API có thể áp dụng EF migration lúc startup.
Write-Host "[Deploy] Ensuring self-host SQL Server is healthy..." -ForegroundColor Cyan
Invoke-Compose -ComposeArgs @("up", "-d", "sqlserver-selfhost")
for ($attempt = 0; $attempt -lt 30; $attempt++) {
    $sqlHealth = docker inspect -f "{{.State.Health.Status}}" imm-sqlserver-selfhost 2>$null
    if ($sqlHealth -eq "healthy") { break }
    Start-Sleep -Seconds 3
}
if ((docker inspect -f "{{.State.Health.Status}}" imm-sqlserver-selfhost 2>$null) -ne "healthy") {
    throw "sqlserver-selfhost did not become healthy."
}

# Lưu snapshot trước khi đổi phiên bản ứng dụng; script không tự restore DB khi rollback code.
$BackupDir = (Get-EnvValue -Path $EnvFile -Key "BACKUP_DIR" -Default "C:\ImmBackups") -replace '/', '\'
New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
$SaPassword = Get-EnvValue -Path $EnvFile -Key "MSSQL_SA_PASSWORD"
$AppDbUser = Get-EnvValue -Path $EnvFile -Key "APP_DB_USER" -Default "imm_app"
$AppDbPassword = Get-EnvValue -Path $EnvFile -Key "APP_DB_PASSWORD"
if ([string]::IsNullOrWhiteSpace($SaPassword) -or [string]::IsNullOrWhiteSpace($AppDbPassword)) {
    throw "MSSQL_SA_PASSWORD and APP_DB_PASSWORD must be set in .env.selfhost."
}
$SqlUserNameLiteral = $AppDbUser.Replace("'", "''")
$SqlPasswordLiteral = $AppDbPassword.Replace("'", "''")
$SqlUserIdentifier = $AppDbUser.Replace("]", "]]")

# Bảo đảm database và app login tồn tại trên lần cài mới, nhưng không thay đổi dữ liệu đang có.
$initBatch1 = @"
IF DB_ID(N'InternalMaintenanceDb') IS NULL
BEGIN
    CREATE DATABASE [InternalMaintenanceDb];
END;
ALTER DATABASE [InternalMaintenanceDb] SET RECOVERY SIMPLE;
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'$SqlUserNameLiteral')
BEGIN
    CREATE LOGIN [$SqlUserIdentifier] WITH PASSWORD = N'$SqlPasswordLiteral', CHECK_POLICY = ON;
END;
"@
docker exec imm-sqlserver-selfhost /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $SaPassword -C -b -Q $initBatch1
if ($LASTEXITCODE -ne 0) { throw "Could not ensure the self-host database and application login." }

$initBatch2 = @"
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'$SqlUserNameLiteral')
BEGIN
    CREATE USER [$SqlUserIdentifier] FOR LOGIN [$SqlUserIdentifier];
END;
ALTER ROLE db_datareader ADD MEMBER [$SqlUserIdentifier];
ALTER ROLE db_datawriter ADD MEMBER [$SqlUserIdentifier];
ALTER ROLE db_ddladmin ADD MEMBER [$SqlUserIdentifier];
"@
docker exec imm-sqlserver-selfhost /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $SaPassword -d InternalMaintenanceDb -C -b -Q $initBatch2
if ($LASTEXITCODE -ne 0) { throw "Could not ensure the self-host application database user." }

$tableCount = docker exec imm-sqlserver-selfhost /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $SaPassword -C -h -1 -W -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM [InternalMaintenanceDb].sys.tables;"
if ($LASTEXITCODE -ne 0) { throw "Could not inspect the self-host database before deployment." }
if ([int]($tableCount.Trim()) -gt 0) {
    & (Join-Path $RepoRoot "backup-selfhost.ps1")
    if ($LASTEXITCODE -ne 0) { throw "Pre-deployment database backup failed." }
} else {
    Write-Host "[Deploy] Database has no tables; skipping the pre-deployment backup." -ForegroundColor DarkGray
}

# Image được build/test ở GitHub, host chỉ pull đúng SHA đã được người vận hành chọn.
Write-Host "[Deploy] Pulling API and web images for $Tag..." -ForegroundColor Cyan
Invoke-Compose -ComposeArgs @("pull", "api-selfhost", "web-selfhost")

try {
    Write-Host "[Deploy] Starting self-host API and web containers..." -ForegroundColor Cyan
    Invoke-Compose -ComposeArgs @("up", "-d", "--no-build", "api-selfhost", "web-selfhost")

    if (-not (Wait-SelfhostHealthy)) { throw "API or web container did not become healthy within 90 seconds." }
    $webPort = Get-EnvValue -Path $EnvFile -Key "SELFHOST_WEB_PORT" -Default "5180"
    $httpStatus = curl.exe --fail --silent --show-error --output NUL --write-out "%{http_code}" "http://127.0.0.1:$webPort/"
    if ($LASTEXITCODE -ne 0 -or $httpStatus -ne "200") { throw "Self-host web smoke check failed (HTTP $httpStatus)." }
}
catch {
    Write-Warning "Deployment failed. Restoring the previous application images ($PrevTag)..."
    try {
        & (Join-Path $RepoRoot "rollback-selfhost.ps1") -Tag $PrevTag -NoStateUpdate
        if ($LASTEXITCODE -ne 0) { Write-Warning "Automatic application rollback did not complete successfully." }
    }
    catch { Write-Warning "Automatic application rollback failed: $($_.Exception.Message)" }
    throw
}

if (-not [string]::IsNullOrWhiteSpace($PrevTag) -and $PrevTag -ne $Tag) {
    Set-Content -Path $LastTagFile -Value $PrevTag -NoNewline
}
Set-Content -Path $CurrentTagFile -Value $Tag -NoNewline

# Chỉ giữ image đang chạy và một mốc rollback cho mỗi service để kiểm soát dung lượng host.
foreach ($image in @($ApiImage, $WebImage)) {
    $imageTags = docker image ls $image --format "{{.Tag}}"
    foreach ($oldTag in $imageTags) {
        if ($oldTag -and $oldTag -ne $Tag -and $oldTag -ne $PrevTag -and ($oldTag -match '^[0-9a-f]{40}$' -or $oldTag -match '^bootstrap-[0-9]{14}$')) {
            docker image rm "${image}:$oldTag" 2>$null | Out-Null
        }
    }
}

$webPort = Get-EnvValue -Path $EnvFile -Key "SELFHOST_WEB_PORT" -Default "5180"
Write-Host "[Deploy] SUCCESS: $Tag is serving on http://127.0.0.1:$webPort" -ForegroundColor Green
docker system df
