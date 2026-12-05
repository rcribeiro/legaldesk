# Pre-bill reviewers: where they are set up, and how we make sure none is missing

Analysis for the product owner, 5 Dec 2026, moved here from a working note the same day. Analysis only: nothing is built; the decisions in §1 and the questions in §8 are open until the owner and the Domain Expert answer them. Legacy paths are abbreviated as follows:

- `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`
- `SYNC` = `LD/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql`
- `BODDL` = `LD/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql`
- `S11` = `/mnt/e/Projetos/sisjuriv11`
- `OBJ` = `S11/BCSFaturamento/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql`
- `VIEW` = `S11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql`

## 1. Decisions for you (short)

| # | Decision | My recommendation |
|---|---|---|
| R1 | Which option | **Option B**: a reviewer list on the Billing Arrangement, the Matter's route overrides it, and a firm-wide default reviewer comes last |
| R2 | What "the Matter overrides the arrangement" means | The Matter's route is used **when at least one person on it may review**. If nobody on it may review, the section falls through to the arrangement's list, so a route full of lawyers can no longer leave a section with no reviewer |
| R3 | The order after that | Matter route, then the arrangement's list, then the Client's Responsible Partner, then the firm's **default Pre-bill reviewers** (a Tenant Setting), and only then *Sem revisor* |
| R4 | Block or warn when nobody may review | **Warn and never block.** The default reviewers make a section with nobody almost impossible. The batch preview and the batch result count the sections each step filled. Blocking would be a new Billing Issue (business rule: Domain Expert, §8 Q3) |
| R5 | Validation when saving | The arrangement's list and the firm default accept only people who may review (422). A Matter save is **never** refused over Profiles. The Matter instead shows "Quem revisará a pré-fatura" with a warning, and its pickers mark people who may not review |
| R6 | People who leave or lose the Permission | They are skipped at generation (already so). Open sections keep them on record and the billing team acts or delegates (O11 default). New: a **Reviewer Check** lists every Matter and arrangement that would fall through, and a bulk **"Substituir revisor"** replaces one person on all of them |
| R7 | Payors | **No reviewer per Payor.** Sections are per Matter, not per Payor, and neither legacy system has one (§3) |
| R8 | Order inside the Matter route | **Check the 2 Dec decision.** Both legacy systems put the **Matter Reviewer first** and use the Responsible Partner only when there is none. We put the Responsible Partner first (§3.1; Domain Expert, §8 Q1) |
| R9 | A bug to fix in any option | Other Reviewers have **no stored order**. The flow's order after the first two people is whatever the database returns (§2.2) |

Effort for Option B: about **8 PRs, 6 to 8 working days** of agent time with reviews (§7).

## 2. What we have today

### 2.1 How the platform builds the flow

At generation, each section copies its flow from the Matter's route:

- the order is Responsible Partner, then Matter Reviewer, then Other Reviewers;
- it keeps only active Professionals with a User whose Profiles grant `prebills.review-own` or `prebills.review-edit`;
- the code is `src/Modules/Billing/Application/Prebills/PrebillReviewerFlows.cs:20-39`, and the Permission check is `PrebillReviewerRights.cs:30-40`.

When nobody is left, the section has no reviewer. It shows under *Sem revisor*, and only `prebills.review-edit` holders can act on it (`docs/specs/prebill-review.md` §3.2).

Nothing else feeds the flow: no arrangement, Client, Office or firm default. The arrangement's `billingAttorney` field from the Spec is not built yet, so `Prebill.BillingAttorneyId` is always null (`src/Modules/Billing/Domain/PrebillDraft.cs:38`).

Why Pre-bill 9 has 20 sections with no reviewer: two different gates decide who may review, and they don't agree.

- **Gate 1, the Professional.** Legal lets a Professional be a Responsible Partner or Matter Reviewer only if they are flagged partner or reviewer (ADR-0051 §4). It accepts **any** active Professional as an Other Reviewer (`docs/specs/time-review-by-matter.md:48`).
- **Gate 2, the Profile.** Billing then also requires the User's Profile to hold `prebills.review-own` or `prebills.review-edit` (owner, 4 Dec, O11). Advogado does not.

So a route made of lawyers passes gate 1 and fails gate 2, and nothing warns before generation.

### 2.2 Bug: Other Reviewers have no order

