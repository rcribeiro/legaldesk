# CEL for Conditions and Formulas

Every **Condition** and **Formula** a Tenant configures (ADR-0019, ADR-0020) is written in **CEL**, the Common Expression Language (cel.dev). It is stored as text in the Tenant's configuration and run by the same rules in the browser and on the server:

- **Browser:** `@bufbuild/cel` (Apache-2.0). Shows or hides a field as the User types.
- **Server:** `Cel` (telus-labs/cel-net, Apache-2.0). Enforces the same rule for real.
- **Host functions:** functions the platform adds (business days, months between dates, money rounding, and later Tenant Settings and the current User) are written once per side. They live in `Configuration.Expressions`, and every one is covered by the shared cases.

We chose CEL over JsonLogic after a spike with 28 cases taken from the Legacy Solution (`spikes/expression-language/`). The cases cover:

- SISJURI v11 tax base formulas, import-layout conditions, hourly-rate and success-fee rules, and due dates;
- LegalDesk 12 profile restrictions, Gatilho conditions, dictionary `RequiredIf`/`ReadOnlyIf` and monetary-correction formulas.

| | CEL | JsonLogic |
|---|---|---|
| Cases passing in both browser and server | 26/28 | 23/28 |
| Cases where browser and server disagree | **0** | **3**, all money: the server uses `decimal`, the browser floating point. The .NET library also returns `null` for `max` over a nested rule, and the division after it silently turns that into 0 |
| Misspelled field | Error | Silently `false` |
| Text compared with a number | Error | Silently converted |
| Readable by consultants and reviewers | `matter.claimValue > 500000.0` | A JSON tree |

## Rules that follow

- **Money:** CEL has no decimal type, so both sides compute in double. A Formula that returns money must end with `roundHalfUp(x, places)` or `roundAbnt(x, places)` (NBR 5891). These round the shortest decimal form of the value, so 1.005 rounds to 1.01. The configuration engine rejects a money Formula without one. Amounts are stored as `numeric` in PostgreSQL and passed to CEL only at evaluation.
- **Billing and tax calculations are not Formulas.** Taxes, gross-up, discounts, multi-payer splits and currency conversion are product code with `decimal`, specified in the Rule Catalogue by the Domain Expert (ADR-0008, ADR-0014). Tenants choose among parameters; they don't write the arithmetic.
- **No SQL, no side effects.** A Condition or Formula reads the values it is given and returns a result. Reading other records goes through host functions that the platform defines and caches (for example, an index value by month). Writing goes through Automation actions (ADR-0020).
- **Row-level Conditions are translated to queries.** Profile restrictions must filter in PostgreSQL to keep paging and counts right. They are limited to a translatable subset (comparisons, `&&`, `||`, `!`, `in`, `startsWith`, `contains` and field paths), and the engine translates the CEL syntax tree into an EF Core query.
- **Checked on save.** The editor in Tenant Admin parses each Condition and checks every field path against the entity, its Custom Fields and its Custom Records before saving. Neither library exposes CEL's static type checker publicly yet (the JS one has it internally), so we check field paths ourselves until they do.

## Consequences

- **Both CEL libraries are young:** cel-net 0.3.3 (pre-1.0) and `@bufbuild/cel` 0.6.2.
  - cel-net lacks the CEL `strings` extension. We register `substring`, `lowerAscii` and similar ourselves.
  - The shared cases run in CI on both sides, so any difference fails the build.
  - If cel-net stalls, we can fork it (Apache-2.0) or generate CEL from the same syntax tree on the server.
- **Speed is enough:** a typical Layout Condition takes about 1 µs in the browser and about 8 µs on the server, compiled once and cached per configuration version.
- **The Configuration Translator converts at Cutover (ADR-0019):**
  - LegalDesk 12 Dynamic LINQ restrictions and Gatilho conditions;
  - dictionary `RequiredIf`/`ReadOnlyIf`/`MaskIf`;
  - workflow criteria (`Campo`/`Operador`/`Valor`);
  - SISJURI v11 `$VAR` tax formulas and import-layout conditions.

  The Readiness Scan lists what cannot be translated, so someone decides it explicitly. That covers raw SQL (SISJURI v11 `CONF_RESTRICAO`, report SQL, saved-search SQL), Gatilho action scripts, and `f*` functions that query tables without a host function.
