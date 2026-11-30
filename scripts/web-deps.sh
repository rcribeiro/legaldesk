#!/bin/sh
# Reinstall the web dependencies when web/package-lock.json changed since the last install.
# Keeps a hash of the lockfile in web/node_modules/.lockhash. Runs inside the web container
# (compose.yaml), from `make up` and from the web/node_modules Make target. Prints
# "web-deps: installed" when it ran `npm ci`, so callers know to restart Vite.
set -eu
cd "$(dirname "$0")/../web"
want=$(sha256sum package-lock.json | cut -d' ' -f1)
have=$(cat node_modules/.lockhash 2>/dev/null || true)
if [ ! -d node_modules ] || [ "$want" != "$have" ]; then
  echo "web-deps: package-lock.json changed, running npm ci"
  npm ci --no-audit --no-fund
  echo "$want" > node_modules/.lockhash
  echo "web-deps: installed"
else
  echo "web-deps: up to date"
fi