- The table `matter_reviewer` has no position column (`src/Modules/Legal/Domain/MatterReviewer.cs`).
- `ReviewersAsync` reads it without `ORDER BY` (`src/Modules/Legal/Application/PersonService.cs:360-361`).

So "Other Reviewers in their stored order" (`prebill-review.md` §3.2) is not deterministic today. *Passar ao próximo revisor* can go to a different person on PostgreSQL than on Oracle. Every option below fixes this first.

### 2.3 The Matter route also drives Billing Review of time

The same three fields decide who reviews Time Entries in *Revisão por caso* (ADR-0053 §3). That screen reads the read model `matter_review_route`. Any option that adds a **second, separate** Pre-bill list on the Matter splits these two meanings (Option D).

## 3. What the legacy systems do

### SISJURI v11: one reviewer per section, never empty

- A section's reviewer is `NVL(revisor, socio_responsavel)`: the Caso's **Revisor** first, else its **Sócio responsável** (`OBJ:9417`, inserting `RCR.PRE_FATPASTA.REVISOR`). The pre-bill header's reviewer is the Sócio responsável (`OBJ:9385`).
- The Sócio responsável is **required** on every Caso (`S11/BCSCadastro/DMs/CasoDM.dfm:277-279`, `Required = True`). So the fallback always exists, and a section with no reviewer can't happen. The pre-bill list even joins the reviewer without an outer join (`S11/BCSFaturamento/Forms/OperacaoPreFaturaF.pas:317`): a pre-bill with no reviewer would not show at all.
- **Contract groups, which our arrangements replace:**
  - a member Caso uses **its own** Revisor (`VIEW:4219`, with the comment *"FCA 2020-05-08 Deve considerar o revisor do caso filho"*);
  - the Sócio responsável comes from the **contract's mother** Caso (`VIEW:4208`).
  - Together this is "the Matter first, the group second", which is your rule.
  - Parent and child groups (*mãe/filho*) and tabelado groups use the **mother's** Revisor instead (`VIEW:4171, 4243, 4268`).
- **Who can be picked:** only Professionals flagged Revisor or Sócio who haven't left (`S11/BCSCadastro/Frames/CasoCadastroFA.pas:1429, 1459`).
- **By practice area:** the preference `REVISORPORAREA` narrows the picker to the Client's partners for the area (`SSJR.CAD_SOCIO_AREA`, same file :1440-1452). This is a picker filter, not a fallback.
- **What SISJURI lacks:**
  - no flow: one person per section;
  - no Client-level reviewer;
  - no check that the reviewer is still active when the pre-bill is generated.

### LegalDesk 12

- **Matter Reviewer at sync.** LegalDesk 12 fills the Matter Reviewer as `nvl(PASTA.REVISOR, PASTA.SOCIO_RESPONSAVEL)` (`SYNC:5177`). Its section reviewer is `nvl(PRE_FATPASTA.revisor, PRE_FATURA.revisor)` (`SYNC:21706`). Both put the Revisor first.
- **The flow table.** `FAT_PREFATURA_REVISORES` holds the flow, with `ORDEM` and `REVISANDO` (`LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql:13167-13183`). The code moves along it (`LD/WebAPI/Controllers/OData/PreFaturaCasoViewsController.cs:1325-1432`) and reads it in order (`LD/WebAPI/Controllers/OData/PreFaturaViewsController.cs:222-254`).
- **Nothing in either repository writes that table.** No insert exists in any SQL script, and no C# `Add` does it. The sync only deletes from it (`SYNC:21661, 21847, 22029`). So where the flow's order comes from is still unknown (open question O2).
- **BackOffice ordering, never used.** BackOffice added `TIPO_REVISOR` (1|2), `TIPO_REVISAO` (1|2|3) and `ORDEM_REVISAO` to `CAD_CASO_REVISORES` (`BODDL:178-222`; `LD/Model/Models/CasoRevisor.cs:59-76`). No screen or rule uses them.
- **BackOffice rules have no reviewer.** `CAD_REGRA_FATURAMENTO` (our arrangement) has only `ID_PROFISSIONAL_RESP` (`BODDL:4123`). That is the billing partner, which becomes our arrangement's `billingAttorney` (`docs/legacy/billing-arrangements-research.md:38`). BackOffice takes the reviewer from the Matter (`FAT_PREFAT_CASO_BKO.ID_REVISOR_BASE`, `BODDL:11291-11302`). It refuses actions on a Matter with no reviewer (`REVISOR_DO_CASO_NAO_REGISTRADO`, `LD/.ia/BackOffice/02-recusas.md:58`).
- **Payor overrides have no reviewer.** The only person on them is the collections contact, `ID_PROFISSIONAL_COBRANCA` (ADR-0045 §4).

