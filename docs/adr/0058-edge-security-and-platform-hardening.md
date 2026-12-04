# Edge security and platform hardening

**Status:** Accepted 2026-12-04 by the product owner: the direction and the timing of the Rollout. The values in "Open questions" 1 to 5 and the Semgrep rules licence (6) were approved by the product owner on 2026-12-04; Bot Control (7) is still open.

**Relates to:** ADR-0004 (one artifact for SaaS and on-premises), ADR-0010 and ADR-0036 (Keycloak, Profiles and Permissions), ADR-0011 (data stays in Brazil), ADR-0012 (AWS `sa-east-1`, portable services only), ADR-0018 (everything as code), ADR-0026 (PostgreSQL and Oracle), ADR-0048 (audited Exports). It adds to `docs/PLAN.en.md`, "SaaS operations" › "Reliability, security and LGPD". It supersedes nothing.

## Context

The plan names the security pieces only in passing: Kyverno, Checkov, Renovate, cosign and Syft in the "everything as code" table; encryption, an audit trail and LGPD flows under "Reliability, security and LGPD". There is no decision yet about what stands in front of the API, how a noisy Tenant is contained, what headers the web app sends, how Keycloak is configured for production, or how uploaded files are checked.

The code today has:

- **One rate limit**: `LookupRateLimit` (`src/Platform/Tenancy.Contracts/LookupRateLimit.cs`, registered in `src/Host.Api/Program.cs`), a token bucket per Tenant and User of 10 requests a second, burst 30, on the Matter and Time Entry lookups only. Writes, Exports and anonymous routes have no limit.
- **No security headers** on API or web responses (no HSTS, CSP or frame policy).
- **A development realm** (`infra/keycloak/realm-dev.json`) with Keycloak's defaults: brute-force detection off, Keycloak's default token lifetimes, no MFA policy.
- **No per-Tenant database budget**: every Tenant's requests share one connection pool and the default command timeout; long statements set their own (`PrebillItems.StagedStatementTimeout`).
- **No user uploads yet.** `IFileStore` (`Storage.Contracts`) stores Exports and the Legacy Archive; documents and attachments will be the first uploads.

The platform will hold law firms' Client and Matter records, CPFs and billing, under LGPD (Lei 13.709/2018, art. 46: the controller and processor must adopt security measures that protect personal data from unauthorised access and accidents) and the lawyer's duty of professional confidentiality. A security incident that may cause relevant risk must be reported to the ANPD and the data subjects (art. 48; Resolução CD/ANPD nº 15/2024, within three business days). The pilots' Cutovers start in 2027.

## Decision

### 1. No API gateway product

We do not put an API gateway product (Kong, AWS API Gateway, Apigee, Tyk) in front of the API. Its jobs are already covered:

| Gateway job | Done by |
| --- | --- |
| TLS, routing, request size, timeouts | the cluster gateway (§3) |
| Attack filtering, IP rate limits, bot lists | the WAF (§2) |
| Authentication | Keycloak tokens, validated by ASP.NET Core |
| Authorisation, per-Tenant and per-User limits, API-key quotas | ASP.NET Core (§4), which knows the Tenant, the Profile and the Permission |

**Why.** A gateway would duplicate the WAF at the edge and the authorisation in the app, and the duplicate would drift. AWS API Gateway is AWS-only, so it breaks ADR-0012's portability rule and is unavailable on-premises (ADR-0004). Kong's enterprise features are not OSS. Limits that depend on the Tenant and the User belong where the Tenant and the User are known.

### 2. Edge: a WAF in front of the cluster

- **SaaS:** **AWS WAF** on the Application Load Balancer, with the AWS Managed Rules baseline groups (Core rule set, Known bad inputs, Admin protection), the IP reputation groups (Amazon IP reputation list, Anonymous IP list), rate-based rules per source IP, and Bot Control in its common level once traffic justifies its per-request fee. **AWS Shield Standard** comes with the ALB at no extra cost. Shield Advanced is not bought now.
- **On-premises and other clouds:** **Coraza** (Apache-2.0) with the **OWASP Core Rule Set** (Apache-2.0), loaded into the gateway of §3 as Envoy Gateway's Coraza module.

