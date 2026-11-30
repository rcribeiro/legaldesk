# The Matter Code key keeps one separator, and the format needs one between client and number

**Status:** Proposed on 2026-11-30, for the product owner. Amends ADR-0049 §3 (the definition of `matter.code_key`) and the format rules of `docs/specs/matter-numbering.md`.

## The problem

ADR-0049 §3 defines `matter.code_key` as the Matter Code's search key **without separators**, with a unique index. With the default format `{client}/{number}` that key is not unique: Matter 7 of Client 1023 (`1023/7`) and Matter 37 of Client 102 (`102/37`) both become `10237`, so the unique index would refuse a legitimate Matter, and an exact lookup of `10237` could not tell them apart. The same happens with a format that joins `{client}` and `{number}` with nothing between them (`{client}{number:3}`: `1023` + `007` and `10230` + `07`).

## Decision

1. **`code_key`** is the Matter Code in upper case with **every run of characters other than A-Z and 0-9 written as one `/`**, none at the ends: `1023/7`, `1023-7` and `1023 . 7` all have the key `1023/7`, while `102/37` keeps `102/37`. It stays unique per Tenant and serves the exact lookup, so a code is still found whatever separator the User types (`MatterCodeFormat.Key`).
2. **The format must put a separator** (`/ - . _`) between `{client}` and `{number}` when it has both; the settings check refuses it otherwise (`format-needs-separator`). Formats without `{client}` (numbering for the whole firm) are unaffected.
3. The Matter Code **without any separator** (`10237`) is still a search term (`matter_search_term`, source `code`), not unique, so typing the digits alone keeps finding the Matter, among others if several share them.

## Consequences

- The migration that adds the column computes the key with the same rule in SQL on PostgreSQL and Oracle (`MatterCodesBackfill`).
- Legacy codes with separators inside the client code or number (rare) could still collide under the default format; the unique index would then stop the migration, which the Readiness Scan should report before the Cutover.
