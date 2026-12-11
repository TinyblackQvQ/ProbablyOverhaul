#!/usr/bin/env bash
set -euo pipefail

branch_pattern='^(stable|beta)/([0-9A-Za-z._-]+)$'
branch_config=.github/game-version

read_version() {
  # Accept LF or CRLF without discarding a stray CR inside a version.
  sed 's/\r$//' "$1"
}

if [[ ${1:-} == --check-branch-config ]]; then
  case ${REF_NAME:-} in
    stable/*|beta/*) ;;
    *) exit 0 ;;
  esac
  if [[ ! "$REF_NAME" =~ $branch_pattern ]]; then
    echo "Invalid versioned branch '$REF_NAME'; expected stable/<version> or beta/<version>." >&2
    exit 1
  fi
  expected=${BASH_REMATCH[2]}
  if [[ ! -f "$branch_config" || "$(read_version "$branch_config")" != "$expected" ]]; then
    echo "Set $branch_config to '$expected' to match '$REF_NAME' before cutting feature branches." >&2
    exit 1
  fi
  printf 'Branch and %s agree: %s\n' "$branch_config" "$expected"
  exit 0
fi

if [[ ${HAS_REFS_TOKEN:-} != true ]]; then
  echo 'Missing repository secret REFS_REPO_TOKEN required for REFS_REPOSITORY.' >&2
  exit 1
fi

candidate=${REF_NAME:-}
config=$branch_config
if [[ ${EVENT_NAME:-} == pull_request ]]; then
  candidate=${BASE_REF:?Missing pull request base ref}
  config=dist/_ci_base/.github/game-version
fi

if [[ ${EVENT_NAME:-} == workflow_dispatch && -n ${INPUT_GAME_VERSION:-} ]]; then
  version=$INPUT_GAME_VERSION
  source='manual input'
elif [[ "$candidate" =~ $branch_pattern ]]; then
  version=${BASH_REMATCH[2]}
  source="branch $candidate"
elif [[ ${EVENT_NAME:-} != pull_request && ${REF_TYPE:-} == tag &&
        "$candidate" =~ \+(stable|beta)\.([0-9A-Za-z._-]+)$ ]]; then
  version=${BASH_REMATCH[2]}
  source="tag $candidate"
elif [[ "$candidate" == stable/* || "$candidate" == beta/* ]]; then
  echo "Invalid versioned branch '$candidate'; expected stable/<version> or beta/<version>." >&2
  exit 1
elif [[ -f "$config" ]]; then
  version=$(read_version "$config")
  source=$config
else
  echo "No game version for '$candidate'. Add $config on the relevant branch or select game_version when running CI manually." >&2
  exit 1
fi

if [[ ! "$version" =~ ^[0-9A-Za-z._-]+$ || "$version" == -* ]] ||
   ! git check-ref-format "refs/heads/$version"; then
  echo "Invalid game version from $source; expected one exact reference name such as 100-rev13." >&2
  exit 1
fi

printf 'Game version: %s (%s)\n' "$version" "$source"
printf 'GAME_VERSION=%s\n' "$version" >> "${GITHUB_ENV:?Missing GITHUB_ENV}"
