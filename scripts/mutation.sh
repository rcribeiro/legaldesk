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
  # Members left out of the score (tests/mutation/<config>.exclude): their spans, computed from the current source, added to `mutate`.
  config_file="$root/tests/mutation/$config.json"
  if [[ -f "$root/tests/mutation/$config.exclude" ]]; then
    mkdir -p "$out"
    spans="$(node "$root/scripts/mutation-spans.mjs" "$root/$dir" "$root/tests/mutation/$config.exclude")" || { rc=1; continue; }
    config_file="$out/stryker-config.json"
    jq --arg spans "$spans" '.["stryker-config"].mutate += ($spans | split("\n"))' "$root/tests/mutation/$config.json" > "$config_file"
  fi
  (cd "$root/$dir" && dotnet stryker --config-file "$config_file" --output "$out") || rc=$?
  # Stryker exits 0 when it cannot analyse the projects: no report is a failure.
  report="$out/reports/mutation-report.json"
  [[ -f "$report" ]] || { echo "mutation: $config produced no report" >&2; rc=1; continue; }
  # Per-file scores as Stryker counts them ((killed + timeout) / (those + survived + no coverage)), also on the run's summary page in CI.
  table="$(jq -r --arg config "$config" '
    def score(ms): (ms | map(select(.status == "Killed" or .status == "Timeout")) | length) as $k
      | (ms | map(select(.status == "Survived" or .status == "NoCoverage")) | length) as $s
      | if $k + $s == 0 then "n/a" else "\(($k * 1000 / ($k + $s) | round) / 10) %" end;
    "### Mutation: \($config)\n\n| File | Score | Survived | No coverage |\n| --- | --- | --- | --- |",
    (.files | to_entries | sort_by(.key)[] | .value.mutants as $m
      | "| \(.key | split("/") | last) | \(score($m)) | \($m | map(select(.status == "Survived")) | length) | \($m | map(select(.status == "NoCoverage")) | length) |"),
    "| **Total** | **\(score([.files[].mutants[]]))** | | |"' "$report")"
  echo "$table"
  if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then printf '%s\n\n' "$table" >> "$GITHUB_STEP_SUMMARY"; fi
done
exit $rc
