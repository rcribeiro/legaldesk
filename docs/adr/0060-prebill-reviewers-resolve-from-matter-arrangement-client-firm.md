# Pre-bill reviewers resolve from the Matter route, then the Billing Arrangement, the Client and the firm

**Status:** Accepted 2026-12-05. Decided by the product owner on 2026-12-05 (Option B of the reviewer analysis, and answers Q1 to Q6).

**Amends:** ADR-0057 §5 (a section's flow was "copied at generation from the Matter's route"; it now comes from the first source in §2 below that gives someone who may review). **Follows:** ADR-0045 (Billing Arrangements), ADR-0047 (one Pre-bill per arrangement), ADR-0051 (Professional references), ADR-0053 §3 (the Matter route), ADR-0044 (Tenant Settings), ADR-0036 (Permissions), ADR-0026 (portable data), ADR-0025 (reports carry codes only).

## Context

A Pre-bill section's reviewer flow is copied at generation from its Matter's route, keeping only Users whose Profiles may review Pre-bills (`prebills.review-own` or `prebills.review-edit`, owner decision 2026-12-04). Two gates decide who is on a route and who may review, and they don't agree: Legal accepts any active Professional as an Other Reviewer, while Billing also asks for the Profile Permission. A route made of lawyers whose Profile lacks it therefore leaves the section with nobody (*Sem revisor*). On the demo, a Pre-bill had 20 such sections out of 200, and nothing warned before generation.

The legacy systems never leave a section without a reviewer:

- SISJURI v11 takes `NVL(revisor, socio_responsavel)` (`BCSFaturamento/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql:9417`), and the Sócio responsável is required on every Caso (`BCSCadastro/DMs/CasoDM.dfm:277-279`). In contract groups a member Caso uses its own Revisor and the group's Sócio responsável comes from the mother Caso (`BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql:4208, 4219`): the Matter first, the group second.
- LegalDesk 12 fills its Matter Reviewer as `nvl(PASTA.REVISOR, PASTA.SOCIO_RESPONSAVEL)` (`LegalDesk/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql:5177`), and BackOffice refuses actions on a Matter with no reviewer (`LegalDesk/.ia/BackOffice/02-recusas.md:58`).

Neither has a reviewer list on the billing rule, nor a firm-wide fallback.

Separately, the Other Reviewers had no stored order: `matter_reviewer` had no position and was read without `ORDER BY`, so "Other Reviewers in their stored order" was not deterministic across PostgreSQL and Oracle.

## Decision

1. **Order inside a Matter route** (Q1; reverses the 2026-12-02 decision that put the Responsible Partner first). A section's flow from a Matter route is the **Matter Reviewer**, then the **Responsible Partner**, then the **Other Reviewers in their stored order**, each once. The Other Reviewers get a stored position (`matter_reviewer.position`), which the Matter screen edits and the Pre-load fills from LegalDesk 12's `ORDEM_REVISAO`, then the legacy id. Time review (*Revisão por caso*, ADR-0053 §3) is unaffected: it reads who is on the route, not the order.

2. **Resolution order.** At generation, each section takes its flow from the **first** of these that gives at least one active Professional whose User may review (a source whose people may all not review is skipped as if empty):
   1. the **Matter's route** (item 1);
   2. for a child Matter (Q4), **its parent Matter's route**, in the same order;
   3. the **Billing Arrangement's reviewer list** (new, ordered), of the arrangement whose Pre-bill it is (ADR-0047). The list **replaces** the Matter route; it is not a final sign-off after it (Q2);
   4. the **Client's Responsible Partner**;
   5. the **firm default reviewer**, a new Tenant Setting `billing.defaultPrebillReviewerId` (one Professional);
   6. nobody: the section shows under *Sem revisor*, acted on by `prebills.review-edit` holders, as today.

   Each section records where its flow came from (**Reviewer Origin**: Matter, parent Matter, arrangement, Client, firm default, none), shown on the section. Delegation, second review, next and previous keep working on the copied flow, and where *Cancelar e gerar de novo* copies the canceled Pre-bill's flows, their origin goes with them.

3. **Warn, never block a section** (Q3). Generation never skips an arrangement because a section reached nobody. The firm default reviewer is, however, **required before the first Pre-bill Batch**: while it is unset, requesting a batch (or a single Pre-bill) is refused with `default-reviewer-required`, and the Tenant Settings screen says why it is needed. It can be replaced but not cleared, and a saved default who is no longer an active Professional with a User who may review counts as unset: batches are refused with `default-reviewer-ineligible` (decision 2026-12-05 under the owner's delegation), checked before *Gerar* and before *Cancelar e gerar de novo* cancels anything. Each batch's result counts, per Pre-bill, the sections that reached nobody and links to them.

4. **Saving.** The arrangement's reviewer list and the firm default accept only active Professionals with a User who may review (422 `reviewer-not-permitted`). A Matter save is never refused over Profiles; the Matter shows "Quem revisará a pré-fatura" with warnings, and its pickers mark people who may not review.

5. **A reviewer who loses the Permission or leaves** (Q6) stays on record on open Pre-bills. The Pre-bill page gets the filter *Revisor sem permissão*, and those sections can be moved along their flow or delegated in bulk. *Substituir revisor* replaces one person by another in Matter routes, arrangement lists and the firm default, after a preview.

6. **Pre-load** (Q5). The arrangement's reviewer list is seeded from LegalDesk 12's rule billing partner (`CAD_REGRA_FATURAMENTO.ID_PROFISSIONAL_RESP`) when that person's migrated User may review; otherwise it stays empty. The Migration Report counts seeded and skipped arrangements, with codes and legacy ids only (ADR-0025).

7. **Performance.** Resolution stays set-based: per Pre-bill, two queries per 500 Matters for routes, the same per 500 parents when there are child Matters, one for the arrangement's list, one for the Client (only when some section's routes give nobody), none for the Tenant Setting (cached), one per 500 Professionals and one read of who may review. About 105 indexed queries for 25,000 sections. Budgets are asserted by `[QueryBudget]` tests.

## Consequences

- A firm that sets the default reviewer can no longer generate a section with nobody unless every candidate, the default included, lost the Permission.
- The arrangement gains a child table (`billing_arrangement_reviewer`, ≤ 10 per arrangement) and the section a `reviewer_origin` column; both need PostgreSQL and Oracle migrations.
- The order change moves who is first on Matters whose Matter Reviewer differs from their Responsible Partner. Open Pre-bills keep their copied flows; only new generations follow the new order.
- `docs/specs/prebill-review.md` §3.2.1 holds the rules, examples and the delivery plan; `docs/specs/billing-arrangements.md` §1.4 the arrangement list.
