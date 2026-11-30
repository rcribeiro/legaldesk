#!/usr/bin/env bash
# Oracle test shards (ADR-0026), shared by `make test-oracle-shard` and CI so both run the same commands.
#   1  Host.Api.Tests: the classes listed below
#   2  Host.Api.Tests: every other class (--filter-not-class, so new classes land here automatically)
#   3  every other test project (Pre-load into Oracle included; LEGALDESK_TEST_LEGACY=1)
#   check  fail if a class listed for shard 1 no longer exists (keeps the list from rotting)
# Extra arguments go to `dotnet test` (for example --list-tests).
set -euo pipefail
cd "$(dirname "$0")/.."

# About half of Host.Api.Tests by test count. Keep this list in sync with reality: `check` enforces it.
SHARD1_CLASSES=(
  TimeEntryApiTests BillingArrangementApiTests ExportApiTests DashboardApiTests TimeWidgetsApiTests
  ProfileApiTests JobRunnerTests ListCsvTests MatterApiTests LocalityApiTests ConfigurationApiTests
)
NS=LegalDesk.Host.Api.Tests

filters() { # $1 = --filter-class | --filter-not-class
  for c in "${SHARD1_CLASSES[@]}"; do printf '%s\n%s\n' "$1" "$NS.$c"; done
}

shard="${1:?usage: $0 1|2|3|check [dotnet test args]}"
shift || true
export LEGALDESK_TEST_DATABASE=oracle

case "$shard" in
  check)
    status=0
    for c in "${SHARD1_CLASSES[@]}"; do
      grep -rqE "^\s*(public |internal )?(sealed |static |abstract )*(partial )?class $c\b" tests/Host.Api.Tests ||
        { echo "Shard 1 lists $NS.$c but no such class exists: update scripts/test-oracle-shard.sh"; status=1; }
    done
    exit $status ;;
  1)
    "$0" check
    mapfile -t f < <(filters --filter-class)
    exec dotnet test --project tests/Host.Api.Tests "${f[@]}" "$@" ;;
  2)
    mapfile -t f < <(filters --filter-not-class)
    exec dotnet test --project tests/Host.Api.Tests "${f[@]}" "$@" ;;
  3)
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
