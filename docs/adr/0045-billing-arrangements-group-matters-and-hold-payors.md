# Billing Arrangements: how a Client's Matters are billed, who pays, and which arrangement bills each item

**Status:** Accepted by the product owner on 2026-11-29 (decisions marked *Decided 2026-11-29*; §8's Valor Mínimo and Misto, §11 Billing Issues and the discount limit were decided the same evening). Amends ADR-0024 (Payors on the Matter, "Next slices: billing settings per Client and Matter") and ADR-0035 §7 (Invoice Contacts per Matter Payor; delivery address). Asks PR #48 (ADR-0037, e-billing) and PR #49 (ADR-0039, rate rules) for the changes listed under *Consequences*. The legacy research is `docs/legacy/billing-arrangements-research.md` ("research"); the behaviour, Acceptance Examples and implementation plan are in `docs/specs/billing-arrangements.md`.

The product owner pointed out a missing entity. LegalDesk 12 users know it as **Regra de Faturamento** (also "Contrato de Faturamento"): it takes out of the SISJURI v11 Caso what tells the system how billing works, who the Payors are and where the invoice goes, and applies it to many Matters at once.

What the research found:

- **Every legacy shape bills a group of Matters with one set of terms.** SISJURI v11 keeps the terms on the Caso and groups Casos by pointing at a "mother" Caso, whose conditions and payors are then used (`CONTRATO`, `PASTAMAEFILHO`; research §4.2-4.3). LegalDesk 12 copies that grouping into `CAD_CONTRATO` (§3), and its BackOffice edition turned it into a real entity, `CAD_REGRA_FATURAMENTO`, with Matters, payors, contacts, fixed fees and caps, from which its new Pre-bill engine emits one Pre-bill per rule (§2).
- **The same Matter is billed in pieces.** SISJURI bills the expenses or flat-fee services of several Casos on their own invoice, apart from their fees (`PASTADESPESA`, `PASTABELADO`, research §4.2), and LegalDesk 12 lets a Matter sit in several rules (§2.3). The product owner confirmed that firms commonly bill fees and expenses at different moments under different arrangements.
- **One Invoice is split among one set of Payors.** So the Payors, their shares and the people who receive the invoice belong to the group, not to each Matter.
- **Rates, success-fee conditions, the service table and the time/expense blocks stay on the Matter** in all three shapes (§7).

Today the platform has Payors on the Matter (ADR-0024, `MatterPayor`) and plans Invoice Contacts on the Matter's Payors (ADR-0035 §7). Billing has not started, so this is the moment to move them.

## Decision

### 1. The Billing Arrangement

- A **Billing Arrangement** (pt-BR *Regra de faturamento*, es *Acuerdo de facturación*; *Decided 2026-11-29*) belongs to **one Client** and bills **some kinds of billable items of some of that Client's Matters**. It says how they are billed and who pays.
- It lives in the **Billing** module (`billing_arrangement` and children), next to the Rate Tables of ADR-0039. It references Clients, Matters and Persons with cross-module foreign keys (ADR-0031); Billing registers after Legal and Time & Expense.
- It has a **code** (sequential per Tenant; migrated rows keep their legacy code, ADR-0016) and a **name** unique per Client.

### 2. Billing Coverage: each billable item is billed by exactly one arrangement (*Decided 2026-11-29*)

- Billable items come in four **Item Kinds**: **fees** (Time Entries, and everything the Fee Type computes from them or instead of them: fixed fees, caps, minimums), **flat-fee services** (tabelado), **expenses**, and **success fees** (from the Matter's success-fee conditions).
- An arrangement's **Billing Coverage** is a list of rows *(Matter, Item Kind, from month, optional to month)*. A Matter is a member of an arrangement when the arrangement covers at least one of its Item Kinds.
- **The rule:** for a given Matter, Item Kind and month, **at most one** coverage row applies. Two arrangements can bill the same Matter (fees under one, expenses under another), but never the same kind of item for the same month.
- **Routing:** an item goes to the arrangement whose coverage of its Matter and Item Kind includes the item's month (a Time Entry's day, an expense's date, a service's date, a success-fee entry's date). Months, not days, as Matter Rate Terms (ADR-0039) and SISJURI's monthly history (`CAD_PASTA_HIST`, research §4.1) do.
- **Not covered means not billed.** An item whose Matter, kind and month no coverage includes is listed on the Matter and on the Unbilled report as "not covered by any Billing Arrangement" and never reaches a Pre-bill. Recording it is still allowed (blocks stay on the Matter).
- **Validation, on the server:** saving coverage that overlaps another coverage of the same Matter and Item Kind is refused (`coverage-overlap`, naming the other arrangement and months). The save locks the Matter's coverage so two concurrent saves can't both pass. Portable SQL can't express "no overlapping month ranges" on both PostgreSQL and Oracle, so this is an application rule; uniqueness of identical rows is a database constraint (ADR-0003, ADR-0026).
- **Fixed-fee instalments** belong to the arrangement that defines them; they are allocated to the Matters whose **fees** it covers in the instalment's month.
- **A new Matter gets its own arrangement covering all four kinds from its opening month,** unless the User picks existing arrangements of the same Client for some or all kinds. The new arrangement copies the Client's billing defaults and has the Client's Person as its only Payor at 100% (today's Matter default, ADR-0024).
- **Moving coverage** (for example "from 2027-01, this Matter's expenses go to the Monthly Expenses arrangement") ends the old row at the previous month and starts the new one, with a reason, recorded in both arrangements' history. Unbilled items of earlier months stay with the old arrangement unless the User picks an earlier start month.

### 3. What lives where

| Lives on | Settings |
|---|---|
| **Client** | Defaults that new arrangements copy: Billing Currency, invoice and cover-letter language, billing office, billing attorney, payment method, bank account, gross-up, standard discount, non-billable Activity Types and expense types. The **E-billing Profile** (ADR-0037). |
| **Billing Arrangement** | Fee Type; Billing Currency; invoice and cover-letter language; billing office; billing attorney; payment method and bank account; invoice template; gross-up; ISS setting; closing type; service code; whether a draft invoice is required (and its approval days); **invoice presentation** (§6); **billing stopped** per Item Kind with a reason; fees and expenses on separate invoices; **discounts** (§5); overall cap and per-invoice cap; fixed-fee terms and instalments; non-billable Activity Types and expense types; latest day of the month for Pre-bills; whether instalments need approval; invoice narrative and internal notes; **Payors** with shares and **Invoice Contacts**; the e-billing settings that apply to a whole invoice (§7); its **Billing Coverage**. |
| **Coverage row** | Matter, Item Kind, months; for fees, an optional **Matter discount** (§5). How a shared fixed fee is split among Matters for reports is not stored here: it belongs to Analytics (§8). |
| **Matter** | Parent Matter (legal), Matter Rate Terms and Rate Rules (ADR-0039), service table, success-fee conditions, time and expense blocks, its e-billing **client matter ID**, its own billing note. |

Values are copied from the Client when an arrangement is created, never inherited live (*Decided 2026-11-29*): changing a Client default doesn't silently change how existing arrangements bill. A "propagate to open arrangements" action, with a preview, comes with the Client billing slice.

### 4. Payors and Invoice Contacts move to the arrangement

- **Payors** belong to the Billing Arrangement: each a Person, at a billing address of its own, with a share; the shares add up to exactly **100.00%**, and a Person appears once. This is ADR-0024's rule, moved; SISJURI's engine already uses the group mother's payors (OBJ:14702, 14754-14762).
- **Invoice Contacts** (ADR-0035 §7) hang off the arrangement's Payors, unchanged otherwise: a Person, the e-mail used and optionally a delivery address and phone, exactly one primary. LegalDesk 12 BackOffice puts the payor's contact and sending e-mail on the rule payor (`ID_CONTATO`, `EMAIL_ENVIO`, BO:5619, 5635); SISJURI's invoice copies (`RCR.COPIAFATURA`) become non-primary Invoice Contacts.
- **The invoice and the NFS-e go to the same address by default** (*Decided 2026-11-29*): the Payor's billing address, which the Pre-load takes from LegalDesk 12's payor contact address (`ID_PESSOAEND_CONTATO`, `docs/specs/migration-clients-matters.md`). An Invoice Contact's delivery address is filled only when the invoice is mailed somewhere else. This amends ADR-0035 §7.
- Each Payor carries its **PO number** (LegalDesk 12 `PO_NUMBER` on the rule payor, BO:5638) and, with Billing, the IBS/CBS fields ADR-0024 announced (SISJURI keeps them per payor, `CAD_MULTIPAYER_PASTA`).
- **Per-Payor overrides** (*Decided 2026-11-29*), as LegalDesk 12 BackOffice designed them (`CAD_REGRA_FATURAMENTO_PAGADOR`, BO:5586-5871; that work stopped half-way, which is why no firm uses them yet): **discount, gross-up, Billing Currency, invoice and cover-letter language, invoice template, payment method, billing office, bank account, billing professional, ISS setting, closing type, service code, whether instalments need approval and whether a draft invoice is required**. Each is an **optional override on the arrangement's Payor that falls back to the arrangement's value**, never to the Client's, so the Payor shows its **effective value** and where it comes from ("da regra" / "deste pagador"). Each Payor receives its own Invoice for its share, and its overrides apply to that Invoice; a Payor discount replaces the arrangement's percentage discounts on that Payor's Invoice (§5).
- `MatterPayor` leaves the Matter. `Matter.MovePayors` (the Person merge) becomes the arrangement's merge handler (ADR-0035 §6).

### 5. Discounts: everything SISJURI v11 does, every discount visible on the invoice (*Decided 2026-11-29*)

SISJURI combines four discounts, on fees only (research §4.6): a **standard %** per Caso, an **invoice discount** typed at emission that replaces the standard ones and is spread by fee value, the **cap excess**, and a **discount on the minimum** of a Valor Mínimo Caso. The platform keeps all four with the same arithmetic, and adds flexibility under one rule: **every discount is a line of its own on the Pre-bill and the Invoice, with its label, its base and its amount** (or, for a discount the firm chooses not to itemise, a sentence stating it, such as "Desconto contratual de 10% aplicado"). Discounts are never folded into rates; a Rate Rule (ADR-0039) changes a rate and is not a discount.

- **Arrangement discounts:** a list, each with a label printed on the invoice, a **percentage or a fixed amount**, the Item Kinds it applies to (fees by default; services or expenses allowed), optional months of validity and, for a percentage, whether it applies to all covered Matters or only some.
  - The SISJURI **standard discount** is a percentage on fees for all Matters; a **Matter discount** on a fees coverage row replaces it for that Matter, which is exactly SISJURI's per-Caso `DESCPADRAO` (research §4.6). The migration sets these.
  - A **fixed-amount** discount (for example "R$ 1.000,00 de desconto por mês") is spread over the invoice's Matters in proportion to their fees, as SISJURI spreads an invoice discount.
- **Payor discount** (§4): when a Payor has its own discount, it replaces the arrangement's percentage discounts on that Payor's Invoice; cap excess, fixed amounts and the invoice discount still apply.
- **Invoice discount** on a Pre-bill, by a reviewer: an amount or a percentage of the fees, with a label. By default it **replaces** the arrangement's percentage discounts on that invoice (SISJURI's behaviour); the reviewer can instead **add** it. Spread by fee value.
- **Cap excess** and the **discount on the minimum** come from the Fee Type's method and are shown as their own lines ("Valor acima do limite contratual", "Desconto sobre o valor mínimo"). SISJURI applies that % to the fixed minimum, not to the excess (OBJ:12776-12782, research §4.6-4.7).
- **Base and order:** as in SISJURI, a percentage is computed on the **fees before any discount** (`descontoincond = descpadrao / 100 × valorh_faturado`, OBJ:13066; the variant that first subtracted the cap excess is commented out at :13065), so the cap excess and the percentage discounts don't affect each other. A discount may instead be marked **"on the amount after the discounts above it"**, and is then applied in the order listed. The lines print in a fixed order: cap excess, mixed excess %, percentage discounts, fixed-amount discounts, invoice discount. A negative percentage is a surcharge, shown the same way (legacy range −99.99 to 100.00). **Discounts can't exceed the amount they apply to** (*Decided 2026-11-29*): when they would, that arrangement's Pre-bill is not generated and a **Billing Issue** (§11) says which discount and by how much; a reviewer's invoice discount above the fees is refused on save, as SISJURI's `TBI_MINUTA_VALIDA_VALORES` refuses it (ATU:11240-11244).
- **Rounding:** each discount is computed in exact decimals and rounded to cents once per Matter; the remainder of a spread amount goes to the Matter with the largest base, ties broken by Matter number. SISJURI intends this but never applies it (research §4.6, Suspect 7), so the platform's result can differ by a cent: an **Intentional Divergence**.
- **NFS-e:** how a discount reduces the service value and tax bases is a tax rule; it is specified with the NFS-e from the Regulation Reference, not here. SISJURI's current behaviour is recorded in the research.

### 6. Invoice presentation, separate from the legal Parent Matter (*Decided 2026-11-29*)

- A Matter's **Parent Matter** (ADR-0024) is the legal structure. How an invoice **presents** the work is a setting of the arrangement: **each Matter separately** (default), or **as one Matter**, under a lead Matter's number and title or a title of its own (for example "Consultoria Geral", while the time was recorded on "Consultoria Tributária" and "Consultoria Trabalhista").
- Presented as one, the invoice shows one heading and lists the work under it; whether each line also names its real Matter is an option. Pre-bill review, reports and e-billing files always keep the real Matter of each item.
- The two are edited separately. A legal parent and child can be billed apart, and Matters with no legal relation can be presented as one.

### 7. E-billing settings that apply to a whole invoice come from the arrangement

An Invoice goes to one E-billing Vendor in one LEDES Format, so every Matter on it must agree on those. The effective E-billing Profile of a Matter's item is computed field by field from **the Matter, then the Billing Arrangement that bills the item, then the Client**, but:

- **invoice-level fields** (enabled, LEDES Format, E-billing Vendor, Code Set, required code types, law-firm ID, client ID, tax IDs, account type) can be overridden on the **arrangement**, not on the Matter;
- the **Matter** override holds only line-level fields: the client matter ID (LEDES `CLIENT_MATTER_ID`);
- the **PO number** is the Payor's (§4), since each Payor receives its own invoice file.

When a Time Entry is recorded, the Code Set check uses the arrangement covering the Matter's fees for the entry's month.

### 8. Fee Types

- A **Fee Type** (pt-BR *Tipo de honorário*) is a Tenant Admin list entry with a name and a **billing method** from a closed set the platform defines and computes: *hourly*, *hourly with an overall cap*, *hourly with a per-invoice cap*, *fixed by instalments*, *fixed and hourly (mixed)*, *minimum value*, *no charge* (SISJURI `tipocob`, S05:35028-35087; LegalDesk 12 types 001-009, BO4:1777-1846). *Decided 2026-11-29.*
- **Valor Mínimo (minimum value)** (*Decided 2026-11-29*): each billing period bills the **greater of the hours' value and a fixed minimum** for that period (SISJURI `EXCEDENTEFIXO = 'S'`, research §4.7). Example: minimum R$ 10.000,00 a month; hours worth R$ 8.000,00 in January → R$ 10.000,00 (hours R$ 8.000,00 plus "complemento ao valor mínimo" R$ 2.000,00); hours worth R$ 13.500,00 in February → R$ 13.500,00. *Evidence:* SISJURI keeps the open minimum period on the Caso (`DATAREFINI`/`DATAREFFIM`), counts only Time Entries dated in it (ATU:4721, 4774), offers the Caso even with no hours when the period ends (ATU:4665-4692), adds the minimum back to the excess (OBJ:12759-12782) and, on invoicing, moves the period forward by the fixed periodicity (OBJ:11702-11707; cancelling moves it back). Each period stands alone; nothing carries over. SISJURI's optional "% Desc." on the minimum and its hour-allowance variant (minimum plus hours above the allowance, same invoice) are kept for migrated arrangements and printed as their own lines.
- **Misto (mixed)** (*Decided 2026-11-29*): a **fixed fee charged every period**, at its own frequency (for example monthly), and the **excess of the hours' value over the fixed fee** billed at **its own frequency** (for example every three months), **computed over the whole excess period**: the period's hours minus the allowance for the period, never below zero, so a month below the fixed fee offsets a month above it. Example: R$ 10.000,00 a month, excess quarterly, hours R$ 12.000,00 + R$ 7.000,00 + R$ 14.000,00 → excess R$ 33.000,00 − R$ 30.000,00 = R$ 3.000,00. *Evidence:* SISJURI bills the fixed instalments on their own invoices without hours (OBJ:7047-7053, 11740-11779) and computes the excess on an hours pre-bill over all the contract's hours of the period emitted, subtracting one allowance (OBJ:12716-12765); its help defines the excess frequency as how often that pre-bill is emitted (RTF:2844). The **allowance is per excess period**, as hours (typed, as SISJURI's `LIMHORADESC`) or as a value (for new arrangements, the fixed fees of the excess period). SISJURI's value allowance is one fixed instalment, which matches only when both frequencies are equal; how migrated arrangements with a longer excess frequency keep it is the Spec's question 3 (research §4.7, Suspect 8 revised).
- **Splitting a shared fixed fee among Matters for reports** (*Decided 2026-11-29*) is not part of billing: the invoice doesn't change, and revenue per Matter, partner or professional belongs to **Analytics**, to be built on SISJURI's "Alocação de Receita, Custos e Despesas" (`docs/analytics/`). SISJURI's `PESO_CONTRATO` only prints a contract's fixed fee per Caso (research §4.7) and is not a Billing Arrangement field.
- The method decides which arrangement fields are required, in code. Tenants rename and deactivate Fee Types; they don't define new methods (no per-customer billing code, ADR-0009; billing must be exact and auditable). Each method gets a Spec before it bills (ADR-0014).

### 9. Lifecycle and history

- **Ready to bill is computed, never stored.** An arrangement is ready when it covers at least one Item Kind of one Matter, its Payors add up to 100.00% and every field its Fee Type requires is filled. The screen lists what is missing. This replaces LegalDesk 12's Provisional/Definitive, which it forgets to recompute (research §8.2).
- **Active or inactive** (with a reason). Deactivating ends all its coverage at a month the User picks; unbilled items after it are listed so they can be covered elsewhere; items before it can still be billed by it.
- **Every change is recorded** with who, when, the reason when asked and the values before and after.
- **Open Pre-bills keep what they were emitted with** (*Decided 2026-11-29*): each Pre-bill stores a snapshot of its arrangement (settings, Payors, Invoice Contacts, discounts), as LegalDesk 12 BackOffice does (`FAT_PREFAT_REG_BKO`, BO:7736-7751). A change to an arrangement or its coverage applies from the **next** Pre-bill; nothing is refused because a Pre-bill is open. The arrangement screen says which open Pre-bills still use the previous values.
- Arrangements are never deleted once a Pre-bill references them; one without Pre-bills can be deleted.

### 10. Migration

- **SISJURI v11, fees and success fees:** one arrangement per group key `decode(pastamaefilho, -1, decode(contrato, -1, pasta, contrato), pastamaefilho)` (the LegalDesk 12 sync's rule, S05:35089-35104), legacy key `ssjr.pasta:<cod_cliente>/<group key>`, with the settings, payors and fixed-fee terms of the group's mother Caso. Each Caso's own `DESCPADRAO` becomes the **Matter discount** of its fees coverage. A member whose payors, currency or languages differ from the mother's gets Data Issue `arrangement-member-differs`.
- **SISJURI v11, flat-fee services and expenses:** covered by the arrangement of the Caso's `PASTABELADO` / `PASTADESPESA` group when it has one, otherwise by its fees arrangement; not covered when the Caso doesn't bill them (`COBRARTABELADO = 2`, `DESPESAS = 3`).
- **SISJURI v11 mother/child** (`PASTAMAEFILHO`) is migrated **both** as the legal Parent Matter (as today) and as an arrangement presented as one Matter under the mother (§6). The two can then be edited separately.
- **LegalDesk 12 BackOffice:** one arrangement per `CAD_REGRA_FATURAMENTO` with its payors (`ID_CONTATO` / `EMAIL_ENVIO` as Invoice Contacts), instalments, non-billable lists and the rule-Matter discount. Coverage from the rule: fees (and success fees) always, services when `COBRAR_TABELADO = 'S'`, expenses when `COBRAR_DESPESA = 'S'`, from the Matter's opening month. **A Matter in several rules no longer blocks the Cutover** (*Decided 2026-11-29*): when two rules would cover the same Item Kind of a Matter, the kind goes to the rule whose Pre-bill last billed that Matter's items of that kind, else to the most recently created rule; the other rule keeps the Matter for its other kinds, and Data Issue `coverage-conflict` names both legacy rules so the firm can check. A Matter in no rule gets its own arrangement, with Data Issue `arrangement-created`.
- Today's migrated Matter Payors (`docs/specs/migration-clients-matters.md`) become the Payors of the Matter's fees arrangement.
- SISJURI's pre-bill auto-grouping (`AGRUPAR`) is a Pre-bill emission option, not an arrangement. Junção de Alocação is not a billing grouping and is not mapped here (research §5).
- Every column of `RCR.PASTA`'s billing fields, `CAD_REGRA_FATURAMENTO*` and `CAD_CONTRATO*` is archived (ADR-0029, ADR-0030).

### 11. Billing Issues: what stops a Pre-bill goes to a list, and the rest proceeds (*Decided 2026-11-29*)

- When generating Pre-bills, one or in a batch, any condition that prevents a correct Pre-bill for an arrangement creates a **Billing Issue** (pt-BR *Pendência de faturamento*, es *Pendiente de facturación*): for example discounts above the amount they apply to, a Professional's **Category** with no rate in the Matter's **Rate Table** for that month, no Professional Period for the month, no Exchange Rate for the date, or an arrangement that is not ready to bill.
- **That arrangement's Pre-bill is not generated; the rest of the batch proceeds.** A Pre-bill without one of its Matters would bill the Client an incomplete invoice and misapply caps, fixed fees and discounts, so the unit is the arrangement. Each Issue names the **root cause** and every record to fix (for example "Rate Table *Padrão 2026*: no rate for Category *Associado Sênior* in 2026-11, used by 3 Time Entries of 2 Professionals"), with a **link to where to fix it**.
- **Lifecycle:** *Open* → *Resolved* when re-processing generates that arrangement's Pre-bill (or finds nothing left to bill), or *Dismissed* by a User with a reason. Re-processing uses the stored parameters of the original run. One Issue per arrangement, run parameters and cause; a recurring cause reopens it instead of duplicating it. This is LegalDesk 12 BackOffice's "problemas de emissão" (`FAT_EMIS_PROBLEMA_BKO`, BO:10621-10672, research §4.8); SISJURI aborts the whole run instead.
- **Not a Data Issue.** A Data Issue flags a record migrated with imperfect legacy data and blocks nothing; a Billing Issue is raised by Pre-bill generation, blocks one Pre-bill and closes when re-processing succeeds. A Billing Issue may point at a record that also has a Data Issue.
- Technical failures (a timeout, a lost connection) are not Billing Issues: the run reports them and can be retried.
- LegalDesk 12's "confirm the missing rate and bill at zero" is not carried over: the owner chose to block and fix the cause.

## Considered options

- **Keep the terms on the Matter, group at Pre-bill time** (SISJURI `AGRUPAR`). Rejected: firms think of the group as one deal with the Client, the group's Payors must agree anyway, and every term would be maintained N times.
- **One arrangement per Matter, all kinds together.** Rejected by the product owner: firms bill fees and expenses at different moments under different arrangements, and SISJURI already separates them (`PASTADESPESA`, `PASTABELADO`).
- **A Matter in several arrangements without a routing rule** (LegalDesk 12 BackOffice). Rejected: an item could reach two Pre-bills or none, and nothing would tell which Payors owe it.
- **Coverage by day, or with no dates.** Rejected: days split a month's items for no business reason and differ from Rate Terms; no dates would drag every unbilled item of past months to a new arrangement when terms change.
- **Payors stay on the Matter, the arrangement only groups.** Rejected: one Invoice is split among one set of Payors.
- **Per-Payor overrides falling back to the Client** (LegalDesk 12 `DefaultBackOfficeRegraFaturamentoPagadorView.cs:49-64`). Changed: they fall back to the arrangement, which already copied the Client, so one place decides and the Payor shows its effective value.
- **Live inheritance of Client defaults** (LegalDesk 12 `[InheritConfig]`). Rejected: a change on the Client would change how every arrangement bills, with no record on the arrangement.
- **Fee Types with Tenant-configured required fields** (LegalDesk 12 `CAD_TIPOHONORARIOS_REGRA_FAT`). Rejected: the fields a method needs follow from how the platform computes it.
- **Refuse arrangement changes while a Pre-bill is open** (SISJURI `fnApagaPreFat`). Rejected by the product owner: the Pre-bill keeps its snapshot and the change applies to the next one.
- **Discounts as Rate Rules or Formulas.** Rejected: the client must see every discount on the bill; a reduced rate hides it, and a CEL Formula can't be previewed or itemised reliably.
- **Name it "Contract".** Rejected: a contract is also a Dossier Type and, in North American usage, the engagement letter itself. "Billing Agreement" (PR #48's placeholder) suggests a signed document.

## Consequences

- **Glossary:** new terms Billing Arrangement, Billing Coverage, Fee Type and Billing Issue; Payor, Invoice Contact and Pre-bill point at the arrangement.
- **Legal:** `MatterPayor` and the Matter form's Payors section move to Billing, with PostgreSQL and Oracle migrations that create one arrangement per existing Matter, covering all kinds, and move its Payors. Until that slice ships, Matter Payors stay as they are; ADR-0035 slice 6 (`matter_payor_contact`) is built on the arrangement's Payors instead.
- **Matter screen:** a "Billing" card listing, per Item Kind, the arrangement that bills it this month and any kind not covered. **Client screen:** a "Billing Arrangements" tab.
- **ADR-0035 §7:** the delivery address defaults to the Payor's billing address; invoice and NFS-e go there.
- **ADR-0037 (PR #48):** the override chain becomes Matter → Billing Arrangement → Client, with invoice-level fields overridable only on the arrangement, and the PO number on the Payor (§7).
- **ADR-0039 (PR #49):** no change of scope; Matter Rate Terms stay on the Matter. The arrangement's *caps* are amount caps, distinct from the Matter's hourly *rate cap*; Rate Rules are not discounts (§5). Its parent-Matter inheritance follows the legal Parent Matter, not the invoice presentation (§6).
- **Pre-bills** are emitted per Billing Arrangement for the items it covers, carry its snapshot and are split among its Payors.
- `docs/legacy/client-matter-mapping.md`: `CONTRATO`/`TIPO_CONTRATO`/`ID_CONTRATO` map to arrangement coverage; `ValidaCasoEmJuncao` belongs to management reporting, not Billing.
