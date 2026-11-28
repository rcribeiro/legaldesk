# Specs are inferred from the legacy code by agents and gated by Parity Runs

Billing (and later other sensitive Capabilities) is not specified by people writing requirements. Instead:

1. Agents build a Rule Catalogue from the PL/SQL, Delphi, LegalDesk 12, Crystal and preference sources.
2. Agents mine historical data for Acceptance Examples.
3. Two agents independently draft each Spec, without seeing each other's draft.
4. Agents raise Suspects (possible legacy bugs) with evidence.

The Domain Expert only decides Keep / Fix / Drop on each Suspect and maintains the Regulation Reference. For tax rules, the law, not the legacy code, is the spec. Every Fix becomes an Intentional Divergence. The new implementation must pass a Parity Run against the legacy behaviour on real (anonymized) history with zero unexplained differences.

We rejected having the Domain Expert write specs by hand, because it cannot scale to ~40% of billing logic living in PL/SQL with a single expert. We also rejected a straight translation of the legacy code, because it would carry its bugs over.

## Consequences

- A running SISJURI v11 reference environment is required for the whole programme (ADR-0015).
- Each Tenant must be told before its Cutover which Intentional Divergences affect it.
