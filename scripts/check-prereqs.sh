#!/usr/bin/env bash
# Checks a LegalDesk 2027 developer machine (WSL2 Ubuntu). Read-only: installs nothing.
# Prints one line per check: OK / MISSING / WARN, and exits non-zero if anything is MISSING.
set -u
fail=0
ok()   { printf 'OK       %s\n' "$*"; }
miss() { printf 'MISSING  %s\n' "$*"; fail=1; }
warn() { printf 'WARN     %s\n' "$*"; }

if grep -qi microsoft /proc/version 2>/dev/null; then ok "running inside WSL"; else warn "not WSL (fine on Linux/macOS; on Windows use WSL2)"; fi
case "$PWD" in /mnt/*) warn "repo is under $PWD (Windows drive): clone into ~/src for speed";; *) ok "repo on the Linux filesystem";; esac

for cmd in git make curl jq gh claude; do
  if command -v "$cmd" >/dev/null 2>&1; then ok "$cmd ($(command -v "$cmd"))"; else miss "$cmd"; fi
done

if command -v docker >/dev/null 2>&1; then
  if docker info >/dev/null 2>&1; then ok "docker daemon reachable ($(docker version --format '{{.Server.Version}}' 2>/dev/null))"
  else miss "docker daemon not reachable: start Docker Desktop and enable WSL integration for this distro"; fi
  if docker compose version >/dev/null 2>&1; then ok "docker compose"; else miss "docker compose plugin"; fi
else
  miss "docker CLI (install Docker Desktop with WSL integration)"
fi

if command -v gh >/dev/null 2>&1; then
  if gh auth status >/dev/null 2>&1; then ok "gh authenticated"; else miss "gh not authenticated: run 'gh auth login'"; fi
fi

if command -v node >/dev/null 2>&1; then ok "node $(node --version) (host; optional, for the devcontainer CLI)"; else warn "node not on host (bootstrap can install it via nvm, user-level)"; fi

mem_kb=$(awk '/MemTotal/ {print $2}' /proc/meminfo 2>/dev/null || echo 0)
if [ "${mem_kb:-0}" -ge 12000000 ]; then ok "memory $((mem_kb/1024/1024)) GB"; else warn "memory $((mem_kb/1024/1024)) GB visible to WSL; 12 GB+ recommended (.wslconfig)"; fi

exit $fail
