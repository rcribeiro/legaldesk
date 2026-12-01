#!/usr/bin/env bash
# One command for the Pre-load (ADR-0017): `make preload-check` (dry run = Readiness Scan) or `make preload` (load).
# `make legacy-structure OBJECTS="A,OWNER.B"` (mode `structure`) prints the code and DDL of named objects, never rows.
# `make legacy-settings KEYS="SUGVENCNAC,LD_BACKOFFICE"` (mode `settings`) prints named preferences as aggregates: the global
# value and how many exceptions (per Client, Profile, User, screen) hold each value, never which ones.
# Reads the legacy connection from .env.legacy (git-ignored), runs the migration tool in the dev container against the
# local database, saves the report in migration-reports/ and prints only counts and codes (ADR-0025).
set -euo pipefail
cd "$(dirname "$0")/.."
mode="${1:-check}"
objects="${2:-}"
if [[ $mode == structure && -z "$objects" ]]; then
  echo 'Name the objects: make legacy-structure OBJECTS="SSJR.CAD_PK_HISTORICO,FAT_CORRECAOINDICE"'
  exit 1
fi
if [[ $mode == settings && -z "$objects" ]]; then
  echo 'Name the preferences: make legacy-settings KEYS="SUGVENCNAC,SUGVENCINTER,LD_BACKOFFICE"'
  exit 1
fi

if [[ ! -f .env.legacy ]]; then
  cp .env.legacy.example .env.legacy
  echo "Created .env.legacy. Open it, fill in the Oracle host, service, user and password, save, and run this again."
  exit 1