**Takeaway.** Neither legacy system has an arrangement-level reviewer list. SISJURI's contract groups behave as "the member's reviewer, else the group's partner", which is your rule. A reviewer list on the arrangement is new, and that is fine: it is what makes the rule explicit and checkable.

## 4. The design questions, answered once for all options

### 4.1 Where a flow can live, and in what order

1. **Matter.** Its route: Responsible Partner, Matter Reviewer, Other Reviewers, now in a stored order.
2. **Billing Arrangement.**
   - The arrangement is the one **whose Pre-bill it is**: a Pre-bill is always one arrangement's (ADR-0047).
   - A Matter whose fees are on A and expenses on B therefore uses A's list on A's Pre-bill and B's list on B's Pre-bill, which is correct and deterministic.
   - An arrangement that covers 12 Matters applies its list to each of those Matters whose own route gives nobody who may review.
3. **Client.** Its Responsible Partner, read at generation. It already seeds new Matters, and SISJURI shows it on every pre-bill (`OperacaoPreFaturaF.pas:304`). Copying a Client-level list into arrangements is not needed.
4. **Tenant default.** A new Setting, "Revisores padrão de pré-faturas": an ordered list of Professionals who must be able to review. It is the floor that stops sections being left with nobody.
5. **Office default.** Not now. It is useful only for multi-office firms that want each billing office's partner, and it can be added later as an override of the Tenant default keyed by the Pre-bill's billing office.

Each section stores **where its flow came from** (Matter / Regra / Cliente / Padrão do escritório), shown as a chip on the section. This lets a User see why someone is reviewing.

**Child Matters** ride their parent's arrangement (`billing-arrangements.md` §2 rule 16). I propose this order: the child's own route, then the parent Matter's route, then the arrangement. SISJURI does the opposite for *mãe/filho* (it uses the mother's reviewer), so this goes to the Domain Expert (§8 Q4).

### 4.2 Ordered Professionals, roles, or both

- **Matter:** named Professionals in their roles, as today, plus the new order.
- **Arrangement and Tenant default:** an ordered list of named Professionals (Option B).
- **Role steps** such as "the Matter's Responsible Partner" or "the arrangement's billing attorney" are more powerful: they survive turnover and avoid typing the same names on 2,000 arrangements. They also add a small expression language to explain and test (Option C). They can be added later without migrating data.

### 4.3 People who leave or lose the Permission

- **At generation:** skipped, and the next step takes their place (already so). Whether someone may review is read from all their Profiles; acting reads the Active Profile (O11).
- **On open Pre-bills:** they stay the reviewer on record, as the O11 default.
  - New filter *Revisor sem permissão* on the Pre-bill page, and the same count on the Pre-bills list, so the billing team sees them.
  - Bulk *Passar ao próximo revisor que pode revisar* and *Delegar* on those sections.
  - No automatic move, which keeps the audit trail simple.
- **On the setup:** the Reviewer Check (§4.6) lists every Matter and arrangement whose list depends on that person. *Substituir revisor* (X → Y) previews, then replaces X in Matter routes, arrangement lists and the Tenant default in one background job with history. LegalDesk 12 and SISJURI make you edit Casos one by one.

### 4.4 Validation when saving

- **Arrangement list and Tenant default:** each person added must be an active Professional with a User who may review. Otherwise 422 `reviewer-not-permitted`, and the picker lists only eligible people. A saved member who later loses the Permission stays saved, with a warning.
- **The arrangement's "Atenção antes de faturar" box** (like `payor-without-address`): a new warning `no-prebill-reviewer` when any covered Matter would reach nobody before the Tenant default. It does **not** change *Ready to bill*.
- **Matter save is never refused over Profiles.**
  - Permissions change in Identity at any time, and a Matter is often opened before billing is set up.
  - The Matter's Billing card shows "Quem revisará a pré-fatura" for this month, per arrangement, with its origin and warnings ("Bruno não pode revisar pré-faturas: perfil sem a permissão").
  - The pickers mark such people with a badge.
  - The 422s that exist today stay (partner or reviewer flag, ADR-0051).

