param(
    [string]$Tag = "",
    [switch]$NoStateUpdate
)

$ErrorActionPreference = "Stop"
$RepoRoot = $PSScriptRoot
$ComposeFile = Join-Path $RepoRoot "docker-compose.selfhost.yml"
$EnvFile = Join-Path $RepoRoot ".env.selfhost"
$LastTagFile = Join-Path $RepoRoot ".last-deployed-tag"
$CurrentTagFile = Join-Path $RepoRoot ".current-deployed-tag"
$ApiImage = "ghcr.io/hoaiiann0804/office-facility-maintenance-system-api"
$WebImage = "ghcr.io/hoaiiann0804/office-facility-maintenance-system-web"

if (-not (Test-Path $EnvFile)) { throw "Missing .env.selfhost." }
if ([string]::IsNullOrWhiteSpace($Tag) -and (Test-Path $LastTagFile)) {
    $Tag = (Get-Content $LastTagFile -Raw).Trim()
}
if ($Tag -notmatch '^([0-9a-fA-F]{40}|bootstrap-[0-9]{14})$') {
    throw "Provide -Tag with a full 40-character image SHA or the saved bootstrap rollback tag."
}
$Tag = $Tag.ToLowerInvariant()
$env:IMM_IMAGE_TAG = $Tag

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

$previousCurrent = if (Test-Path $CurrentTagFile) { (Get-Content $CurrentTagFile -Raw).Trim() } else { "" }
Write-Host "[Rollback] Switching self-host application images to $Tag..." -ForegroundColor Yellow

# SHA tag được tải công khai từ GHCR; bootstrap tag là bản image cục bộ giữ lại ở lần chuyển đổi đầu.
if ($Tag -match '^[0-9a-f]{40}$') {
    Invoke-Compose -ComposeArgs @("pull", "api-selfhost", "web-selfhost")
} else {
    foreach ($image in @($ApiImage, $WebImage)) {
        docker image inspect "${image}:$Tag" *> $null
        if ($LASTEXITCODE -ne 0) { throw "Local bootstrap image ${image}:$Tag is unavailable." }
    }
}

# Chỉ đổi image ứng dụng; database volume không rollback tự động vì EF migration có thể đổi schema.
Invoke-Compose -ComposeArgs @("up", "-d", "--no-build", "api-selfhost", "web-selfhost")
if (-not (Wait-SelfhostHealthy)) { throw "Rollback containers did not become healthy within 90 seconds." }

$webPort = "5180"
foreach ($line in Get-Content $EnvFile) {
    if ($line -match '^\s*SELFHOST_WEB_PORT\s*=\s*(.+?)\s*$') { $webPort = $matches[1]; break }
}
$httpStatus = curl.exe --fail --silent --show-error --output NUL --write-out "%{http_code}" "http://127.0.0.1:$webPort/"
if ($LASTEXITCODE -ne 0 -or $httpStatus -ne "200") { throw "Rollback web smoke check failed (HTTP $httpStatus)." }

if (-not $NoStateUpdate) {
    if (-not [string]::IsNullOrWhiteSpace($previousCurrent) -and $previousCurrent -ne $Tag) {
        Set-Content -Path $LastTagFile -Value $previousCurrent -NoNewline
    }
    Set-Content -Path $CurrentTagFile -Value $Tag -NoNewline
}

Write-Host "[Rollback] SUCCESS: $Tag is healthy on http://127.0.0.1:$webPort" -ForegroundColor Green
Write-Warning "Database was not restored automatically. If the failed release applied an incompatible EF migration, manually review the pre-deployment backup before restoring it."
