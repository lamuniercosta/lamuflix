#!/usr/bin/env bash
set -u

dotnet=false
web=false
docker=false
deploy=false

write_outputs() {
  {
    echo "dotnet=$dotnet"
    echo "web=$web"
    echo "docker=$docker"
    echo "deploy=$deploy"
  } >> "${GITHUB_OUTPUT:-/dev/stdout}"
}

fail_open() {
  dotnet=true
  web=true
  docker=true
  deploy=true
  write_outputs
  exit 0
}

classify() {
  local file="$1"
  case "$file" in
    specs/*|docs/*|.specify/*|*.md)
      ;;
    scripts/Test-DeployParity.ps1|scripts/Resolve-*.ps1)
      deploy=true
      ;;
    deploy/*)
      deploy=true
      ;;
    src/*|tests/*|*.cs|*.csproj)
      dotnet=true
      docker=true
      ;;
    web/*)
      web=true
      docker=true
      ;;
    *)
      dotnet=true
      web=true
      docker=true
      deploy=true
      ;;
  esac
}

if [ "${GITHUB_EVENT_NAME:-}" != "pull_request" ]; then
  fail_open
fi

changed=""
if [ -n "${CI_CHANGED_FILES_FILE:-}" ]; then
  if [ -f "$CI_CHANGED_FILES_FILE" ]; then
    changed="$(cat "$CI_CHANGED_FILES_FILE")"
  else
    fail_open
  fi
elif [ -n "${PR_NUMBER:-}" ] && [ -n "${GITHUB_REPOSITORY:-}" ] && command -v gh >/dev/null 2>&1; then
  if ! changed="$(gh api "repos/$GITHUB_REPOSITORY/pulls/$PR_NUMBER/files" --paginate --jq '.[].filename' 2>/dev/null)"; then
    changed=""
  fi
fi

if [ -z "$changed" ] && [ -z "${CI_CHANGED_FILES_FILE:-}" ] && [ -z "${PR_NUMBER:-}" ]; then
  if [ -n "${BASE_SHA:-}" ]; then
    git fetch --no-tags --depth=1 origin "$BASE_SHA" >/dev/null 2>&1 || true
    if ! changed="$(git diff --name-only "$BASE_SHA" HEAD 2>/dev/null)"; then
      changed=""
    fi
  fi
elif [ -z "$changed" ] && [ -n "${BASE_SHA:-}" ] && [ -z "${CI_CHANGED_FILES_FILE:-}" ]; then
  git fetch --no-tags --depth=1 origin "$BASE_SHA" >/dev/null 2>&1 || true
  if git diff --name-only "$BASE_SHA" HEAD >/dev/null 2>&1; then
    changed="$(git diff --name-only "$BASE_SHA" HEAD 2>/dev/null)"
  fi
fi

if [ -z "$changed" ]; then
  fail_open
fi

while IFS= read -r file; do
  [ -n "$file" ] || continue
  classify "$file"
done <<< "$changed"

write_outputs
