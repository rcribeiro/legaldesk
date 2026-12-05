# Mutation testing of the money code

Mutation testing checks the tests, not the code: [Stryker.NET](https://stryker-mutator.io/docs/stryker-net/introduction/)
(Apache-2.0) changes the code one small step at a time (a `>` becomes `>=`, a `+` a `-`, a rounding mode another one) and runs
the tests against each change, a *mutant*. A mutant the tests catch is **killed**; one they let through **survived**: a change
to the money rules that no test would notice. We run it only on the pure money code, where a silent change costs cents on an
invoice.

## Scope

Two configurations in `tests/mutation/`, one per project under test (Stryker mutates one project per run):

| Config | Project | Files mutated | Tests run |
| --- | --- | --- | --- |
| `billing.json` | `src/Modules/Billing` | `Domain/ValuationEngine.cs`, `PrebillMath.cs` (Allocation and the pre-bill math), `PrebillPayorSplit.cs`, `PayorLineShares.cs`, `PaymentTerms.cs`, `EditTotalMath.cs`, `InvoiceNumbering.cs` | `ValuationConformanceTests`, `PrebillMathTests`, `EditTotalMathTests`, `InvoiceSeriesConformanceTests`, `PaymentTermsConformanceTests`, `PrebillLayersTests`, `ExcessFeeTests`, `MinimumFeeTests`, `PayorLineSharesConformanceTests` |
| `durations.json` | `src/Modules/TimeExpense.Contracts` | `Durations.cs` | `DurationConformanceTests` |

Stryker only mutates a project the test project references directly, so `tests/Host.Api.Tests` references Billing and
TimeExpense.Contracts directly as well as through Host.Api. The test classes are pure (no database, no API host) and most of them run the shared cases in `tests/conformance/*.json`, which
the web tests also run. The tests live in `tests/Host.Api.Tests`, whose assembly fixture normally starts a PostgreSQL
container: the runs set `LEGALDESK_TEST_DATABASE=none`, so no database starts and no Docker is needed, and Stryker's
`test-case-filter` (Microsoft.Testing.Platform runner, applied by Stryker itself for xUnit v3) keeps the run to the classes
above. A test that needs a database fails at once in that mode, so a class added to the filter must be pure.

String mutations are ignored (log and error messages). Only synthetic data: the tests' own fixtures and the conformance files.

## Running it

- Locally: `make mutation` (both configs) or `make mutation CONFIG=billing`. On the dev container (2 test sessions) `billing`
  takes about 17 minutes and `durations` about 2. It is a heavy .NET job: run it alone, under the
  shared dotnet lock on the shared laptop, and delete `bin/obj` afterwards.
- In CI: the **Mutation** workflow (`.github/workflows/mutation.yml`) runs monthly and on demand (Actions › Mutation › Run
  workflow). It only reports; it never fails a build on the score.

Reports go to `artifacts/mutation/<config>/reports/` (git-ignored): `mutation-report.html` and `mutation-report.json`. In CI,
download the `mutation-report` artifact.

## Reading the report

Open `mutation-report.html`. Each file shows its **mutation score** (killed and timed-out mutants over all mutants that tests
cover) and each mutant inline, coloured by status:

- **Killed** / **Timeout**: a test caught it. Good.
- **Survived**: no test failed. Read the mutation. If it changes money, rounding, a boundary, the remainder of a spread or an
  invoice number, add a test that fails on it: a case in `tests/conformance/*.json` when the rule is shared with the web, or a
  test in the class that owns the rule. If the mutant behaves exactly like the original (an *equivalent* mutant, for example
  `>` and `>=` where both sides are never equal), leave it.
- **No coverage**: no selected test even runs that code. Either the code is covered only by database tests (out of scope here)
  or it has no test at all.

A survivor that shows a real bug is reported to the module's owner with a minimal repro; it is not fixed in a test-only PR.

## Known survivors

Survivors that remain on purpose, so a monthly reader doesn't chase them again (5 Dec 2026 baseline):

- **Equivalent**: `Durations` (`minutes < 0` for `<= 0`: 0 rounds to 0; the half test `> 60`: minutes × 100 is never an exact
  half of 60); `Allocation.Spread` (the `remainder == 0` early return, the `remainder > 0` sign, the second `parts[i] + cent` of
  the zero guard); `InvoiceSeries.Allocate`/`Skip` (ascending order and the repeated pass: either alone is enough); the cap
  comparisons at equality (`fees >= cap`, `carried > 0`, `billed > remaining`: the other branch moves 0,00); `EditTotalMath`
  zero and sign cases and the `Fraction` reduction; `ValuationEngine` floor at exactly 0 and the order of rules in one scope
  (never more than one in force); `PrebillPayorSplit`'s own-discount flag (its inverse gives the same split whenever all or no
  Payors have their own discount).
- **Unreachable defensive code**: `PrebillMath.Bounded`'s clamp and `Allocation.Spread`'s fallback: with non-negative bases a
  cut never passes a part's base (checked on 150,000 random cases); both keep the sum exact if that ever changed.
- **Not worth a test**: the 20-level guard on Parent Matter chains, tie-breaks by id between lines at the same position, and the
  duplicate entries a "use the Category rate" rule adds to the fingerprint (deterministic).
