#!/usr/bin/env bash
# Feature Guide check (ADR-0013).
#
# Convention: each Feature lives in web/src/features/<feature>/ and keeps its Feature Guide next to
# its code, in web/src/features/<feature>/guide/:
#   pt-BR.md, en.md, es.md   user documentation in the three languages (ADR-0008)
#   tour.json                the page routes the Feature owns and their Guided Tours
#
# The checks live in web/scripts/check-feature-guides.mjs (also run by `make lint`): every Feature has its guide in
# three languages; every page route in App.tsx belongs to a Feature and has a tour; every tour step's data-tour anchor
# exists in the Feature's code; every guide link points at a real route or heading.
# Still to come: Playwright screenshots on each release.
set -euo pipefail

cd "$(dirname "$0")/.."
exec node web/scripts/check-feature-guides.mjs
