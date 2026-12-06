# LegalDesk 2027: developer commands. CI runs the same targets (`make lint test e2e`).
#
# Docker targets (up, down, logs, seed, reset) work from WSL or inside the dev container.
# Toolchain targets (build, test, lint, e2e) need .NET and Node: they run directly inside the
# dev container or CI, and from WSL they are forwarded to the running dev container.

SHELL := /bin/bash
.DEFAULT_GOAL := help

# compose.yaml mounts the repo at its absolute path and runs containers as your uid.
export PWD := $(CURDIR)
export LOCAL_UID := $(shell id -u)
export LOCAL_GID := $(shell id -g)

ENV_FILE := .env.local
COMPOSE  := docker compose --env-file $(ENV_FILE)

# Run toolchain commands here if .NET is available, otherwise in the dev container.
ifeq ($(shell command -v dotnet 2>/dev/null),)
DEVCONTAINER = $(shell docker ps -q --filter label=devcontainer.local_folder=$(CURDIR) | head -n1)
TOOL = $(if $(DEVCONTAINER),docker exec -u ubuntu -w $(CURDIR) $(DEVCONTAINER),$(error .NET not found and no dev container running: run `devcontainer up --workspace-folder .` or open the repo in VS Code with "Reopen in Container"))
else
TOOL =
endif

# Memory on a 16 GB machine (docs/LOCAL-DEV.md, "Running on a machine with 16 GB"). Locally, every dotnet process (MSBuild, the compiler
# server, test hosts) uses workstation GC and gives memory back sooner, MSBuild nodes exit after each build instead of
# lingering for hours, the solution builds with 4 nodes rather than one per core (peak ~1.4 GB instead of ~3.5 GB, no
# slower), and the build servers are shut down after test and lint. Same builds, same tests; CI (GitHub Actions sets
# CI=true, 4-core runners) keeps the defaults.
ifeq ($(CI),)
DEV_ENV := DOTNET_gcServer=0 DOTNET_GCConserveMemory=5 MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0
BUILD_NODES := -maxCpuCount:4
TEST_BUILD = $(DOTNET) build LegalDesk.sln -nologo $(BUILD_NODES) &&
TEST_NO_BUILD := --no-build
BUILD_SERVERS_DOWN = $(TOOL) dotnet build-server shutdown >/dev/null 2>&1 || true
else
DEV_ENV :=
BUILD_NODES :=
TEST_BUILD :=
TEST_NO_BUILD :=
BUILD_SERVERS_DOWN = true
endif
DOTNET = $(TOOL) env $(DEV_ENV) dotnet
# The shared dotnet lock (agents on one laptop run one heavy .NET job at a time): long jobs such as `make mutation` wait for it.
# Override with DOTNET_SLOT=; CI has no lock.
DOTNET_SLOT ?= /tmp/claude-$(LOCAL_UID)/legaldesk-dotnet.slot
SLOT = $(if $(CI),,$(if $(shell command -v flock 2>/dev/null),mkdir -p $(dir $(DOTNET_SLOT)) && flock $(DOTNET_SLOT)))
# The docs generators (db-diagram, docs-index) need only Node: use the host's when it has one, else the dev container's.
NODE = $(if $(shell command -v node 2>/dev/null),node,$(TOOL) node)

.PHONY: tilt db-diagram docs-index integrity-check mutation test-shard test-web test-oracle-shard help up preview realm-sync down logs build test test-performance lint format seed seed-volume migrate e2e reset legacy legacy-structure legacy-settings

help: ## Show this help
	@grep -E '^[a-z0-9-]+:.*## ' $(MAKEFILE_LIST) | awk -F':.*## ' '{printf "  make %-8s %s\n", $$1, $$2}'

$(ENV_FILE):
	cp .env.example $(ENV_FILE)
	@echo "Created $(ENV_FILE) from .env.example (local-only values, git-ignored)."

up: $(ENV_FILE) ## Start every service (PostgreSQL, Keycloak, Mailpit, SeaweedFS, api, worker, web)
	$(COMPOSE) up -d --wait
	@# A web container that was already running keeps its old node_modules: reinstall if the lockfile changed.
	@$(COMPOSE) exec -T web sh ../scripts/web-deps.sh | tee /dev/stderr | grep -q 'web-deps: installed' && $(COMPOSE) restart web >/dev/null || true
	@$(MAKE) --no-print-directory realm-sync
	@echo ""
	@echo "  Web app     http://localhost:5173"
	@echo "  API health  http://localhost:5080/health"
	@echo "  Keycloak    http://localhost:8180  (admin console: /admin)"
	@echo "  Mailpit     http://localhost:8025"
	@echo "  SeaweedFS   http://localhost:8888  (filer)  · S3 API http://localhost:8333"

