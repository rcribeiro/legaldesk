# Expression-language spike: CEL vs JsonLogic

Decision: **CEL**. See [ADR-0023](../../docs/adr/0023-cel-for-conditions-and-formulas.md). This folder keeps the evidence. The cases now live on as `tests/conformance/expressions.json`, run by both engines in `make test`. It is not part of `LegalDesk.sln` or CI.

- `cases.json`: 28 cases taken from the Legacy Solution, using synthetic values only. The sources are:
  - SISJURI v11: tax formulas, import layouts, hourly-rate, success-fee and due-date rules;
  - LegalDesk 12: profile restrictions, Gatilho conditions, dictionary attributes and monetary-correction formulas.

  There are also four safety and money cases.
- `ts/`: browser side (`@bufbuild/cel` 0.6.2, `json-logic-engine` 5.0.9). `npm install && npm start`
- `dotnet/`: server side (`Cel` 0.3.3, `JsonLogic` 6.2.0). `dotnet run -c Release`
- `compare.mjs`: browser vs server parity. `node compare.mjs`

## Results (2026-11-28)

| | CEL | JsonLogic |
|---|---|---|
| Pass in the browser | 26/28 | 24/28 |
| Pass on the server | 26/28 | 25/28 |
| Browser and server disagree | 0 | 3: `sj-tax-cents`, `money-sum-exact`, `ld-formula-months` |
| Speed, Layout Condition (browser / server) | ~1.3 µs / ~8 µs | ~0.02 µs / ~2.8 µs |

Findings:
- **CEL fails only the two raw-money cases** (`0.1 + 0.2 == 0.3`, `1234.56 * 4.65 / 100`) because it uses double, the same on both sides. With the explicit rounding rule (`money-rounded-*`) both pass. Hence the rule in ADR-0023.
- **JsonLogic** has three problems:
  - It silently returns `false` for a misspelled field and silently converts text to a number.
  - On .NET it computes with `decimal`, but in the browser with double, so the same rule shows one amount on screen and stores another.
  - `JsonLogic` 6.2.0 (.NET) returns `null` for `{"max":[{"-":[6,1]},0]}`, and a division then turns it into 0 without any error.
- `json-logic-engine` documents a "precise" decimal mode, but the npm package ships only its type definitions.
- `@bufbuild/cel` has a type checker but doesn't export it yet. cel-net has none, and lacks the `strings` extension (`substring`, `lowerAscii`), which we register as host functions.
