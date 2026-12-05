#!/usr/bin/env bash
# Scoped mutation testing of the pure money code (docs/testing/mutation.md): Stryker.NET mutates only the files listed
# in tests/mutation/*.json and runs only the pure test classes named there, with no database (LEGALDESK_TEST_DATABASE=none).
# Usage: scripts/mutation.sh [billing|durations ...]   (default: all). Reports: artifacts/mutation/<config>/reports.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
export LEGALDESK_TEST_DATABASE=none
declare -A project=([billing]=src/Modules/Billing [durations]=src/Modules/TimeExpense.Contracts)
configs=("$@")
[[ ${#configs[@]} -eq 0 ]] && configs=(billing durations)
dotnet tool restore >/dev/null
rc=0
for config in "${configs[@]}"; do
  dir="${project[$config]:?unknown config $config (billing, durations)}"
  out="$root/artifacts/mutation/$config"
  rm -rf "$out"
  echo "mutation: $config"
  (cd "$root/$dir" && dotnet stryker --config-file "$root/tests/mutation/$config.json" --output "$out") || rc=$?
  # Stryker exits 0 when it cannot analyse the projects: no report is a failure.
  [[ -f "$out/reports/mutation-report.json" ]] || { echo "mutation: $config produced no report" >&2; rc=1; }
done
exit $rc
