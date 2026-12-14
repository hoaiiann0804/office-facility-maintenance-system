#!/usr/bin/env sh
set -eu

repo_root="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"

printf '%s\n' '==> Backend: restore'
dotnet restore "$repo_root/InternalMaintenanceManagement.slnx"

printf '%s\n' '==> Backend: Release build'
dotnet build "$repo_root/InternalMaintenanceManagement.slnx" --configuration Release --no-restore

printf '%s\n' '==> Backend: all tests'
dotnet test "$repo_root/InternalMaintenanceManagement.slnx" --configuration Release --no-build --no-restore

if ! command -v pnpm >/dev/null 2>&1; then
  printf '%s\n' 'ERROR: pnpm is required. Install dependencies with pnpm install inside clients/.' >&2
  exit 1
fi

cd "$repo_root/clients"
if [ ! -d node_modules ]; then
  printf '%s\n' 'ERROR: clients/node_modules is missing. Run pnpm install inside clients/ first.' >&2
  exit 1
fi

printf '%s\n' '==> Frontend: tests'
pnpm exec vitest run --pool=threads --maxWorkers=1

printf '%s\n' '==> Frontend: lint'
pnpm lint

printf '%s\n' '==> Frontend: production build'
pnpm build

printf '%s\n' '==> All local validation passed.'