**Why at the edge, not in the core.** ADR-0012 allows AWS-only services outside the core platform. AWS WAF is configuration of the ALB in OpenTofu (ADR-0018); nothing in the app depends on it. A customer's install gets the same protection from Coraza with the same rule family, so the core stays one artifact (ADR-0004).

Rules start in count mode for two weeks on the internal Release Ring, then block. False positives are fixed with scoped rule exclusions in code, never by turning a group off.

### 3. Cluster entry: Kubernetes Gateway API with Envoy Gateway

Traffic enters the cluster through the **Kubernetes Gateway API**, implemented by **Envoy Gateway** (Apache-2.0, a CNCF Envoy project). The gateway owns:

- **TLS** (1.2 minimum, 1.3 preferred; certificates by cert-manager);
- **request size limits**, per route: small for JSON APIs, larger only on upload routes;
- **timeouts**: request and idle timeouts per route, with the NDJSON and Export download routes configured for streaming (ADR-0048, `docs/specs/exports.md` "Proxy timeouts");
- **per-route rate limits** by IP, as a second line behind the WAF.

**Why Envoy Gateway over Traefik.** Both are OSS (Traefik is MIT) and implement the Gateway API. Envoy Gateway wins on three points:

- the Coraza module for on-premises WAF is documented and supported by the project (§2), while Traefik's Coraza route is a community plugin;
- it has typed policies for exactly what we need (`ClientTrafficPolicy` for timeouts and limits, `BackendTrafficPolicy` for rate limits, `SecurityPolicy`);
- Envoy is the proxy the rest of the cloud-native stack converges on.

The cost: k3s ships Traefik by default, so the on-premises k3s package disables it and installs Envoy Gateway from the same chart. Docker Compose installs run the same Envoy proxy with a configuration generated from the same values; Envoy Gateway's standalone mode is experimental and not used in production.