### 4.5 A check before generation

- **Preview.** The batch preview (`prebill-batches.md` §3.7, ≤ 2 s) gets a second, separate request that streams "Revisores: 180 casos pelo revisor do caso, 15 pela regra, 5 pelo padrão do escritório, 0 sem revisor", each count linking to the list. It is separate so the 2-second preview contract stays.
- **Result.** The batch's unit rows and its result show the same counts.
- **Blocking is not proposed.** If you want it, add a Tenant Setting `billing.prebillWithoutReviewer`: `warn` (default) or `block`. With `block`, a section reaching nobody raises a Billing Issue `no-prebill-reviewer`, which skips that arrangement's Pre-bill (Billing Issues block by definition, BA §13). This is a business rule (§8 Q3).

### 4.6 Readiness Scan, Data Issues and the Reviewer Check

- **No Data Issue.** The record is valid, and only the Profile decides, as `prebill-review.md` §6 already says.
- **Readiness Scan** (counts and codes only, ADR-0025): Matters whose migrated route has no User who may review, and Matters whose route has a Professional with an exit date. Run it once Profiles are aligned.
- **Reviewer Check** (new, always available), Faturamento › Pendências or Administração:
  - runs in the Worker over every open Matter and active arrangement;
  - result: the list of those that would fall to the Client step, the default or nobody, with *Corrigir* links and an export (ADR-0048);
  - a Home Dashboard count follows the Billing Issues pattern;
  - the Matters list gets a filter *Sem revisor que pode revisar* (through `matter_review_route` and the set of Professionals who may review).

### 4.7 Fallback when everything is empty

Client's Responsible Partner, then the Tenant default, then *Sem revisor*. *Sem revisor* stays as the last net, acted on by `prebills.review-edit` holders. With the Tenant default filled, it is reached only if every default reviewer also lost the Permission. The Setup Checklist asks for the default before the first batch.

### 4.8 Delegation and second review

- Flows are copied at generation, so delegation, *Assumir*, *Pedir segunda revisão*, next and previous work on the copied flow unchanged (§3.2).
- The delegation and second-review pickers list the arrangement's reviewers first, then everyone who may review.
- *Cancelar e gerar de novo* keeps copying the old flows (§3.3), and the origin goes with them.
- An open extension: an arrangement list that runs **after** the Matter's route rather than instead of it, a "billing partner signs off last" pattern. This is a second mode on the arrangement (§8 Q2). Today *Pedir segunda revisão* covers it by hand.

### 4.9 Screens

| Where | What |
|---|---|
| Matter form | Other Reviewers become drag-to-order. Badge "não pode revisar pré-faturas" in the three pickers |
| Matter › Billing card | Read-only "Quem revisará a pré-fatura": the resolved flow per arrangement this month, with its origin and warnings |
| Arrangement form | New tab **Revisão** with an ordered reviewer list and a live summary: "12 casos: 9 pelo revisor do caso, 3 por esta regra, 0 sem revisor" |
| Arrangements list | Bulk "Definir revisores da pré-fatura…" (≤ 500 inline, more in the Worker) |
| Matters list | Bulk "Alterar revisores…" (set Responsible Partner or Matter Reviewer, add or remove Other Reviewers); filter *Sem revisor que pode revisar* |
| Administração | Tenant Setting for the default reviewers. *Substituir revisor* with preview |
| Batch | Reviewer counts in the preview and the result |
| Pre-bill | Origin chip per section; filters *Sem revisor* (exists) and *Revisor sem permissão* |

Every item gets its Feature Guide section, tour step, field help, empty and disabled texts in pt-BR, en and es.

## 5. Options

### Option A: fallbacks only (no arrangement list)

Fix the order. At generation, use the Matter route, then the Client's Responsible Partner, then the Tenant default, then *Sem revisor*. Add the origin chip, the batch counts, the Billing card panel and the Reviewer Check.

- **For:** smallest, and touches no arrangement screen.
- **Against:** it does not give you what you asked for, a reviewer set on the arrangement. A group of 12 Matters billed together can't name "who reviews this deal" except through each Matter or the firm default.
- **Effort:** about 5 PRs, 3 to 4 days.

