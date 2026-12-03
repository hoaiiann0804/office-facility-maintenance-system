$ErrorActionPreference = "Stop"
$ResetScript = Join-Path $PSScriptRoot "reset-demo.ps1"
if (-not (Test-Path -LiteralPath $ResetScript)) { throw "Missing reset-demo.ps1." }

$TaskName = "InternalMaintenanceDemoReset"
$PowerShell = Join-Path $env:SystemRoot "System32\WindowsPowerShell\v1.0\powershell.exe"
$TaskCommand = "`"$PowerShell`" -NoProfile -ExecutionPolicy Bypass -File `"$ResetScript`" -Confirm"

Write-Host "This schedules a destructive reset of demo data daily at 03:00." -ForegroundColor Yellow
Write-Host "The task runs as the current Windows account; ensure it can access Docker when unattended." -ForegroundColor Yellow
& schtasks.exe /Create /F /SC DAILY /ST 03:00 /TN $TaskName /TR $TaskCommand /RU "$env:USERDOMAIN\$env:USERNAME" /RP "*" /RL HIGHEST
if ($LASTEXITCODE -ne 0) { throw "Could not register the scheduled demo reset task." }
Write-Host "Scheduled task '$TaskName' created. Review it in Windows Task Scheduler." -ForegroundColor Green
