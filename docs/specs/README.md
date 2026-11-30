# Specs

A Spec says what a Feature does, in enough detail to build and test it: behaviour, screens and API, Acceptance Examples, Pre-load, open questions and a PR-sized plan. Decisions that bind other Features go in an ADR (`docs/adr/`); the Spec links it. Wording follows `GLOSSARY.md` and `docs/terminology.md`; legacy evidence is cited as `file:line` (ADR-0014).

## Sections

Every Spec has these sections, in this order, and leaves none out (write "None" and why when a section doesn't apply):

1. **Status and scope**: the ADRs it follows, what it covers and what it does not, and a paragraph "in plain words".
2. **Terms**: new glossary terms with pt-BR, en and es.
3. **Behaviour**: rules, screens, API, permissions, audit.
4. **Volumes and performance** (mandatory, below). Written and reviewed **before any code**, including for a "small" Feature: most performance problems are decided by the first query and the first screen.
5. **Acceptance Examples**: concrete cases with synthetic data.
6. **Pre-load** (when the Feature takes over legacy tables, ADR-0016, ADR-0030).
7. **Open questions** for the Domain Expert (researched first) or others.
8. **Delivery plan**: PR-sized steps, each with its label.

## Volumes and performance (template)

Copy this into the Spec and fill every line with numbers. Mark assumptions as such and say how they will be confirmed (a Readiness Scan, the reference environment). `docs/specs/exports.md` §3 is a worked example.

```markdown
## Volumes and performance

**Expected volumes per Tenant** (rows now and in 5 years, typical and largest firm; source or assumption):
| Table | Typical now | Largest now | Largest in 5 years |

**Queries and indexes:** each query the Feature runs (list, detail, save, jobs), with its filter and order, and the index that serves it (existing or new, in both migrations). Name the queries that scan or sort the whole set and why that is acceptable.

**Pagination:** how each list or batch reads its rows (page size; keyset or a single ordered query for anything that walks the whole set; never OFFSET beyond the screens' first pages).

**Memory per request:** on the server (what is held at once: one page, one file part, never the whole set) and in the browser (rows and files held; files download straight to disk, never through fetch + Blob).

**Time and timeouts:** expected duration of each request and job at the largest volume; which run in the request (under 2 s) and which in the worker; proxy and database timeouts that apply (ALB/nginx 60 s idle, Oracle UNDO_RETENTION for long reads); limits and concurrency caps per Tenant.

**Load on others:** database connections and locks held, effect on the screens' p95 < 300 ms (PLAN), read replica use.

**How it is tested:** unit and integration tests on PostgreSQL and Oracle, and the performance suite case (synthetic data at the largest volume, the budgets it asserts, nightly or weekly).
```

A reviewer rejects a Spec whose Volumes and performance section is missing or has no numbers, and an implementation PR whose queries, page sizes or memory differ from it without updating the Spec.