**Not ingress-nginx.** The Kubernetes project retired Ingress NGINX: best-effort maintenance ended in March 2026, after which there are no releases, bug fixes or security patches, and SIG Network and the Security Response Committee recommend migrating to Gateway API ([announcement, 2025-11-11](https://kubernetes.io/blog/2025/11/11/ingress-nginx-retirement/); [Steering and SRC statement, 2026-01-29](https://kubernetes.io/blog/2026/01/29/ingress-nginx-statement/)). `docs/specs/exports.md` mentions nginx's `proxy_read_timeout` only as an example of an on-premises proxy.

### 4. Application rate limits in ASP.NET Core

The existing limiter is extended. Every policy is a named constant in a `*.Contracts` class, like `LookupRateLimit`, and answers 429 with `Retry-After`.

| Policy | Partition | Applies to |
| --- | --- | --- |
| `lookup` (exists) | Tenant + User | type-ahead lookups |
| `write` | Tenant + User | every POST, PUT, PATCH and DELETE of a module, except bulk actions that already run in the worker |
| `export` | Tenant + User | starting an Export (ADR-0048) and other report or file generation |
| `auth-adjacent` | Tenant + User | changes to Users, Profiles, Permissions, Tenant Settings and support access |
| `anonymous` | client IP (from the gateway's trusted `X-Forwarded-For`) | every route without a signed-in User: health, public Keycloak-adjacent callbacks, signed download links |
| `tenant` | Tenant | a ceiling over all of a Tenant's requests, so one Tenant cannot take an instance |

Starting values are decided in "Open questions" and tuned from the metrics of §9. When the public API ships, API keys get quotas per key and per plan, in the same limiter.

**Per instance for now.** ASP.NET Core's limiter counts in memory, so with N API instances a User can get up to N times the limit. That is acceptable for abuse control: the limit stops floods, not precise accounting, and it needs no new service. A shared store becomes necessary **when the public API launches**, because API quotas are a contract with the customer and must be exact across instances. That store is **Valkey** (BSD-3-Clause), not Redis: Redis 8 is offered under RSALv2, SSPLv1 or AGPLv3, and only the last is OSI; Valkey keeps the original BSD licence and runs on-premises and as ElastiCache.

### 5. Security headers

Every response carries, set once in the API's middleware for API responses and by the gateway for the static web app:

- `Strict-Transport-Security: max-age=31536000; includeSubDomains` (preload only after the domain plan is final);
- `Content-Security-Policy` (below);
- `X-Content-Type-Options: nosniff`;
- `Referrer-Policy: strict-origin-when-cross-origin`;
- `Permissions-Policy` that turns off camera, microphone, geolocation, payment and USB;
- `frame-ancestors 'none'` in the CSP (and `X-Frame-Options: DENY` for old browsers), since no screen is meant to be embedded.

**CSP compatible with Vite and Keycloak.** The production build has no inline scripts (`web/public/theme-init.js` is a file). The policy is `default-src 'self'`, `script-src 'self'`, `connect-src 'self'` plus the Keycloak origin (oidc-client-ts calls its token endpoint), `frame-src` the Keycloak origin only if silent renew uses an iframe, `img-src 'self' data:`, `object-src 'none'`, `base-uri 'self'`, `form-action 'self'` plus the Keycloak origin. `style-src 'self'` gets `'unsafe-inline'` only if a component library injects `<style>` elements; the report-only run shows whether it does. The Vite dev server needs inline scripts for hot reload, so the CSP applies to built assets only. It ships as `Content-Security-Policy-Report-Only` for one Release Ring cycle, then enforced. Keycloak's own pages send Keycloak's headers, set in the realm (§6).

### 6. Keycloak hardening

In the realm file of every environment (`infra/keycloak/realm-*.json`, ADR-0018), not by hand:

- **Brute-force detection on**, in mixed mode: temporary lockouts that become permanent after repeated rounds (Keycloak ships with it off).
- **MFA policy per Tenant**: TOTP or WebAuthn, required for Tenant Admins always, and for every User when the Tenant turns it on (a Tenant Setting, ADR-0044, applied through a required action). Tenants that federate to Entra ID or Google keep their provider's MFA.
- **Token lifetimes** short for access tokens, with refresh by session; session idle and maximum lifetimes bounded. Values decided in "Open questions".
- **Admin console not exposed publicly**: the gateway routes only the realm's public endpoints (`/realms/...`, `/resources/...`); `/admin` is reachable only from the operations network or a bastion. The Operations Console realm keeps MFA (ADR-0010).
- Keycloak's realm headers (CSP, `X-Frame-Options`) and password policy set to current guidance (length over complexity, breached-password check where available).

### 7. Malware scanning of uploads with ClamAV

Every uploaded file is scanned by **ClamAV** before it is usable. The upload lands in a quarantine prefix of `IFileStore`; the worker streams it to `clamd` (TCP `INSTREAM`) and moves it to its final key only when it comes back clean. A detected file is deleted, the upload is marked infected, and a security event is raised (§9). A file nobody can scan (for example, encrypted archives) is refused or held, per the upload's Spec. Signatures update with FreshClam from a mirror the install can reach.

**Licence.** ClamAV is GPL-2.0. We run the unmodified `clamd` as its own container and talk to it over a socket; we neither link it nor ship modified code. The GPL FAQ treats programs that communicate through sockets or pipes as separate programs, so its licence does not reach our code. It is listed in `THIRD-PARTY-NOTICES.md` like any other shipped image.

**Cost.** ClamAV's documentation recommends 3 GiB or more of RAM for `clamd` with the standard signatures, doubled briefly during a concurrent reload. So it runs as one shared service per cluster, not a sidecar per pod, with `ConcurrentDatabaseReload no` on small on-premises installs (scans wait during the reload instead of doubling memory).

### 8. Noisy-neighbour controls

One Tenant must not slow the others (Tenants share a database, ADR-0002):

- **Statement timeout per request class**, on both databases: the command timeout of a Tenant's DbContexts defaults to a short value for request paths and a longer one for the worker, set in application code (EF `CommandTimeout`), so it is portable (ADR-0026). On PostgreSQL, a server-side `statement_timeout` on the application role is the backstop. On Oracle the client timeout is the rule; a customer's DBA may add a profile or Resource Manager plan, which we document but do not require.
- **Connection cap per Tenant**: a bounded per-Tenant gate in front of the connection pool, so one Tenant can hold at most a share of an instance's connections and the rest queue briefly or get 503 with `Retry-After`. Per instance, in memory, keyed by Tenant schema, as the caching rule requires.
- **Fair scheduling in the worker**: units are taken round-robin across Tenants with queued work, with a cap on running units per Tenant, so a 1,000,000-line Pre-bill (ADR-0047, ADR-0057) or a large Export (ADR-0048) does not starve another Tenant's jobs.

### 9. Observability and security events

As the plan says: **OpenTelemetry** (Apache-2.0) traces, metrics and logs into **Prometheus** (Apache-2.0), **Loki** (AGPL-3.0) and **Grafana** (AGPL-3.0), with dashboards and alerts in Git (ADR-0018). Loki and Grafana are OSI-licensed and run unmodified as separate services. Logs never carry personal data (ADR-0025's rule for migration reports applies to every log).

On top of the operational telemetry, a **security event stream**: sign-ins and failures, lockouts, MFA changes, Profile and Permission changes, Tenant Setting changes, Exports (ADR-0048), support access by Legal Desk staff, infected uploads, WAF blocks and 429 bursts. Each event has the Tenant, the User or staff member, the source IP, the time and the action, never record content. It is stored in Brazil (ADR-0011), append-only, retained at least as long as the audit trail, and alerts on patterns (many failures, an unusual Export volume, support access outside a consented window). It is what the ANPD incident report (art. 48) is built from.

### 10. Backups and disaster recovery

- **RDS Multi-AZ** for every SaaS database, so the loss of an Availability Zone is a failover, not a restore.
- **Point-in-time recovery** from automated backups (RDS ships transaction logs every five minutes), with the retention in "Open questions".
- **A monthly restore test**: a scripted restore into an isolated account, checked with row counts and a smoke test, recorded with its duration. A backup that has not been restored is not a backup.
- **No cross-region copy.** AWS has one region in Brazil, `sa-east-1` (34 regions; the only other Latin American one is `mx-central-1`), so a copy to another region would move Tenant data out of Brazil and break ADR-0011. Protection against a region-wide loss is a copy in another **AWS account** in the same region, with its own keys and write-once retention (S3 Object Lock), which also protects against a compromised production account.

The recovery point and recovery time objectives that follow are owner targets, decided in "Open questions"; they are measured by the monthly restore test.

### 11. Supply chain

- **Renovate** (AGPL-3.0, run as a hosted app or a separate job; OSI) for dependency updates, grouped weekly, with security updates at once.
- **Trivy** (Apache-2.0) scans every image and the IaC in CI; a high or critical finding with a fix fails the build.
- **cosign** (Apache-2.0) signs every release image; Kyverno admits only signed images (ADR-0004's update tool verifies them on-premises).
- **Syft** (Apache-2.0) produces an SBOM per image, attached to the release.
- **Semgrep Community Edition** for static analysis in CI. **CodeQL is not used** because code scanning on private repositories needs a GitHub Code Security licence ([GitHub docs](https://docs.github.com/en/code-security/concepts/code-scanning/about-code-scanning)).
  - **Licence flag:** the Semgrep engine is LGPL-2.1 (OSI), but the rules Semgrep maintains are under the **Semgrep Rules License v1.0, which is not OSI**: internal business use only, no redistribution, no offering them as a service. Running them in our own CI over our own code is internal use. The owner approved it on 2026-12-04, for internal use only: the rules are never redistributed or offered as a service. CI runs the engine with the Semgrep-maintained rules plus our own.

### 12. External penetration test

An independent penetration test of the SaaS (web app, API, Keycloak, the edge) **before the first pilot Cutover**, then yearly and after any major change to authentication or the edge. Findings rated high or critical block the Cutover until fixed and retested. The report is kept with the compliance records, not in the repository.

### 13. E-mail authentication and a status page

- Outgoing e-mail (notifications, invitations, Invoices) is sent from a domain with **SPF**, **DKIM** and **DMARC** (starting at `p=none` with reports, moving to `quarantine` and then `reject` once reports are clean). A customer's on-premises install documents the same records for its domain.
- A **public status page**, hosted outside the platform's own cluster and account so it stays up when the platform is down, fed by external probes. It carries no Tenant data, so it may run outside Brazil. Candidates: Gatus (Apache-2.0) or a static page published by our own monitoring.

### 14. Compliance path

- **Now:** LGPD processes. A record of processing activities, a DPO contact, data-subject request handling, the incident response plan (ANPD reporting within three business days), the DPA chain in the plan (customer → TOTVS → Legal Desk), and this ADR's controls as the technical measures of art. 46.
- **When enterprise customers ask:** ISO/IEC 27001 or SOC 2 Type II. The controls above (WAF, MFA, security events, restore tests, supply chain, penetration tests) are chosen so that either audit finds evidence already in place; we do not start a certification before a customer needs it.

## Rollout

Timing decided by the product owner on 2026-12-04.

**Phase A, application side, no infrastructure needed.** Starts the week of **7 Dec 2026**, as one lane in parallel with billing, at lower priority than billing.

- §4 rate limits (`write`, `export`, `auth-adjacent`, `anonymous`, `tenant`), with tests that the 429 arrives and that other Tenants are unaffected;
- §5 security headers, CSP in report-only first;
- §6 Keycloak hardening in the realm file (brute-force detection, token lifetimes, MFA required action, admin console routing documented for the charts);
- §7 ClamAV as a Compose service and the quarantine-then-scan path in `Storage`, ready for the first upload Feature;
- §8 per-request-class timeouts, the per-Tenant connection gate and fair scheduling in the worker.

**Phase B, with the infrastructure track.** Runs with the infrastructure track, which the product owner owns from **Mon 4 Jan 2027**.

- §2 AWS WAF and Shield Standard; Coraza in the on-premises gateway;
- §3 Gateway API with Envoy Gateway;
- §9 OpenTelemetry, Prometheus, Loki, Grafana and the security event stream;
- §10 Multi-AZ, PITR, the second-account copy and the monthly restore test;
- §11 Renovate, Trivy, cosign, Syft and Semgrep in CI and release;
- §12 the penetration test, **before the first pilot Cutover**;
- §13 SPF, DKIM, DMARC and the status page.

## Considered options

- **An API gateway product** (Kong, AWS API Gateway). Rejected (§1): it duplicates the WAF and the app's authorisation, and AWS API Gateway is not portable.
- **WAF inside the app** (a middleware with the OWASP rules in ASP.NET Core). Rejected: every request would pay for rule evaluation on the API's CPU, attacks would reach the app's instances, and a rule update would need a release.
- **ingress-nginx.** Rejected: retired by the Kubernetes project (§3).
- **Traefik** as the cluster gateway. A good second choice; rejected for the WAF integration and the typed policies (§3).
- **A shared rate-limit store now.** Rejected until the public API: a new stateful service for every install to make abuse limits exact, which they don't need to be (§4).
- **Cross-region backups** (for example to `us-east-1`). Rejected: Tenant data would leave Brazil (ADR-0011). A second account in the same region covers account compromise; a region-wide loss is accepted, with its recovery time stated in the open questions.
- **CodeQL.** Rejected: needs a paid GitHub Code Security licence for private repositories (§11).
- **Scanning uploads with a commercial engine or an AWS-only service** (for example GuardDuty Malware Protection for S3). Rejected: not OSS or not portable on-premises.
- **Shield Advanced.** Deferred: a large monthly fee that is justified only by a DDoS history we don't have.

## Consequences

- One more shared service per install (ClamAV, about 3 GiB of RAM) and one more SaaS-only cost line (AWS WAF rules and requests).
- Every module's write endpoints get a rate-limit policy by default; an endpoint that needs another one says so in its Spec.
- A new upload path cannot make a file usable without the scan; the `Storage` module offers that path, and an upload Spec names it.
- The per-Tenant connection gate and timeouts may return 503 or cancel a slow request under load; each long operation must already be a worker job (ADR-0047, ADR-0048).
- The realm file becomes the place for security settings; `make realm-sync` applies them locally, and the production realm is generated from the same file with environment values.
- On-premises installs get the same controls except the AWS-only ones (WAF and Shield replaced by Coraza; RDS replaced by the shipped PostgreSQL's backup, or the customer's Oracle backup).

## Open questions (for the product owner)

Items 1 to 6 were decided by the product owner on 2026-12-04; item 7 is still open.

1. **Recovery point objective (RPO). Decided 2026-12-04, as proposed.** Proposed: **15 minutes** for a database failure (PITR's logs ship every five minutes; Multi-AZ loses no committed transaction in an Availability Zone failure). For a loss of the whole `sa-east-1` region: the last copy in the second account, proposed **24 hours**.
2. **Recovery time objective (RTO). Decided 2026-12-04, as proposed.** Proposed: **4 hours** to restore one Tenant or the whole database in the region; for a region-wide loss, recovery waits for the region, because ADR-0011 rules out failing over abroad. To be confirmed against the monthly restore test's measured duration.
3. **PITR retention. Decided 2026-12-04, as proposed.** Proposed: **35 days** (the RDS maximum for automated backups), with monthly snapshots in the second account kept **5 years**, matching Export records (ADR-0048).
4. **Rate-limit starting values. Decided 2026-12-04, as proposed.** Proposed: `write` 20 a second, burst 60, per Tenant and User; `export` 5 a minute; `auth-adjacent` 30 a minute; `anonymous` 10 a second per IP; `tenant` sized from load tests before the pilots.
5. **Token lifetimes. Decided 2026-12-04, as proposed.** Proposed: access token **5 minutes**, session idle **30 minutes**, session maximum **10 hours** (one working day), with "remember me" off by default.
6. **Semgrep rules licence** (§11). **Decided 2026-12-04: approved.** The Semgrep-maintained rules under the non-OSI Semgrep Rules License v1.0 run in our own CI over our own code, for internal use only.
7. **Bot Control** (§2): turn on the paid common level from the first pilot, or only after the first incident.

## Sources

- Kubernetes blog, "Ingress NGINX Retirement: What You Need to Know", 2025-11-11: https://kubernetes.io/blog/2025/11/11/ingress-nginx-retirement/
- Kubernetes blog, "Ingress NGINX: Statement from the Kubernetes Steering and Security Response Committees", 2026-01-29: https://kubernetes.io/blog/2026/01/29/ingress-nginx-statement/
- Envoy Gateway, extensibility (Coraza dynamic module) and standalone mode (experimental): https://gateway.envoyproxy.io/docs/tasks/extensibility/dynamic-modules/ , https://gateway.envoyproxy.io/docs/tasks/operations/standalone-deployment-mode/
- AWS WAF, AWS Managed Rules rule groups list: https://docs.aws.amazon.com/waf/latest/developerguide/aws-managed-rule-groups-list.html
- AWS Shield Standard summary: https://docs.aws.amazon.com/waf/latest/developerguide/ddos-standard-summary.html
- AWS Regions (34; `sa-east-1` the only one in Brazil): https://docs.aws.amazon.com/global-infrastructure/latest/regions/aws-regions.html
- Amazon RDS, restoring to a point in time (transaction logs every five minutes): https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/USER_PIT.html
- GitHub, about code scanning (private repositories need GitHub Code Security): https://docs.github.com/en/code-security/concepts/code-scanning/about-code-scanning
- Semgrep licensing and Semgrep Rules License v1.0: https://semgrep.dev/docs/licensing , https://semgrep.dev/legal/rules-license
- ClamAV (GPL-2.0; hardware requirements): https://github.com/Cisco-Talos/clamav , https://docs.clamav.net/
- GNU GPL FAQ, "mere aggregation" (sockets and pipes between separate programs): https://www.gnu.org/licenses/gpl-faq.html#MereAggregation
- Redis licences (RSALv2, SSPLv1, AGPLv3 from Redis 8): https://redis.io/legal/licenses/ ; Valkey (BSD-3-Clause): https://valkey.io/
- Keycloak brute-force detection off by default (Red Hat build of Keycloak 26.0, "Mitigating security threats"): https://docs.redhat.com/en/documentation/red_hat_build_of_keycloak/26.0/html/server_administration_guide/mitigating_security_threats
- LGPD, Lei 13.709/2018, arts. 46 and 48: https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709.htm ; Resolução CD/ANPD nº 15/2024 (incident reporting)
