$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$solution = Join-Path $repoRoot "InternalMaintenanceManagement.slnx"
$clientPath = Join-Path $repoRoot "clients"

function Invoke-CheckedCommand {
    param(
        [Parameter(Mandatory = $true)][string]$Command,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )

    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed ($LASTEXITCODE): $Command $($Arguments -join ' ')"
    }
}

Write-Host "==> Backend: restore"
Invoke-CheckedCommand "dotnet" @("restore", $solution)

Write-Host "==> Backend: Release build"
Invoke-CheckedCommand "dotnet" @("build", $solution, "--configuration", "Release", "--no-restore")

Write-Host "==> Backend: all tests"
Invoke-CheckedCommand "dotnet" @("test", $solution, "--configuration", "Release", "--no-build", "--no-restore")

if (-not (Test-Path (Join-Path $clientPath "node_modules"))) {
    throw "clients/node_modules is missing. Run 'pnpm install' inside clients/ first."
}

Push-Location $clientPath
try {
    Write-Host "==> Frontend: tests"
    Invoke-CheckedCommand "pnpm.cmd" @("exec", "vitest", "run", "--pool=threads", "--maxWorkers=1")

    Write-Host "==> Frontend: lint"
    Invoke-CheckedCommand "pnpm.cmd" @("lint")

    Write-Host "==> Frontend: production build"
    Invoke-CheckedCommand "pnpm.cmd" @("build")
}
finally {
    Pop-Location
}

Write-Host "==> All local validation passed." -ForegroundColor Green