### Option B: arrangement list, the Matter overrides it, firm default last (recommended)

Option A plus an ordered reviewer list on the Billing Arrangement, used when the Matter's route gives nobody who may review. It also adds the arrangement's readiness warning, the bulk actions, *Substituir revisor*, and seeding from migration (§6).

- **For:**
  - It is your rule, and it matches SISJURI's contract groups ("member's reviewer, else the group's partner", `VIEW:4208, 4219`).
  - It is deterministic per Pre-bill, because the Pre-bill's arrangement is known.
  - It costs one query per Pre-bill.
  - The Matter route keeps one meaning for time review and Pre-bills.
- **Against:**
  - Names are typed on each arrangement, though bulk actions and *Substituir revisor* soften turnover.
  - Most Matters have a Responsible Partner, so the arrangement list mostly acts as a safety net, not as the main source.
- **Effort:** about 8 PRs, 6 to 8 days.

### Option C: flow templates with role steps (B, more expressive)

As B, but the arrangement and the Tenant default hold steps that are either a Professional or a role: Matter route, Matter Reviewer, Client's Responsible Partner, arrangement's billing attorney. Office defaults are included, and so is the "after the Matter's route" mode.

- **For:**
  - One firm-wide template such as "Matter Reviewer → billing attorney" covers 2,000 arrangements without typing names.
  - It survives turnover.
  - It is closest to how big firms describe their process.
- **Against:**
  - More to explain ("why is X reviewing?"), more tests, and a resolution order that is harder to read.
  - The billing attorney field on arrangements and Clients isn't built yet, so it waits for the Client billing slice.
- **Effort:** about 11 PRs, 9 to 11 days.

### Option D: a separate Pre-bill flow on the Matter, apart from the time-review route

The Matter gets a second list, "Revisores da pré-fatura", independent of Responsible Partner, Matter Reviewer and Other Reviewers. The arrangement list and defaults are as in B.

- **For:** full freedom per Matter.
- **Against:**
  - Two reviewer lists on every Matter, which will drift.
  - It breaks the shared rule that Pre-bill and *Revisão por caso* edits follow the same route (ADR-0053, ADR-0057), and "own time" checks would need to know which list applies.
  - It is a migration with no legacy source.
  - LegalDesk 12's unused `TIPO_REVISAO` hints at this idea but never shipped it.
- **Effort:** about 13 PRs, 11 to 14 days.
- **Not recommended.**

## 6. Migration

- **Matter routes** are migrated already (ADR-0051 §6). New: migrate the Other Reviewers' order from LegalDesk 12 `CAD_CASO_REVISORES.ORDEM_REVISAO` where filled. Otherwise order them by `DATA_INCLUSAO`, then legacy id.
- **Arrangement list from SISJURI:** the group mother's `SOCIO_RESPONSAVEL` when it differs from the members' own reviewers. This reproduces SISJURI's fallback exactly (`VIEW:4208` with `OBJ:9417`).
- **Arrangement list from LegalDesk 12:** BackOffice rules have no reviewer. Seeding the list from `CAD_REGRA_FATURAMENTO.ID_PROFISSIONAL_RESP` (the billing partner) is plausible but is a business choice (§8 Q5). The default is to leave it empty and let the Tenant default cover it.
- **No `FAT_PREFATURA_REVISORES` rows** are migrated: open legacy pre-bills are not migrated (ADR-0055 §6).
- **Readiness Scan:** counts per §4.6, and counts of how many SISJURI sections would have reached the Sócio responsável, so the firm sees how often the fallback mattered.

## 7. Volumes and performance (resolution at generation)

- **Section volume.** A large Pre-bill may have **25,000 sections** (hundreds of Matters is the norm; 25k is the stress case).
- **Queries per Pre-bill** (Option B):
  - Matter routes: 2 per 500 Matters, so 100 for 25k, as today (`IMatterDirectory.ReviewersAsync`);
  - child Matters' parent routes: 2 per 500 parents, only when there are children;
  - the arrangement's list: 1, since the arrangement is already read;
  - the Client's Responsible Partner: 1, one Client per arrangement;
  - the Tenant default: 0 queries (`ITenantSettings`, cached);
  - Professionals: 1 per 500 distinct people;
  - who may review: 1 Identity read for the whole set, as today.
  - About 105 indexed queries for 25k sections, roughly 1 to 2 s on PostgreSQL, inside the unit's transaction budget.
