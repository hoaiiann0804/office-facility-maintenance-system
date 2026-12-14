param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$BranchName
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Set-Location $repoRoot

if ($BranchName -notmatch '^(feat|fix|chore|docs|refactor|test|hotfix)/[A-Za-z0-9._/-]+$') {
    throw "Branch name must start with feat/, fix/, chore/, docs/, refactor/, test/, or hotfix/."
}

$workingChanges = & git status --porcelain
if ($LASTEXITCODE -ne 0) { throw "Could not read Git working tree status." }
if ($workingChanges) {
    throw "Working tree is not clean. Commit or stash current changes before creating a branch."
}

& git show-ref --verify --quiet "refs/heads/$BranchName"
if ($LASTEXITCODE -eq 0) { throw "Local branch already exists: $BranchName" }

Write-Host "==> Running full validation before branch creation."
& (Join-Path $PSScriptRoot "dev-check.ps1")
if ($LASTEXITCODE -ne 0) { throw "Validation failed; branch was not created." }

Write-Host "==> Validation passed. Creating branch $BranchName"
& git switch -c $BranchName
if ($LASTEXITCODE -ne 0) { throw "Validation passed, but Git could not create branch $BranchName." }