preview: $(ENV_FILE) web/node_modules ## Serve the web app's production build on :5173 instead of the dev server, as CI's e2e does (`make up` goes back)
	@# `bundle` is vite build alone: `npm run build` also runs `tsc -b`, which is not a CI gate.
	$(TOOL) npm --prefix web run bundle
	WEB_SCRIPT=preview $(COMPOSE) up -d --wait web

tilt: $(ENV_FILE) ## Optional dev dashboard (Tilt, http://localhost:10350): the same compose stack with logs, restarts and buttons for migrate, seed, realm-sync, lint and test. Runs in the dev container; use instead of `make up`, not with it
	$(TOOL) tilt up --host 0.0.0.0 --stream

realm-sync: ## Apply infra/keycloak/realm-dev.json to the running Keycloak realm (keeps users and sessions)
	@COMPOSE="$(COMPOSE)" bash scripts/realm-sync.sh

down: ## Stop every service (keeps data)
	$(COMPOSE) down

logs: ## Follow service logs (make logs s=api for one service)
	$(COMPOSE) logs -f --tail 100 $(s)

integrity-check: ## Run the nightly billing integrity check now: make integrity-check [TENANT=slug] (read-only; docs/specs/billing-integrity-check.md)
	$(COMPOSE) exec -T api dotnet run --no-build --no-launch-profile --project src/Host.Api -- integrity-check $(TENANT)

migrate: ## Apply every module's migrations to every Tenant schema
	$(COMPOSE) exec -T api dotnet run --no-build -c $(or $(APP_CONFIG),Debug) --no-launch-profile --project src/Host.Api -- migrate

db-diagram: $(ENV_FILE) ## Regenerate the database diagrams in docs/architecture/database from the migrated local schema (after make migrate); commit them with every schema change (CI checks)
	@mkdir -p .cache
	$(COMPOSE) exec -T postgres sh -c 'psql -X -q -A -t -v ON_ERROR_STOP=1 -v schemas=platform,$(or $(TENANT),tenant_demo) -U "$$POSTGRES_USER" -d legaldesk' \
		< scripts/db-diagram/schema.sql > .cache/db-schema.json
	$(NODE) scripts/db-diagram/render.mjs .cache/db-schema.json

docs-index: ## Regenerate the ADR and Spec indexes (docs/adr/README.md, docs/specs/INDEX.md) the docs hub links; CI checks them
	$(NODE) scripts/docs-index.mjs

seed: ## Provision the demo Tenant with SYNTHETIC data only (never real customer data)
	$(COMPOSE) exec -T api dotnet run --no-build -c $(or $(APP_CONFIG),Debug) --no-launch-profile --project src/Host.Api -- seed

seed-volume: ## Add large SYNTHETIC Pre-bills to the demo Tenant (after `make seed`, worker up): PROFILE=small|medium|large (default medium, ~100k entries), RESET=1 makes them again
	$(COMPOSE) exec -T api dotnet run --no-build -c $(or $(APP_CONFIG),Debug) --no-launch-profile --project src/Host.Api -- seed-volume $(or $(PROFILE),medium) $(if $(RESET),reset)

build: web/node_modules ## Build backend and web
	$(DOTNET) build LegalDesk.sln -nologo $(BUILD_NODES)
	$(TOOL) npm --prefix web run build

test: web/node_modules ## Run backend tests (xUnit + Testcontainers) and web unit tests
	$(TEST_BUILD) $(DOTNET) test --solution LegalDesk.sln $(TEST_NO_BUILD); rc=$$?; $(BUILD_SERVERS_DOWN); exit $$rc
	$(MAKE) test-web

test-web: web/node_modules ## Run the web unit tests only
	$(TOOL) npm --prefix web test

test-shard: ## One PostgreSQL backend shard as CI runs it: SHARD=1..3 (same packing as the Oracle shards, 3 adds the other projects; SHARD=plan shows it)
	$(TOOL) env $(DEV_ENV) TEST_DB=postgres bash scripts/test-oracle-shard.sh $(SHARD); rc=$$?; $(BUILD_SERVERS_DOWN); exit $$rc

