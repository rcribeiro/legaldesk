#!/usr/bin/env bash
# Feature Guide check (ADR-0013), first version.
#
# Convention: each Feature lives in web/src/features/<feature>/ and keeps its Feature Guide next to
# its code, in web/src/features/<feature>/guide/:
#   pt-BR.md, en.md, es.md   user documentation in the three languages (ADR-0008)
#   tour.json                the Guided Tour definition
#
# Today this checks that every Feature has a guide with all three languages and a tour.
# Still to come (tracked as open items): field help, Playwright screenshots, and failing when a
# tour step targets a UI element that no longer exists.
set -euo pipefail

cd "$(dirname "$0")/.."
features_dir="web/src/features"
required=(pt-BR.md en.md es.md tour.json)
failures=0

if [[ ! -d "$features_dir" ]]; then
  echo "Feature Guide check: no Features yet ($features_dir does not exist). OK."
  exit 0
fi

for feature in "$features_dir"/*/; do
  feature="${feature%/}"
  name="$(basename "$feature")"
  for file in "${required[@]}"; do
    if [[ ! -s "$feature/guide/$file" ]]; then
      echo "MISSING  $name: $feature/guide/$file"
      failures=$((failures + 1))
    fi
  done
done

if (( failures > 0 )); then
  echo "Feature Guide check failed: $failures missing file(s). Every Feature ships with its Feature Guide (ADR-0013)."
  exit 1
fi
echo "Feature Guide check: every Feature has its guide. OK."
