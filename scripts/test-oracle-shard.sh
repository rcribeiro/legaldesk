#!/usr/bin/env bash
# Oracle test shards (ADR-0026), shared by `make test-oracle-shard` and CI so both run the same commands.
#   1  Host.Api.Tests: the classes in SHARD1_CLASSES
#   2  Host.Api.Tests: the classes in SHARD2_CLASSES
#   3  Host.Api.Tests: every other class (--filter-not-class of both lists, so new classes land here automatically)
#   4  every other test project (Pre-load into Oracle included; LEGALDESK_TEST_LEGACY=1)
#   check  fail if a class listed for shard 1 or 2 no longer exists (keeps the lists from rotting)
# Extra arguments go to `dotnet test` (for example --list-tests).
set -euo pipefail
cd "$(dirname "$0")/.."

# Balanced by recent CI timings (Host.Api.Tests took ~25 min as one shard on Oracle). Keep the lists in sync
# with reality: `check` enforces it. A class listed in neither goes to shard 3.
SHARD1_CLASSES=(
  TimeEntryApiTests BillingArrangementApiTests ExportApiTests DashboardApiTests ContactPointApiTests
)
SHARD2_CLASSES=(
  TimeWidgetsApiTests ProfileApiTests JobRunnerTests ListCsvTests MatterApiTests LocalityApiTests
  ConfigurationApiTests MatterNumberingApiTests EbillingApiTests
)
NS=LegalDesk.Host.Api.Tests

filters() { # $1 = --filter-class | --filter-not-class; then the class names
  local flag=$1; shift
  for c in "$@"; do printf '%s\n%s\n' "$flag" "$NS.$c"; done
}

shard="${1:?usage: $0 1|2|3|4|check [dotnet test args]}"
shift || true
export LEGALDESK_TEST_DATABASE=oracle

case "$shard" in
  check)
    status=0
    for c in "${SHARD1_CLASSES[@]}" "${SHARD2_CLASSES[@]}"; do
      grep -rqE "^\s*(public |internal )?(sealed |static |abstract )*(partial )?class $c\b" tests/Host.Api.Tests ||
        { echo "Shards 1 and 2 list $NS.$c but no such class exists: update scripts/test-oracle-shard.sh"; status=1; }
    done
    exit $status ;;
  1)
    "$0" check
    mapfile -t f < <(filters --filter-class "${SHARD1_CLASSES[@]}")
    exec dotnet test --project tests/Host.Api.Tests "${f[@]}" "$@" ;;
  2)
    mapfile -t f < <(filters --filter-class "${SHARD2_CLASSES[@]}")
    exec dotnet test --project tests/Host.Api.Tests "${f[@]}" "$@" ;;
  3)
    mapfile -t f < <(filters --filter-not-class "${SHARD1_CLASSES[@]}" "${SHARD2_CLASSES[@]}")
    exec dotnet test --project tests/Host.Api.Tests "${f[@]}" "$@" ;;
  4)
    export LEGALDESK_TEST_LEGACY=1
    status=0
    for p in tests/*/*.csproj; do
      d=$(dirname "$p")
      [[ "$d" == tests/Host.Api.Tests || "$d" == tests/TestSupport ]] && continue
      dotnet test --project "$d" "$@" || status=1
    done
    exit $status ;;
  *) echo "unknown shard $shard" >&2; exit 2 ;;
esac
