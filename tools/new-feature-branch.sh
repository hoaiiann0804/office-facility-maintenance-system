#!/usr/bin/env sh
set -eu

if [ "$#" -ne 1 ]; then
  printf '%s\n' 'Usage: sh tools/new-feature-branch.sh <type/name>' >&2
  printf '%s\n' 'Examples: feat/ticket-saved-views, fix/login-rate-limit' >&2
  exit 2
fi

branch_name="$1"
case "$branch_name" in
  feat/*|fix/*|chore/*|docs/*|refactor/*|test/*|hotfix/*) ;;
  *)
    printf '%s\n' 'ERROR: branch name must start with feat/, fix/, chore/, docs/, refactor/, test/, or hotfix/.' >&2
    exit 2
    ;;
esac

repo_root="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
cd "$repo_root"

if [ -n "$(git status --porcelain)" ]; then
  printf '%s\n' 'ERROR: working tree is not clean. Commit or stash current changes before creating a new branch.' >&2
  exit 1
fi

if git show-ref --verify --quiet "refs/heads/$branch_name"; then
  printf 'ERROR: local branch already exists: %s\n' "$branch_name" >&2
  exit 1
fi

printf '%s\n' '==> Running full validation before branch creation.'
sh "$repo_root/tools/dev-check.sh"

printf '==> Validation passed. Creating branch %s\n' "$branch_name"
git switch -c "$branch_name"