test-oracle: ## Run backend tests on Oracle Database Free instead of PostgreSQL (ADR-0026; first run pulls a large image)
	@# One test project at a time: each starts its own Oracle (the Pre-load tests start two), and several at once
	@# exhaust a CI runner (ORA-03113 at startup).
	$(TOOL) env $(DEV_ENV) LEGALDESK_TEST_DATABASE=oracle dotnet test --solution LegalDesk.sln --max-parallel-test-modules 1; rc=$$?; $(BUILD_SERVERS_DOWN); exit $$rc

test-oracle-shard: ## One Oracle shard as CI runs it: SHARD=1..10 (Host.Api.Tests and Migration.Tests packed by time; 10 adds the other projects; SHARD=plan shows the packing)
	$(TOOL) env $(DEV_ENV) bash scripts/test-oracle-shard.sh $(SHARD); rc=$$?; $(BUILD_SERVERS_DOWN); exit $$rc

mutation: ## Mutation testing of the pure money code (Stryker.NET; docs/testing/mutation.md): make mutation [CONFIG=billing|durations]
	$(if $(SLOT),$(SLOT) )$(TOOL) env $(DEV_ENV) bash scripts/mutation.sh $(CONFIG); rc=$$?; $(BUILD_SERVERS_DOWN); exit $$rc

test-performance: ## Matter search on a synthetic Tenant at volume: make test-performance SIZE=pilot|large|limit [DB=oracle] (weekly in CI)
	$(TOOL) env $(DEV_ENV) LEGALDESK_TEST_PERFORMANCE=1 LEGALDESK_PERF_SIZE=$(or $(SIZE),pilot) LEGALDESK_TEST_DATABASE=$(or $(DB),postgresql) \
		dotnet test --project tests/Performance.Tests -c Release --output Detailed

lint: web/node_modules ## Check formatting and lint rules (dotnet format, ESLint, Prettier)
	$(DOTNET) format LegalDesk.sln --verify-no-changes; rc=$$?; $(BUILD_SERVERS_DOWN); exit $$rc
	$(TOOL) npm --prefix web run lint
	sh scripts/test-agent-model-hook.sh
	$(NODE) scripts/docs-index.mjs --check
	$(NODE) scripts/check-docs.mjs

format: web/node_modules ## Fix formatting (dotnet format, Prettier)
	$(DOTNET) format LegalDesk.sln
	$(TOOL) npm --prefix web run format

e2e: web/node_modules ## Run Playwright end-to-end tests against the running stack (make up seed first; CI serves the production build, see make preview)
	$(TOOL) npm --prefix web run e2e

legacy: $(ENV_FILE) ## Start the legacy Oracle (SYNTHETIC LegalDesk 12 data, for the migration tool) on localhost:1521
	$(COMPOSE) --profile legacy up -d --wait legacy-oracle

preload-check: $(ENV_FILE) ## Readiness Scan of the legacy copy in .env.legacy (dry run: reads, checks, migrates nothing)
	@bash scripts/preload.sh check

preload: $(ENV_FILE) ## Pre-load the legacy copy in .env.legacy into the local Tenant (re-runnable)
	@bash scripts/preload.sh load

legacy-structure: ## Print the code/DDL (never rows) of legacy objects: make legacy-structure OBJECTS="SSJR.CAD_PK_HISTORICO,FAT_CORRECAOINDICE"
	@bash scripts/preload.sh structure "$(OBJECTS)"

legacy-settings: ## Print legacy preferences as aggregates (global value, exceptions as value → count, never codes): make legacy-settings KEYS="SUGVENCNAC,LD_BACKOFFICE"
	@bash scripts/preload.sh settings "$(KEYS)"

reset: $(ENV_FILE) ## Delete all local data, then start and seed again
	$(COMPOSE) down -v --remove-orphans
	$(MAKE) up seed

web/node_modules: web/package-lock.json
	$(TOOL) sh scripts/web-deps.sh
	@touch web/node_modules
	@# The web container serves from this folder: restart it so Vite doesn't keep stale module paths.
	@$(COMPOSE) ps --status running --services 2>/dev/null | grep -qx web && $(COMPOSE) restart web >/dev/null || true