- **Writes:** one `prebill_reviewer` visibility row per flow member, about 2 per section, so about 50k rows, inserted in batches (EF batching, already the case).
- **Memory:** routes about 200 B per Matter, about 5 MB for 25k. The flow text is ≤ 1,400 characters per section (`PrebillMatter.FlowMaxLength`).
- **New storage:**
  - `billing_arrangement_reviewer` (arrangement, position, Professional), ≤ 10 per arrangement, about 0 to 2 typically, so ≤ 4M rows in 5 years at 2M arrangements. Indexed `(professional_id)` for the Reviewer Check and *Substituir revisor*. Loaded with the arrangement;
  - a `position` column on `matter_reviewer`;
  - a `reviewer_origin` column on `prebill_matter`.
  - All of these need both migrations (ADR-0026).
- **Batch preview counts:** the same resolver over the Matters with items, chunked by 500, in its own request so the main preview keeps ≤ 2 s.
- **Reviewer Check:** in the Worker, keyset over Matters (`ReviewersAfterAsync`, 1,000 a page), with the set of who may review read once. 300k Matters is 300 pages in about a minute. Results stream to an export (ADR-0048). No OFFSET.
- **Bulk changes:** ≤ 500 inline. More, and *Substituir revisor*, run in the Worker in chunks of 500, each chunk one transaction with history. `matter_review_route` is refreshed through the existing handler.
- **Query budgets:** the Matter save and the arrangement editor each gain at most 1 query, written in the Spec's Volumes section.

## 8. Questions for the Domain Expert and you

1. **Order inside the Matter route (Domain Expert; challenges your 2 Dec decision).** SISJURI uses the Revisor first, the Sócio responsável only as fallback (`OBJ:9417`). LegalDesk 12 copies that (`SYNC:5177, 21706`). We put the Responsible Partner first. Should the Matter Reviewer come first?
2. **Override or append (you).** Should an arrangement list replace the Matter's route (my default) or come after it as a final sign-off? Or should it be a choice per arrangement?
3. **Block or warn (Domain Expert, business rule).** May a firm generate a Pre-bill whose section has nobody who may review? My default: warn, and the Tenant default fills it. A Setting allows blocking.
4. **Child Matters (Domain Expert).** Child's own route, then parent's, then the arrangement? SISJURI uses the mother's reviewer for *mãe/filho* (`VIEW:4243, 4268`) but the member's own for contract groups (`VIEW:4219`).
5. **LegalDesk 12 migration (Domain Expert).** Should the rule's billing partner (`ID_PROFISSIONAL_RESP`) seed the arrangement's reviewer list?
6. **Reviewer losing the Permission on an open Pre-bill (you; O11 default).** Keep them on record with the new filter and bulk actions (my default), or move to the next who may review automatically?

## 9. Plan for Option B (PR-sized)

1. `fix`: Other Reviewers get a stored order (`position`, both migrations, drag-to-order UI, Pre-load order); `ReviewersAsync` reads in order. Small.
2. `feature`:
   - the resolver chain (Matter → Client's Responsible Partner → Tenant default → nobody) with `reviewer_origin` on the section;
   - the Tenant Setting for default reviewers;
   - the origin chip and the filters *Sem revisor* / *Revisor sem permissão* on the Pre-bill;
   - guide and tour.
3. `feature`: the reviewer list on the arrangement (table, API, history, *Revisão* tab, `no-prebill-reviewer` warning, guide and tour) and the arrangement step in the resolver.
4. `feature`: the Matter Billing card panel "Quem revisará a pré-fatura" and the eligibility badges in the pickers.
5. `feature`: reviewer counts in the batch preview and result.
6. `feature`: the Reviewer Check (Worker, export, dashboard count), the Matters list filter, and the Readiness Scan counts.
7. `feature`: bulk "Alterar revisores…" and "Definir revisores da pré-fatura…", plus *Substituir revisor* with preview.
8. `feature`: Pre-load of the SISJURI group partner into arrangement lists, and the LegalDesk 12 Other Reviewers' order.

Steps 1 and 2 alone end the "20 of 200 sections with nobody" problem in the demo, once the Tenant default is set. That makes them a good first drop while the questions in §8 are answered.
