#!/usr/bin/env bash
# Apply infra/keycloak/realm-dev.json to the EXISTING local Keycloak realm (Keycloak only imports it once).
# Never deletes or changes users, sessions or existing clients/roles. See docs/ONBOARDING.md, "Troubleshooting".
#   syncs:   realm-level settings (loginTheme, rememberMe, resetPasswordAllowed, locales, SMTP host, ...),
#            the User Profile (attributes), and clients / realm roles / demo users that don't exist yet (partial import, SKIP:
#            a new demo user gets the DEMO_USER_PASSWORD of the Keycloak container, as on first import).
#   doesn't: change existing users (their passwords stay), existing clients or roles (change those in the admin console), realm deletion.
# Usage: scripts/realm-sync.sh   (via `make realm-sync`; COMPOSE env var = the docker compose command)
set -euo pipefail
cd "$(dirname "$0")/.."
COMPOSE=${COMPOSE:-docker compose --env-file .env.local}
REALM_FILE=infra/keycloak/realm-dev.json
command -v python3 >/dev/null || { echo "realm-sync: python3 is needed on the host" >&2; exit 1; }

kc() { $COMPOSE exec -T keycloak "$@"; }
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT

web_origin=$(kc printenv WEB_ORIGIN | tr -d '\r')
# The demo users' password, for users the realm doesn't have yet; passed in the environment, never printed or in argv.
DEMO_USER_PASSWORD=$(kc printenv DEMO_USER_PASSWORD | tr -d '\r') \
python3 -I - "$REALM_FILE" "$tmp" "$web_origin" <<'PY'
import json, os, sys
src, out, origin = sys.argv[1:4]
text = open(src, encoding="utf-8").read().replace("${WEB_ORIGIN}", origin)
realm = json.loads(text)
password = os.environ.get("DEMO_USER_PASSWORD", "")
for user in realm.get("users", []):
    for credential in user.get("credentials", []):
        if credential.get("value") == "${DEMO_USER_PASSWORD}":
            if not password:
                sys.exit("realm-sync: DEMO_USER_PASSWORD is not set in the keycloak container")
            credential["value"] = password
skip = {"users", "clients", "roles", "groups", "components", "realm"}
attrs = {k: v for k, v in realm.items() if k not in skip}
json.dump(attrs, open(f"{out}/attrs.json", "w"))
partial = {"ifResourceExists": "SKIP", "clients": realm.get("clients", []),
           "roles": realm.get("roles", {}), "users": realm.get("users", [])}
json.dump(partial, open(f"{out}/partial.json", "w"))
profile = None
for comp in realm.get("components", {}).get("org.keycloak.userprofile.UserProfileProvider", []):
    cfg = comp.get("config", {}).get("kc.user.profile.config")
    if cfg:
        profile = cfg[0]
if profile:
    open(f"{out}/profile.json", "w").write(profile)
PY

for f in attrs partial profile; do
  [ -f "$tmp/$f.json" ] && kc sh -c "cat > /tmp/realm-sync-$f.json" < "$tmp/$f.json"
done

# Credentials come from the container's own environment and are never printed.
kc sh -c '
  set -e
  K=/opt/keycloak/bin/kcadm.sh; C="--config /tmp/kcadm.config"
  $K config credentials $C --server http://localhost:8080 --realm master \
    --user "$KC_BOOTSTRAP_ADMIN_USERNAME" --password "$KC_BOOTSTRAP_ADMIN_PASSWORD" >/dev/null
  $K update realms/legaldesk $C -f /tmp/realm-sync-attrs.json
  [ ! -f /tmp/realm-sync-profile.json ] || $K update users/profile -r legaldesk $C -f /tmp/realm-sync-profile.json >/dev/null
  $K create partialImport -r legaldesk $C -o -f /tmp/realm-sync-partial.json | grep -E "\"(added|skipped|overwritten)\"" || true
  rm -f /tmp/realm-sync-*.json /tmp/kcadm.config
'
echo "realm-sync: realm 'legaldesk' updated from $REALM_FILE"