fi
# Read KEY=value lines literally (no shell expansion), so passwords with $, spaces or quotes work as typed.
while IFS= read -r line || [[ -n "$line" ]]; do
  line="${line%$'\r'}"
  [[ "$line" =~ ^[[:space:]]*(#|$) ]] && continue
  key="${line%%=*}"; value="${line#*=}"
  [[ "$key" =~ ^(LEGACY_[A-Z_]+|PRELOAD_[A-Z_]+)$ ]] && printf -v "$key" '%s' "$value"
done < .env.legacy
missing=()
for v in LEGACY_DB_HOST LEGACY_DB_SERVICE LEGACY_DB_USER LEGACY_DB_PASSWORD; do [[ -n "${!v:-}" ]] || missing+=("$v"); done
if (( ${#missing[@]} )); then
  echo "Fill in .env.legacy first: ${missing[*]}"
  exit 1
fi

if [[ $mode != structure && $mode != settings ]]; then # these commands need only the dev container, not the stack
  echo "Starting the local stack (if needed)…"
  make -s up >/dev/null 2>&1 || { echo "Could not start the local stack. Is Docker Desktop running? Try: make up"; exit 1; }
fi

container=$(docker ps -q --filter "label=devcontainer.local_folder=$PWD" | head -n1)
if [[ -z "$container" ]]; then
  echo "Starting the dev container (first time takes a few minutes)…"
  devcontainer up --workspace-folder . >/dev/null 2>&1
  container=$(docker ps -q --filter "label=devcontainer.local_folder=$PWD" | head -n1)
fi

if [[ -z "$container" ]]; then
  echo "Could not start the dev container. Open the folder in VS Code (\"Reopen in Container\") once, then run this again."
  exit 1
fi
services_host=$(docker exec "$container" printenv LEGALDESK_SERVICES_HOST 2>/dev/null || true)

# Short Windows/intranet names (e.g. SERVER-01) often resolve on this machine but not inside the container, which uses
# Docker's DNS. Then use the full name this machine resolves (or its address).
legacy_host="$LEGACY_DB_HOST"
if ! docker exec "$container" getent hosts "$legacy_host" >/dev/null 2>&1; then
  read -r host_ip host_fqdn _ < <(getent hosts "$legacy_host" || true)
  if [[ -n "${host_fqdn:-}" ]] && docker exec "$container" getent hosts "$host_fqdn" >/dev/null 2>&1; then
    legacy_host="$host_fqdn"
  elif [[ -n "${host_ip:-}" ]]; then
    legacy_host="$host_ip"
  fi
  if [[ "$legacy_host" != "$LEGACY_DB_HOST" ]]; then
    echo "Using $legacy_host for $LEGACY_DB_HOST (the dev container cannot resolve the short name)."
  fi
fi

mkdir -p migration-reports
if [[ $mode == structure ]]; then
  # Code and DDL only: the tool reads Oracle's dictionary views (ALL_SOURCE, ALL_VIEWS, ALL_TAB_COLUMNS…), never table rows.
  report="migration-reports/structure-$(date +%Y%m%d-%H%M%S).txt"
  docker exec -u ubuntu -w "$PWD" \
    -e LEGACY_CONNECTION="User Id=${LEGACY_DB_USER};Password=${LEGACY_DB_PASSWORD};Data Source=${legacy_host}:${LEGACY_DB_PORT:-1521}/${LEGACY_DB_SERVICE}" \
    -e Logging__LogLevel__Default=Error \
    "$container" bash -c 'out=/tmp/legaldesk-preload; dotnet build src/Host.Migration -v q -nologo --artifacts-path $out > $out.log 2>&1 || { grep -E "error" $out.log | sort -u | head -5; echo "The migration tool did not build (see above)."; exit 1; }; dotnet $out/bin/Host.Migration/debug/LegalDesk.Host.Migration.dll structure --objects "$0" --output "$1" 2>&1 | grep -v -E "^   at |^--- End of stack|^https://docs.oracle"' \
    "$objects" "$PWD/$report" || true
  if [[ ! -s "$report" ]]; then
    echo "→ Nothing was written. Paste the lines above into the chat (they contain no data from the copy)."
    exit 1
  fi
  echo
  echo "Saved: $report (code and structure only, no rows: safe to share)."
  exit 0
fi
if [[ $mode == settings ]]; then
  # Aggregates only: read-only SELECTs with GROUP BY on the preference tables (LegacySettings.cs), never codes or names.
  report="migration-reports/settings-$(date +%Y%m%d-%H%M%S).txt"
  docker exec -u ubuntu -w "$PWD" \
    -e LEGACY_CONNECTION="User Id=${LEGACY_DB_USER};Password=${LEGACY_DB_PASSWORD};Data Source=${legacy_host}:${LEGACY_DB_PORT:-1521}/${LEGACY_DB_SERVICE}" \
    -e Logging__LogLevel__Default=Error \
    "$container" bash -c 'out=/tmp/legaldesk-preload; dotnet build src/Host.Migration -v q -nologo --artifacts-path $out > $out.log 2>&1 || { grep -E "error" $out.log | sort -u | head -5; echo "The migration tool did not build (see above)."; exit 1; }; dotnet $out/bin/Host.Migration/debug/LegalDesk.Host.Migration.dll settings --keys "$0" --legacy-schema "$1" --output "$2" > /dev/null 2>$out.err || { grep -v -E "^   at |^--- End of stack|^https://docs.oracle" $out.err | grep -o -E "ORA-[0-9]{5}[^.]*" | sort -u | head -5; exit 1; }' \
    "$objects" "${LEGACY_SCHEMA:-LDESK}" "$PWD/$report" || true
  if [[ ! -s "$report" ]]; then
    echo "→ Nothing was written. Paste the lines above into the chat (they contain no data from the copy)."
    exit 1
  fi
  # Second guard, as for the Pre-load report: refuse to show anything that looks like a CPF, CNPJ or e-mail address.
  if grep -Eq '[0-9]{3}\.[0-9]{3}\.[0-9]{3}-[0-9]{2}|[0-9A-Z]{2}\.[0-9A-Z]{3}\.[0-9A-Z]{3}/[0-9A-Z]{4}-[0-9]{2}|[^" ]+@[^" ]+\.[a-z]{2,}' "$report"; then
    echo "The report contains something that looks like personal data; it was not printed. Keep it local and tell Claude."
    exit 1
  fi
  cat "$report"
  echo
  echo "Saved: $report (values and counts only, no Client, User or Profile codes: safe to share)."
  exit 0
fi
report="migration-reports/$( [[ $mode == check ]] && echo readiness || echo preload )-$(date +%Y%m%d-%H%M%S).json"
details="${report%.json}-details.csv"
flags=(--details "$PWD/$details"); [[ $mode == check ]] && flags+=(--dry-run)
log=$(mktemp); trap 'rm -f "$log"' EXIT
# Only the local database login comes from .env.local (it also holds the local legacy container's password, which must
# not override the one in .env.legacy).
pg_user=$(grep -E '^POSTGRES_USER=' .env.local | cut -d= -f2-)
pg_password=$(grep -E '^POSTGRES_PASSWORD=' .env.local | cut -d= -f2-)
s3_bucket=$(grep -E '^S3_BUCKET=' .env.local | cut -d= -f2-)
s3_access_key=$(grep -E '^S3_ACCESS_KEY=' .env.local | cut -d= -f2-)
s3_secret_key=$(grep -E '^S3_SECRET_KEY=' .env.local | cut -d= -f2-)

echo "Reading the legacy database ($( [[ $mode == check ]] && echo 'dry run: nothing is migrated' || echo 'Pre-load' ))…"
# The tool builds into its own folder: the API's `dotnet watch` rebuilds the same projects in bin/obj, and sharing them
# makes the two builds collide. Secrets go to the container through the environment, never on a command line or in a file inside the repo.
docker exec -u ubuntu -w "$PWD" \
  -e LEGACY_CONNECTION="User Id=${LEGACY_DB_USER};Password=${LEGACY_DB_PASSWORD};Data Source=${legacy_host}:${LEGACY_DB_PORT:-1521}/${LEGACY_DB_SERVICE}" \
  -e Logging__LogLevel__Default=Error \
  -e Storage__ServiceUrl="http://${services_host:-host.docker.internal}:8333" -e Storage__Bucket="$s3_bucket" \
  -e Storage__AccessKey="$s3_access_key" -e Storage__SecretKey="$s3_secret_key" \
  -e ConnectionStrings__LegalDesk="Host=${services_host:-host.docker.internal};Database=legaldesk;Username=${pg_user};Password=${pg_password}" \
  "$container" bash -c 'out=/tmp/legaldesk-preload; dotnet build src/Host.Migration -v q -nologo --artifacts-path $out > $out.log 2>&1 || { grep -E "error" $out.log | sort -u | head -5; echo "The migration tool did not build (see above)."; exit 1; }; dotnet $out/bin/Host.Migration/debug/LegalDesk.Host.Migration.dll preload --tenant "$0" --name "$1" --legacy-schema "$2" --report "$3" "${@:4}" 2>&1 | grep -v -E "^   at |^--- End of stack|^https://docs.oracle"' \
  "${PRELOAD_TENANT:-juritis}" "${PRELOAD_TENANT_NAME:-Juritis}" "${LEGACY_SCHEMA:-LDESK}" "$PWD/$report" "${flags[@]}" | tee "$log" || true

if [[ ! -s "$report" ]]; then
  echo
  if grep -q "ORA-01017" "$log"; then
    echo "→ Oracle refused the login: check LEGACY_DB_USER and LEGACY_DB_PASSWORD in .env.legacy."
  elif grep -qE "ORA-12514|ORA-12505|ORA-12504" "$log"; then
    echo "→ Oracle is reachable but does not know that service: check LEGACY_DB_SERVICE in .env.legacy."
  elif grep -qE "ORA-12541|ORA-12543|ORA-12170|ORA-50000|ORA-12545|ORA-50201|ORA-12154|TNS" "$log"; then
    echo "→ This machine cannot reach the database: check LEGACY_DB_HOST, LEGACY_DB_PORT and LEGACY_DB_SERVICE, and the VPN if the copy is on another network."
  elif grep -qE "ORA-00942" "$log"; then
    echo "→ The login works but cannot see the LegalDesk 12 tables: check LEGACY_SCHEMA, or grant SELECT on them to that user."
  else
    echo "→ No report was written. Paste the lines above into the chat (they contain no data from the copy)."
  fi
  exit 1
fi

# Second guard: the report must hold codes and legacy IDs only. Refuse to show it if anything looks like a CPF, CNPJ or e-mail.
if grep -Eq '[0-9]{3}\.[0-9]{3}\.[0-9]{3}-[0-9]{2}|[0-9A-Z]{2}\.[0-9A-Z]{3}\.[0-9A-Z]{3}/[0-9A-Z]{4}-[0-9]{2}|[^" ]+@[^" ]+\.[a-z]{2,}' "$report"; then
  echo "The report contains something that looks like personal data; it was not printed. Keep it local and tell Claude."
  exit 1
fi
echo
echo "Report saved: $report (counts, codes and legacy IDs only: safe to share)."
if [[ -s "$details" ]] && (( $(wc -l < "$details") > 1 )); then
  echo "Rows to fix, with names: $details (open it yourself, e.g. in Excel; it has personal data, so don't paste it here)."
fi
