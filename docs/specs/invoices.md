# Spec: Draft Invoices and Invoices (billing milestone 5)

**Status:** Proposed 2026-12-03 for milestone 5 of the billing baseline: "Minuta → Invoice (numbering continuity, Telerik document, cancel/reissue) + migration of invoice history + invoice-total parity". Research done. **The owner answered every question of §7 on 2026-12-03** (O1-O7, and D1-D4 on the Domain Expert's behalf); the answers are folded into the sections below, marked *Decided 2026-12-03*, and §7 keeps the questions with their answers as history. Wording follows `GLOSSARY.md` and `docs/terminology.md`; legacy evidence is cited as `file:line` (ADR-0014).

**References.** **LegalDesk 12 is the UX reference** to improve on; **SISJURI v11 is the reference** for numbering, amounts, due dates, cancel effects, migration and parity (the same split as `prebill-review.md`). LegalDesk 12 has screens for *Minuta* and *Fatura* but no server behaviour behind most of their actions (§1, "What the legacy does"), so SISJURI decides most rules here.

Abbreviations:

| Abbr. | Path |
|---|---|
| `S11` | `/mnt/e/Projetos/sisjuriv11` |
| `BF` | `S11/BCSFaturamento` |
| `ATU` | `BF/Scripts/Atualizacao/00 - Atualizacao.sql` (package `SSJR.FAT_FATURAMENTO` and the billing functions and triggers) |
| `OBJ` | `BF/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql` |
| `CAD02` | `S11/BCSCadastro/Scripts/Atualizacao/02 - Objetos BCSCadastro Versao Atual.sql` |
| `UF` | `BF/Units/uFaturamento.pas` |
| `REL` | `S11/Repositorio/Compartilhado/Units/uAuxiliarRelatorio.pas` |
| `LD` | `/mnt/e/Projetos/_trunk/LegalDesk` |
| `LDO1` | `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql` |
| `LDS1` | `LD/Banco de dados/SQLServer/Instalação LegalDesk 01 - Estrutura Dados.sql` |
| `I04` | `LD/Banco de dados/Oracle/Instalação LegalDesk 04 - Dados Oficiais.sql` |
| `SYNC` | `LD/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql` |
| `BOV` | `LD/Web/Areas/BackOffice/Scripts/Vue` |
| `BKO` | `LD/.ia/BackOffice` |
| `PE`, `PB`, `PR`, `BA`, `M3`, `M3B`, `EB` | `docs/specs/prebill-emission.md`, `prebill-batches.md`, `prebill-review.md`, `billing-arrangements.md`, `billing-methods-m3.md`, `billing-methods-m3b.md`, `ebilling.md` |
| `TAX` | `docs/rules/brazilian-tax-legislation.md` |

## 1. Status and scope

ADRs followed: ADR-0045 (arrangements, Payors, Invoice Contacts, presentation, e-billing at invoice level), ADR-0047 (batches; skip-review statuses), ADR-0055 (snapshot, one money function, Parity Run), ADR-0057 (Pre-bill layers, lock order, provisional Exchange Rate, Payor × Matter materialised at issue), ADR-0041 §5 (valuations freeze), ADR-0005 (Telerik Reporting), ADR-0012 (files in `IFileStore`), ADR-0048 (worker jobs, signed downloads, no OFFSET), ADR-0036 (Permissions), ADR-0026 (portable data), ADR-0028/0029/0030 (Data Issues, Legacy Archive), ADR-0017 (Pre-load history, migrate delta), ADR-0003 (no business logic in the database), ADR-0046 (guides). No new ADR is needed: §3.12 states the one cross-module contract (Billing → Time & Expense, Billing → NFS-e and Receivables), and it extends ADR-0057 §7's pattern. The owner chose option (a) of O1 (2026-12-03), which needs no ADR. This Spec amends `PR` §3.8.8 (lock order) with level 2a (Draft Invoice and Invoice rows) and level 9 (series rows) and the paths that take them, keeping one global order.

**In:**

- **Draft Invoice** (*Minuta*): issue from a Pre-bill *Encaminhada para minuta*, one per Payor; number, due date, document; send to the Invoice Contacts; record the Client's approval; cancel, which recalls the Pre-bill (answers `PR` §7 O9).
- **Invoice** (*Fatura*): issue from a Pre-bill *Encaminhada para faturar* or from its approved Draft Invoices, one per Payor; numbering continuous with the legacy; due date from the arrangement's Payment Terms; document; send; LEDES hand-off.
- **Issuance:** the Exchange Rate at issue (`PR` §3.10, decided there; this Spec builds it), the Payor × Matter split materialised once (`PR` §3.8.9), and the Pre-bill states *Minuta emitida* and *Faturada*.
- **Numbering:** Invoice Numbering Series per billing office, gapless, starting where the legacy stopped.
- **The document:** Telerik Reporting templates per arrangement (or Payor) and invoice language, rendered in the worker, stored in `IFileStore`, regenerated as new versions.
- **Cancel and reissue:** what is reversed (Time Entries, Fixed-fee Instalments, Minimum and Excess Periods, Cap Ledger, Carried Balance); credit notes (none, §3.7.4).
- **Hand-offs:** e-billing/LEDES (`EB` Part B), NFS-e (M6), Receivables (M7).
- **Permissions, API, screens, Feature Guide, audit.**
- **Pre-load** of the invoice history (every row and column of the tables taken over, streamed) and the **invoice-total Parity Run**.

**Out:**

- **Taxes and withholding** (IRRF, PIS/COFINS/CSLL, ISS, INSS, IBS/CBS, gross-up): the tax Spec with the NFS-e (M6). In M5 an Invoice bills the service price; its document has a reserved "Retenções" block that the tax Spec fills. SISJURI computes them at issue (`FAT_FATURAMENTO.pdCalculaValorImpostos`, ATU:20911; `pdImpostos`, ATU:21444; `TAX` summary). The Parity Run compares amounts before taxes (§6.5); the tax Spec adds tax parity.
- **The NFS-e** itself: M6 (§3.11 is the hand-off).
- **Receivables**, payments, write-off after billing, exchange differences on payment: M7 (`PR` §3.10 already assigns rate adjustments on payment to M7).
- **Expenses and flat-fee services** as invoice items: their Spec. Every table here keeps an Item Kind column, so they fit without a schema change, and `separateExpenses` (`BA` §1) splits fees and expenses into separate Invoices when they arrive (§3.2).
- **Success fees** (`M3B` §9, deferred).
- **Tenant design of templates in the Telerik web designer**: later (§3.8.5). M5 ships built-in templates and lets Legal Desk services upload a Tenant's `.trdp` files.

**What the legacy does (summary; details cited in each section).**

- **SISJURI** generates both documents with one engine. `pdGerarFatura` (UF:811) calls `SSJR.FAT_PD_EXECUTAFATURA` (ATU:8722), which runs `FAT_FATURAMENTO.pdGeraFatura` (ATU:17245) with a type: 4 = minuta of a pré-fatura, 5 = proof copy (*conferência*), 6 = invoice (package header ATU:14357-14367). One invoice per Payor, grouped by `FATURA_MULTIPAYER` (ATU:456-458, 12372-12373). Numbers are `MAX + 1` per office (ATU:10539-10841). Cancelling an invoice releases its items (`PD_CANCELAFATURA`, CAD02:573-924). Reissue is cancel and issue again with a link (`RCR.FATURA_SUBSTITUIDA`, ATU:19191-19195). The PDF is a Crystal report stored as a BLOB (REL:140-168).
- **LegalDesk 12** shows *Fatura* and *Minuta* lists on one table, `FAT_FATURA`, told apart by `TIPO` (`F`, `MF` minuta de fatura, `MP` minuta de pré-fatura; `LD/ViewModel/Cadastro/BackOffice/Basico/DefaultBackOfficeFaturaView.cs:56-60`; LDO1:11036-11077). The rows come from SISJURI or Protheus by sync (SYNC:31681, 31715-31721). Most actions are stubs: "Cancelar fatura" only closes its modal (`BOV/Fatura/Index.vue:110-114`), the minuta list's only action is a no-op (`BOV/Minuta/Index.vue:59-62`), and the pré-fatura actions "Emitir Minuta", "Enviar ao Cliente (Minuta)", "Cancelar Minuta" log to the console (`BOV/PreFatura/Index.vue:117-159`). What works: the "Carta de Cobrança" PDF rendered by Telerik in the worker into the document store (GED) (`LD/WebAPI/Controllers/OData/BackOfficeFaturaViewsController.cs:81-106`; `LD/Rule/Helpers/PCOHelper.cs:226-389`), and "Enviar ao cliente" by e-mail (`BackOfficeFaturaViewsController.cs:116-156`). BackOffice's engine stops at the pré-fatura: *ME* and *FT* can't be recalled or cancelled (`BKO/10-estados-e-regras.md:44-45, 81`), and replacing a minuta is refused (`BKO/receitas/01-emitir-pre.md:47`).

**In plain words.** When a Pre-bill is ready, the billing team issues it. If the arrangement wants the Client to approve first, the platform issues a draft invoice (*minuta*) for each Payor, with its number, due date and PDF, and e-mails it to the Payor's billing contacts. When the Client approves, someone records it, and the invoice is issued from the draft with the approved amounts. Otherwise the invoice is issued straight from the Pre-bill. Either way, each Payor gets its own invoice, numbered in the billing office's series right after the last number the old system used, with no gaps. Its PDF is made in the background in the invoice's language and kept for good. If the Client asks for changes to a draft, cancelling it reopens the Pre-bill for adjustment, and nothing is lost. If an invoice is wrong, it can be reissued with a new number (for an address or text), reopened for correction, or cancelled with its work released for billing again. The old invoices come over with their numbers and amounts, and a parity run proves the platform computes the same totals the old system did.

## 2. Terms

New glossary entries, added to `GLOSSARY.md` (Billing section) and `docs/terminology.md` with this Spec. The pt-BR words are those LegalDesk 12 and SISJURI users know; en follows North American law-firm billing; es follows South American usage (researched, not translated: sources in `docs/terminology.md`).

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Invoice Numbering Series | Série de numeração de faturas | Invoice number series | Serie de numeración de facturas | The sequence an Invoice's number is taken from: one per billing office and Series Kind (standard; optionally foreign-currency, expenses-only, fees-only), gapless, with reserved ranges skipped. Draft Invoices have their own series per office. SISJURI `FAT_FN_NUMERACAOFATURA` (ATU:10539-10841), `FAT_EXCESSAO_NUMFAT` |
| Payment Terms | Condição de vencimento | Payment terms | Condiciones de pago | How an Invoice's due date is computed from its issue date: days after issue (calendar or business), then the allowed days of the month or of the week. On the **Billing Arrangement**, copied from the **Client**. SISJURI `FAT_FN_DATAVENC` (ATU:9861-10453), `CAD_CLI_DIASVENC`, `CAD_CAS_DIASVENC` |
| Invoice Template | Modelo de fatura (LD12 "Tipo de relatório") | Invoice template | Modelo de factura | The layout an Invoice and its Draft Invoice are printed with: a Telerik Reporting report per language, with optional time detail and cover letter. Chosen on the **Billing Arrangement**, overridable per **Payor** and per **Pre-bill Batch** |
| Reissue | Reemitir (SISJURI "Fatura substituída") | Reissue | Reemitir | Cancelling one **Invoice** and issuing a new one with a new number and the same amounts, to correct what doesn't change an amount (address, contacts, PO, texts, due date). The new Invoice names the one it replaces |
| Issuance | — | — | — | Internal. One issue act of a **Pre-bill**: the Exchange Rates it used and its amounts per Payor, Matter and Item Kind, materialised once. Its Draft Invoices or Invoices point to it |

Screen words:

| pt-BR | en | es |
|---|---|---|
| Minutas / Faturas (menus) | Draft invoices / Invoices | Borradores de factura / Facturas |
| Emitir minuta / Emitir fatura | Issue draft invoice / Issue invoice | Emitir borrador / Emitir factura |
| Enviar ao cliente | Send to client | Enviar al cliente |
| Registrar aprovação / Desfazer aprovação | Record approval / Undo approval | Registrar aprobación / Deshacer aprobación |
| Cancelar minuta e ajustar pré-fatura | Cancel draft and adjust prebill | Anular borrador y ajustar prefactura |
| Reemitir | Reissue | Reemitir |
| Cancelar e corrigir | Cancel and correct | Anular y corregir |
| Cancelar e liberar lançamentos | Cancel and release entries | Anular y liberar registros |
| Substitui a fatura N / Substituída pela fatura N | Replaces invoice N / Replaced by invoice N | Reemplaza la factura N / Reemplazada por la factura N |
| Data de emissão / Data de vencimento | Invoice date / Due date | Fecha de emisión / Fecha de vencimiento |
| Gerar documento de novo | Regenerate PDF | Generar el PDF de nuevo |
| Prazo de aprovação | Approval deadline | Plazo de aprobación |

States (§3.1):

| State | pt-BR | en | es |
|---|---|---|---|
| Draft Invoice `awaiting-approval` | Aguardando aprovação | Awaiting approval | Pendiente de aprobación |
| Draft Invoice `approved` | Aprovada | Approved | Aprobado |
| Draft Invoice `invoiced` | Faturada | Billed | Facturado |
| Draft Invoice `canceled` | Cancelada | Canceled | Anulado |
| Invoice `issued` | Emitida | Issued | Emitida |
| Invoice `canceled` | Cancelada | Canceled | Anulada |
| Pre-bill `issuing` (transient) | Emitindo | Issuing | Emitiendo |

The Pre-bill states *Minuta emitida* / *Faturada* (`draft-issued` / `invoiced`) are already named in `PE` §3.2. Receivable states that LegalDesk 12 shows on the invoice (*Pendente, Parcialmente recebida, Recebida*, `DefaultBackOfficeFaturaView.cs:101-106`) belong to Receivables (M7) and appear on the Invoice list then, as a second badge.

## 3. Behaviour

### 3.1 States and transitions

**One Pre-bill, many documents.** An issue act (an **Issuance**) turns one Pre-bill into one Draft Invoice or one Invoice **per Payor** of its snapshot (`PE` §3.3; `BA` §1.2: "Each Payor receives its own Invoice for its share"), and later, with expenses, one per Payor and kind when `separateExpenses` is on. SISJURI does the same (one `RCR.FATURA` row per Payor, grouped by `FATURA_MULTIPAYER`, ATU:456-458, 12372-12373; `PE` §7.1).

*Decided 2026-12-03 (§7 O5):* **a Pre-bill's documents are issued, approved and cancelled together**, never one Payor at a time, except Reissue (§3.7.1), which replaces one Invoice without changing amounts.

**Pre-bill:**

| From | Action | To | Who | Guards and effects |
|---|---|---|---|---|
| Encaminhada para minuta | **Emitir minuta** | Emitindo → Minuta emitida | `draft-invoices.issue` | §3.4. Refused with `recalculating` while the Pre-bill's generation is dirty (`PR` §3.8.4). Billing Issues of the arrangement don't block (they block generation, not issue) |
| Encaminhada para faturar | **Emitir fatura** | Emitindo → Faturada | `invoices.issue` | §3.4. An arrangement with `draftRequired` never reaches *para faturar* (`PB` §3.3), so this path is refused with `draft-required` if its snapshot says so |
| Minuta emitida | **Emitir fatura** (from the Draft Invoices) | Emitindo → Faturada | `invoices.issue` | Every valid Draft Invoice of the Pre-bill is *Aprovada*, when the Tenant Setting `billing.draftApprovalRequired` is on (default on; SISJURI preference `APROVACAOMINUTA`, `BF/Frames/EmissaoFaturaSelecaoFA.pas:360-365`) |
| Minuta emitida | **Cancelar minuta e ajustar pré-fatura** | Em ajuste | `draft-invoices.cancel` | Every Draft Invoice of the Pre-bill → *Cancelada* (numbers kept). Lines and entries stay linked; the review's work stays; valuations thaw (`PR` §3.3 *Recolher*). Instruction required (≤ 2,000), shown as the *Em ajuste* banner. *Decided 2026-12-03 (§7 O2 (a))* |
| Minuta emitida | **Cancelar** (the Pre-bill) | Cancelada | `prebills.cancel` + `draft-invoices.cancel` | Cancels the Draft Invoices, then the Pre-bill as `PE` §3.2 (items released). SISJURI does the same (UF:3749-3767) |
| Faturada | **Cancelar e corrigir** | Em ajuste | `invoices.cancel` | §3.7.2. *Decided 2026-12-03 (§7 O1 (a))* |
| Faturada | **Cancelar e liberar lançamentos** | Cancelada | `invoices.cancel` | §3.7.3 |
| Emitindo | (job ends) | Minuta emitida / Faturada, or back to Encaminhada | — | A failed or cancelled issue job leaves nothing issued: numbers are taken only in its last transaction (§3.3) |

*Emitindo* is a real state, written in a short transaction that locks the header and every section (`PR` §3.8.8, "state changes that end or pause editing"), so no review edit commits while an issue runs. It shows a progress badge.

**Draft Invoice:**

| From | Action | To | Who | Notes |
|---|---|---|---|---|
| — | issued (§3.4) | Aguardando aprovação | `draft-invoices.issue` | Number from the office's draft series; due date; approval deadline = issue date + the arrangement's `draftRequired` days, counted as **business days of the billing office** with `IBusinessDays` (`BusinessCalendar.AddBusinessDays`), so it always ends on a business day: a deadline that would fall on a Sunday moves to Monday, or later after a holiday (`BA` §1, LegalDesk 12 `PRAZO_APROVACAO_MINUTA`); PDF queued |
| Aguardando aprovação | **Enviar ao cliente** | (same) | `invoices.send` | §3.9. Sending is an event (who, when, to whom, which document version), never a state: SISJURI keeps only flags (`IMGENVIADA*`, `EMAILENVIADO`, `BF/Forms/OperacaoFaturaF.pas:137, 633-639`) |
| Aguardando aprovação | **Registrar aprovação** | Aprovada | `draft-invoices.approve` | Who approved on the Client's side (free text ≤ 200, optional), when, and an optional attachment (the Client's e-mail, PDF ≤ 10 MB, `IFileStore`). SISJURI "Aprovar" P→A (`BF/Forms/OperacaoMinutaF.pas:751-775`) |
| Aprovada | **Desfazer aprovação** | Aguardando aprovação | `draft-invoices.approve` | Reason required. SISJURI A→P (`OperacaoMinutaF.pas:776-807`; `BF/Frames/OperacaoMinutaDetalheFA.pas:161-182`) |
| Aguardando aprovação, Aprovada | (with the Pre-bill) Cancelar minuta… | Cancelada | `draft-invoices.cancel` | See above. SISJURI cancels from P or A (`OperacaoMinutaDetalheFA.pas:207-213`) |
| Aprovada (or Aguardando with the setting off) | Invoice issued from it | Faturada | `invoices.issue` | The Draft keeps a link to its Invoice (SISJURI sets `FATURAMINUTA.SITUACAO = 'F'` and `FATURA`, ATU:18268-18350) |

**Approval deadline.** Passing it changes no state. The Draft shows *Prazo vencido* (warning badge), the list has the chip *Prazo vencido*, and the arrangement's billing attorney gets a notification on the day after the deadline (`Platform/Notifications`). A lapsed deadline is **never** a tacit approval: the Draft waits until someone records the approval (*Decided 2026-12-03, §7 D2*; no "aprovação tácita" flag for now). LegalDesk 12 stores the deadline but does nothing with it (`DefaultBackOfficeRegraFaturamentoView.cs:786-824`; `BOV/PreFatura/Processar/PreFaturaProcessarMinutaTab.vue:22-61`, local placeholders only).

**Invoice:**

| From | Action | To | Who | Notes |
|---|---|---|---|---|
| — | issued (§3.4) | Emitida | `invoices.issue` | Number from the office's series (§3.3); issue and due date; PDF queued; hand-offs published (§3.10-§3.12) |
| Emitida | **Enviar ao cliente** | (same) | `invoices.send` | §3.9 |
| Emitida | **Reemitir** | Cancelada, and a new Emitida | `invoices.reissue` | §3.7.1 (one Invoice) |
| Emitida | **Cancelar e corrigir** / **Cancelar e liberar lançamentos** | Cancelada | `invoices.cancel` | §3.7.2-§3.7.3 (all the Pre-bill's Invoices) |

A cancelled Invoice keeps its number, amounts and documents for good (SISJURI keeps the row with `SITUACAO = 'C'`, `BF/Frames/OperacaoFaturaDetalheFA.pas:236-239`). Nothing is ever deleted.

### 3.2 What is issued, and from what

**Amounts.** An Issuance materialises, from the Pre-bill's stored layers and snapshot, with `PrebillMath.SplitSection` (`PR` §3.8.9; one money path):

- per Payor, Matter and Item Kind: gross, discounts, net (`issuance_amount`);
- per Payor, Matter and discount line: label in the invoice language, base, amount, print order (`issuance_discount`);
- per Payor: totals, and the net in the Payor's currency when overridden (`M3B` §3.4, `net_payor_currency`);
- the Exchange Rates used (`issuance_exchange_rate`, the frozen or updated rates of `PR` §3.10).

Σ over Payors equals the Pre-bill's amounts exactly (leftover cent rule, ADR-0055, `PE` §3.6 step 6). **An issued amount never depends on a later code change:** the Invoice page, its PDF, LEDES and the NFS-e read the Issuance rows, never `PrebillMath`. This is the materialisation ADR-0057 §6 promised.

**Lines.** The Pre-bill's lines are not copied: once a Pre-bill is *Minuta emitida* or *Faturada* they never change (every edit path refuses outside review, `PR` §3.8.8), so the document and LEDES read the lines from `prebill_line` by `prebill_id`, and a Payor's share of each line is derived on read **from the Issuance, never recomputed from the line**:

- **Rule (`PayorLineShares`, Billing Domain).** For Payor *p* and Matter *m*, the Issuance holds the gross `g(p, m)` per Item Kind. It is spread over the Matter's lines of that kind (time lines and the arrangement-level lines `M3` adds: minimum adjustment, allowance, cap excess, draw) with **`Allocation.Spread`**, the one spread routine (`PE` §3.6: each part `Money.Round(g × value_i / Σ value)`, the remainder in cents whole to the line with the largest value, ties to the earliest line by day then id). So **Σ of a Payor's line shares of a Matter = `g(p, m)` exactly**, and Σ over the Payor's Matters = the Invoice's gross. Discount lines are not spread onto lines here: they print as discount lines (`BA` §3); a per-line LEDES discount uses the same routine over the same lines (`EB` "Discounts on e-billing lines").
- **Why not the line's value × share:** the Matter's gross is a sum of *rounded groups* (`PE` §3.6 step 1) split by share with its own leftover cent, so per-line rounding of value × share would not add up to the Issuance, and the document, LEDES and the NFS-e would disagree by cents.
- **Cost.** The remainder line of each Matter and kind depends only on the line values, not on the Payor, so the Issuance stores it per section (`issuance_section.remainder_line_id`, ≤ 500 rows) with Σ value. A reader then needs **one forward pass** per Payor and Matter: each line's share is `Money.Round(g × value_i / Σ value)`, and the remainder line's share is `g` minus the others (the reader keeps that line's id and adds it last; the share is held in a running sum, no list). This runs only where a Payor's lines are exported or shown (LEDES §3.10; the Invoice page's *Lançamentos* tab, §3.14). The printed time detail is never split per Payor (§3.8.1, O6).
- **Conformance:** `tests/conformance/payor-line-shares.json` (both suites): cases with a tie on the largest line, a negative remainder (`g` = 50,01 over two equal lines: 25,01 + 25,01 = 50,02, remainder −0,01 to the earliest line → **25,00 / 25,01**), a Matter whose gross includes a minimum adjustment, and a property test that Σ shares = `g(p, m)` for random lines and shares.

A 1,000,000-line Pre-bill therefore writes ≤ 250,000 Issuance rows (500 Payors × 500 Matters), not 1,000,000 × Payors.

**Payor data, frozen at issue.** Each document copies from the snapshot (`PE` §3.3), never from the arrangement, into its own JSON column `addressee` (≤ 10 KB):

- the Payor's name and tax ID as of the issue date (ADR-0035 name history), billing address, PO number (`BA` §1.2, ADR-0045 §7);
- its Invoice Contacts (primary first) with the e-mail and delivery address chosen;
- the effective overrides with their origin (currency, languages, template, discount, gross-up, bank account, payment method);
- the arrangement's narrative and the Pre-bill's invoice texts (`PR` §3.7);
- presentation (`BA` §5): each Matter or as one Matter, and its title.

A change to the Person's address after issue never changes an issued document; *Reemitir* is how a new address reaches the Client (§3.7.1).

**Dates.**

- **Issue date** (*Data de emissão*): the day the Issuance runs, in the Tenant's time zone (*Decided 2026-12-03, §7 D1 (a)*: always today; no back-dating). SISJURI may date an invoice back to the last day of the oldest open closing month (`FAT_FN_DATAEMICANCFATURA(office, 'E', 'F')`, ATU:17804-17806; its body is not in the repository; behaviour described from the reference environment in `M3B` §3.4 and §7 question 8).
- **Due date** (*Data de vencimento*): from the Payor's effective **Payment Terms** (§3.5), editable in the issue dialog for a single Pre-bill (never before the issue date: SISJURI trigger `TBI_MINUTA_VALIDA_VALORES`, ATU:11189-11280). An Invoice issued from a Draft keeps the Draft's due date unless the issuer changes it.
- **Approval deadline** (Draft only): above.

**Guards at issue** (each a 422 with code, listed per Pre-bill in the bulk result):

- `net-not-positive`: a Payor's net ≤ 0 (SISJURI refuses a minuta whose net is not above zero, `TBI_MINUTA_VALIDA_VALORES`, ATU:11189-11280). *Exception:* a Pre-bill whose whole net is 0 because a cap or Misto took it there (`M3` §3.4, `M3` §7 question 2: "zero Pre-bill that bills the entries") issues a zero Invoice, numbered and issued like any other; the guard applies only to a negative net. *Decided 2026-12-03 (§7 O7 (a)).*
- `missing-exchange-rate`: an update was asked and no rate exists (`PR` §3.10 item 3); the issuer may issue with the frozen rate.
- `payor-without-address`: the Payor's Person has no address (`BA` §1.2 readiness warning, now blocking).
- `no-series`: the billing office has no Invoice Numbering Series for the kind needed (§3.3).
- `template-missing`: no template exists for the invoice language (§3.8); built-in templates exist for pt-BR, en and es, so this only happens when a Tenant removed one.
- `recalculating`, `invalid-state`, `stale` as `PR` §3.14.

### 3.3 Numbering

**What the law asks.** We found **no statute that requires a law firm's *fatura* to be numbered without gaps**:

- A *fatura* and *duplicata* for services are governed by Lei 5.474/1968 art. 20 (§1: "A fatura deverá discriminar a natureza dos serviços prestados"; §3 applies the sales rules "com as adaptações cabíveis"). The numbered register is for *duplicatas*: "No Registro de Duplicatas serão escrituradas, cronologicamente, todas as duplicatas emitidas, com o número de ordem" (art. 19 §1; art. 2 §1 I). Source: https://www.planalto.gov.br/ccivil_03/leis/l5474.htm
- But a law firm **may not draw a *duplicata* on fees**: the OAB Code of Ethics says fee credit "não autoriza o saque de duplicatas ou qualquer outro título de crédito de natureza mercantil", only a *fatura* when the Client asks for one, which "não poderá ser levada a protesto" (Código de Ética e Disciplina da OAB, Resolução 02/2015, art. 52, https://www.oab.org.br/leisnormas/legislacao/resolucoes/02-2015). So art. 19's register does not apply.
- The **fiscal** document with a legally controlled number is the **NFS-e** (`TAX` §7): in the national standard, the issuer numbers its DPS by series and the system numbers the NFS-e. That is M6's numbering, not the Invoice's.

So the Invoice number is the firm's own control, used by Clients, e-billing vendors (`EB`: INVOICE_NUMBER ≤ 20 characters in 1998B), Receivables and auditors. We still make it **gapless and chronological per series**, because the legacy firms expect it (SISJURI never reuses a number, keeps cancelled ones, and leaves gaps only in ranges the firm reserves) and because auditors read a gap as a missing document. *Decided 2026-12-03 (§7 D3):* **numbering is continuous per billing office**: no series per CNPJ (company), no yearly restart.

**What SISJURI does** (`SSJR.FAT_FN_NUMERACAOFATURA(tipo, office, currency, fees, expenses)`, ATU:10539-10841, called at ATU:17808, 18082, 22512):

- **Invoices (type 6):** next = `MAX(RCR.FATURA.NUMERO) + 1` **per office** (`ORGNCODIG`), skipping numbers inside the office's reserved ranges `SSJR.FAT_EXCESSAO_NUMFAT (ORGNCODIG, NUMERO_INICIAL, NUMERO_FINAL)` (ATU:10577-10583; maintained on `S11/BCSCadastro/Forms/ExcessaoNumFatF.pas:41`).
- **Separate bands per office**, by preferences (ATU:10562-10568): `DIFNUMFATINTER` / `NUMINIFATINTER` (invoices in a currency other than `MOEDAOFICIAL` start at their own first number), `DIFNUMFATDESP` / `NUMINIFATDESP` (expense-only invoices), `DIFNUMFATHON` / `NUMINIFATHON` (fees). A band's numbers are those ≥ its first number; the national band stays below the next band's first number (ATU:10592-10790). All three on is refused (-20051, ATU:10788-10789).
- **A number already taken** raises -20051 (ATU:10817-10834); a concurrent insert that hits the unique key is retried up to 10 times (ATU:18242-18256). There is no Oracle sequence.
- **Draft Invoices:** `MAX(RCR.FATURAMINUTA.NUMERO) + 1` per office, separately for the drafts sent to the Client (`CONFERENCIA = 'N'`, type 4) and the proof copies (`'S'`) (ATU:10808-10821).
- **Cancelled invoices keep their number** (the row stays with `SITUACAO = 'C'`), so `MAX + 1` never reuses one.

**LegalDesk 12** numbers nothing: `FAT_FATURA.NUMERO` arrives by sync, unique per (`NUMERO`, `ID_ESCRITORIO`, `TIPO`, `ID_LICENCA`) (LDO1:11077; SYNC:31715-31721 from SISJURI; Protheus `NXA_COD`, `LD/Banco de dados/Oracle/Instalação LegalDesk 12 - Sync com Protheus (Carga Inicial).sql:3239-3247`).

**Platform:**

- **Invoice Numbering Series** (`invoice_series`): one row per (billing office, document: invoice or draft, Series Kind). Series Kinds: `standard` (always), and optionally `foreign-currency`, `expenses-only`, `fees-only`, the three SISJURI bands. Columns: first number, **next number**, last number (a ceiling, null = none), active, legacy key. Reserved ranges are rows of `invoice_series_reserved (series, from, to, reason)`.
- **Which series** an Invoice takes: its **Payor's billing office**, frozen per Payor at emission (§3.4.2): the Payor's own office when it has one (`BA` §1.2), else the arrangement's, which is also the Pre-bill's. SISJURI does the same: `pd_multipayer` takes `nvl(payor's ORGNCODIG, pré-fatura's)` per Payor (`02 - Objetos BCSFaturamento Versao Atual.sql`:14673) and numbers a Payor whose office differs from the pré-fatura's with `fat_fn_numeracaofatura` in the Payor's office (:14947-14952, "multipayer Juritis"), consecutively for the Payors of one office; the others take the pré-fatura's office numbers. Within one office, LegalDesk numbers the Payors in Payor position order (largest share first, then id: `BillingArrangement.PayorsInOrder`, `prebill-emission.md` "Step 7 as built"), where SISJURI went by the Payor's address code (`ORDER BY cod_cliente, orgncodig, multipayer`): the same series and the same count of numbers, but which Payor takes which consecutive number may differ from the legacy. Then the kind: `foreign-currency` when the Invoice's currency is not the Tenant's Functional Currency and the office has that series; `expenses-only` when the Invoice bills only expenses and the office has that series; `fees-only` (shown as *Com honorários*) when the Invoice bills fees, **expenses included**, and the office has that series (owner decision 2026-12-03, as SISJURI's DIFNUMFATHON band, ATU:10625-10640, 10668-10681); otherwise `standard`. This is SISJURI's choice, written once as a pure function (`InvoiceSeries.Choose`) with conformance cases.
- **Allocation is gapless.** The number is taken in the Issuance's **last** transaction (§3.4 step 6): `UPDATE invoice_series SET next_number = next_number + k … WHERE id = ? ` returning the old value (portable: `SELECT … FOR UPDATE` then `UPDATE`), skipping reserved ranges, then the k documents get consecutive numbers in Payor order. When the Payors bill from several offices, each office's series is taken once in the same transaction for its own Payors (consecutive within it, in Payor order), the series rows locked in office order (level 9: `InvoiceNumbering.OfficeOrder`, the .NET `Guid` comparison of the office ids, ascending, in memory, never a database `ORDER BY`, whose uuid and RAW(16) orders differ; every multi-office take goes through `InvoiceNumbering.TakeManyAsync`, which uses it); a deadlock with another writer of several series (PostgreSQL 40P01, Oracle ORA-00060) is refused `busy` like a lock timeout; a refusal of any one (`no-series`, `series-exhausted`, `busy`) rolls every counter back, so each office stays gapless and nothing is issued. If anything after it fails, the transaction rolls back and so does the counter: no gap. The counter row is held only for the rest of that transaction (milliseconds; level 9 of the lock order, §3.4).
- **Unique** `(series_id, number)` (both databases) is the integrity check; it should never fire.
- **Unique per office** *(added 2026-12-05, Fable review of 4b-1)*: `invoice (office_id, invoice_number)` is unique too, because numbering is continuous per billing office (D3) and an office has up to four Invoice series. SISJURI refuses a number its office already used (-20051, ATU:10817-10834); LegalDesk 12's key holds the office too. So the series admin keeps an office's Invoice series' ranges `[first number, last number]` (no last number = up to the maximum; inactive series included, since they keep their numbers) apart: a new series, or a changed last number, that would overlap another Invoice series of the office is refused **`series-overlaps`**, naming that series' range. A firm adding an optional series sets the standard series' last number below it first. Draft series are numbered apart (their own table) and are not checked. The series save locks the office's series rows (5 s, then `busy`; a lock timeout on the insert is `busy` too, never `duplicate-series`). An office's first two series created at the same instant pass that lock; then this index refuses the repeated number at commit and the unit is refused **`number-taken`** (nothing kept, no number used) until the series are fixed.
- **Ceiling reached:** issue refused with `series-exhausted` naming the series; the Tenant Admin adds a new first number or a reserved range.
- **Display:** the number alone ("18345"). A series may have a display prefix (≤ 10, e.g. "SP-"), printed and exported but never part of the uniqueness. LEDES INVOICE_NUMBER is the prefix and number (`EB` `field-too-long` checks the 20 characters).
- **Draft Invoices** have their own `draft` series per office, as SISJURI. SISJURI's proof copies (*conferência*, type 5) are not a document here: the Pre-bill's PDF (`PR` §3.14 `print`) and the Draft Invoice's preview (§3.8.4) replace them.
- **Continuity with the legacy** (Pre-load, §6.3): each series starts at the legacy's `MAX + 1` for its office and band, with the legacy reserved ranges; the Cutover check (§6.6) repeats it from the final delta, so the first platform Invoice follows the last legacy one.
- **Administração › Séries de faturas** (`invoice-series.manage`): list per office, add a series or a reserved range, change the next number **upward only** (a lower next number could reissue a used one; refused with `series-would-reuse`, checked against the highest number issued in it), deactivate (an inactive Foreign currency, Expenses only or With fees series hands its invoices to Standard; only a missing or inactive Standard or draft series refuses with `no-series`). Every change is history.

### 3.4 Issuing (the Issuance job)

**Entry points:**

- the Pre-bill page: *Emitir minuta* / *Emitir fatura* (one Pre-bill, with the issue dialog);
- the Pre-bills list, tab *Encaminhadas*: bulk *Emitir* over a selection (≤ 500) or the filter ("todas as 1.240 encaminhadas para faturar"), with a single set of options;
- the Draft Invoices list and page: *Emitir fatura* from approved Drafts (one or bulk).

**The issue dialog** (single Pre-bill):

- Issue date (read-only: always today, §7 D1), due date per Payor (computed, editable);
- *Atualizar câmbio* with its default and the before → after table per Payor and in total (`PR` §3.10 item 3); "câmbio de N dias atrás" warning (`PR` §3.10 item 6);
- from approved Drafts, when the issuer turns the update **on**: a second confirmation, "Os valores serão diferentes da minuta aprovada pelo cliente", listing per Payor the approved and the new net;
- template and language per Payor (effective values, read-only here; changed on the arrangement or Payor);
- *Enviar ao cliente após gerar o PDF* (default off; §3.9);
- a summary: number of documents, their series and the first number that will be taken (informative: the final numbers are taken at commit).

**Bulk issue:** the same options minus per-Payor due dates (each uses its Payment Terms) and with the rate rule as the default per source (on from Pre-bills, off from approved Drafts), changeable for the whole set. One job per request, one unit per Pre-bill, like a batch (ADR-0047): each unit succeeds or fails alone; the result lists each Pre-bill with its numbers or its refusal code. `JobLimits(PerTenant: 2)`.

**One unit (one Pre-bill), in the worker** (job `invoice-issue`):

1. **Start** (short transaction; levels 2, 3 of `PR` §3.8.8): lock the header, check the state and `respread_generation = clean_generation` (else `recalculating`), lock every section, write state *Emitindo* and the Issuance row (`preparing`). Commit.
2. **Rate update**, when asked: as `PR` §3.10 item 4 (new rates and line factors, regroup, re-spread job, Cap Ledger re-reservation), then wait for the generation to be clean (≤ 6 s at the 1,000,000-line target, `PR` §3.10). Skipped otherwise.
3. **Materialise** (no locks on Pre-bill rows: the state is *Emitindo*, so nothing changes them): read the sections' stored amounts and arrangement-level lines (≤ 500 rows) and the snapshot; `SplitSection` per section in memory; write `issuance_amount`, `issuance_discount` and `issuance_exchange_rate` in multi-row inserts of 500, in transactions of ≤ 20,000 rows. A crash here leaves a `preparing` Issuance, which a retry deletes and rewrites (idempotent by Issuance id).
4. **Due dates** per Payor: §3.5, with `IBusinessDays` of the billing office.
5. **Documents' rows** (Draft Invoices or Invoices) with `number` null, the `addressee` JSON, the dates and totals (one per Payor; ≤ 500 rows).
6. **Commit** (the only transaction that matters, ≤ 1 s): levels 2 (header) (*amended 2026-12-05, §3.4.4: no level 1, the arrangement is not locked; while the Pre-bill is *Emitindo* only it changes its instalments, periods and ledger rows*), **2a (when issuing from Draft Invoices: those Drafts, in number order; each re-checked *Aprovada* under the lock when `billing.draftApprovalRequired` is on, else the unit is refused with `draft-not-approved`, nothing issued and no number taken; this closes the race with *Desfazer aprovação*, `PR` §3.8.8 "Approval against issue")**, 3 (sections, all), 7 (Cap Ledger), 8 (`prebill_totals`), then **9: the series rows, in (office, document, kind) order** (`PR` §3.8.8 as amended). Refused with `items-still-marking` if the previous item-status generation isn't done (§3.4.1). Re-check the state is still *Emitindo* and the generation is clean; take the numbers (§3.3); set the documents' numbers and state; Issuance `done`; Pre-bill *Minuta emitida* or *Faturada*; for an Invoice:
   - Fixed-fee Instalments on it → *Billed* (`PE` §6.1 status; SISJURI `FAT_CONDVENCIMENTOS.SITUACAO = 'F'`, ATU:18765);
   - Minimum and Excess Periods on it → *Billed* (`M3` §3.3, §3.6 `billing_period`);
   - Cap Ledger: one `Consume` row per Pre-bill with an overall-cap reservation, turning it into consumption without changing the remaining (`M3` §7 question 4, decided (a)); Carry and Draw rows stay as they are;
   - the Draft Invoices it came from → *Faturada* with the link;
   - outbox messages `InvoicesIssued` (Messaging) for Time & Expense, NFS-e and Receivables (§3.11-§3.12).
   Commit. Then queue the document job (§3.8).
7. **Time Entries → Billed** (after commit, worker, idempotent): Time & Expense sets the entries' `billing_status = 'Billed'` and the invoice reference through `IPrebillItems.MarkBilledAsync`, in batches of 5,000 ids per transaction, under the **item-status generation** of §3.4.1. Until it finishes, those entries are still "on a Pre-bill" and locked, so nothing a User can do differs. SISJURI sets `TIME_SHEET.SITUACAO = 'F'` in the issue transaction (ATU:18543); the platform moves it out of the critical transaction because the target Pre-bill has 1,000,000 entries.

A failed unit (any step before 6's commit) sets the Pre-bill back to its *Encaminhada* state (or *Minuta emitida* when issuing from Drafts), deletes its `preparing` Issuance, and keeps no number. A rate update already applied in step 2 stays (it is a recorded review event, `PR` §3.10 item 7).

**Issue from approved Draft Invoices:** with the rate kept (default), the Invoices **reuse the Drafts' Issuance** (same amounts, same rates; no step 2, no step 3); with it updated, a new Issuance is made and the Drafts point to the Invoices that replaced them. SISJURI copies the minuta's rates into the invoice (`FAT_CAMBIOMINUTA` → `FAT_CAMBIOFATURA_TMP`, UF:673-683) and its discount and texts (`pdDadosMinutaPreFat`, UF:3389-3460).

**One rate per issue** (`PR` §3.10 item 5): every document of one Issuance shares its rates. A bulk issue updates each Pre-bill's rate at that Pre-bill's reference date, which is the same date for all of them on an `issue-date` arrangement.

#### 3.4.2 Plan step 3a as built (2026-12-03)

Binding for the code of plan step 3a (§8); where it differs from §3.1-§3.4 it says why.

- **Pre-bill states added:** `forwarded-draft` (*Encaminhada para minuta*), `issuing` (*Emitindo*), `draft-issued` (*Minuta emitida*), `adjusting` (*Em ajuste*). `forwarded-invoice` and `invoiced` arrive with step 4, which issues Invoices: a Pre-bill forwarded *para faturar* before then would have no way forward.
- **Encaminhar para minuta** (`prebills.forward`; `PR` §3.3 row *Encaminhar*, minimum part): from *Revisada* or *Revisada com restrições* only; refused with `recalculating` while the generation is dirty and with `values-changed` while `valuesChanged` is pending (*Atualizar / Manter valores* is `PR` step 14; the reviewer cancels and generates again meanwhile); locks 2, then every section (3). Forwarding from *Em revisão* with the confirmation that names open sections is `PR` step 14.
- **Recolher** (`prebills.recall`): *Encaminhada para minuta* → *Em ajuste*, instruction required (≤ 2,000), every line and entry stays linked (`PR` §3.3 row *Recolher*); locks 2, then every section.
- **Em ajuste** is not editable in 3a: its banner shows the instruction and *Retornar à revisão* (`prebills.review-edit`) takes the Pre-bill back to its sections' roll-up (*Em revisão*, or *Revisada* (±) when every section is still concluded), from where a section is reopened and edited as usual. Editing while *Em ajuste* by `review-edit` holders (`PR` §3.3) is `PR` step 14. Locks 2 only (no section changes state). *Cancelar* (the Pre-bill, `PE` §3.2) is also allowed from *Encaminhada para minuta* and *Em ajuste*, as `PR` §3.3 says ("any state up to Encaminhada").
- **Issue request.** `POST /api/prebills/{id}/issue` and the bulk `POST /api/prebills/issue` (≤ 500 ids; the filter form comes with the Pre-bills list's *Encaminhadas* tab in step 4) write an `issue_request` with one `issue_request_unit` per Pre-bill and queue one `invoice-issue` job (`JobLimits(PerTenant: 2)`, timeout 2 h). The request answers 202 `{ jobId }` where `jobId` is the request's id, read at `GET /api/invoice-jobs/{jobId}`. The state and version are checked in the request too, so a stale or wrong-state Pre-bill answers 409 at once instead of a failed unit. Each unit keeps the version its Pre-bill had when the request was written (`issue_request_unit.prebill_version`, bulk requests included); the job refuses the unit `stale` when the Pre-bill changed while the request waited (recalled, edited, forwarded again), so it never issues amounts or typed due dates nobody looked at.
- **Documents' rows are inserted in the commit transaction** (step 6) with their numbers, instead of step 5 writing them with a null number: ≤ 500 inserts, batched, inside the ≤ 1 s budget; no row without a number is ever visible.
- **A failed unit keeps its Issuance row** as `failed` with its refusal code (its amount rows are deleted), instead of deleting it: the issue request names it, and the audit shows every attempt. Only `done` Issuances are read by documents.
- **A crashed unit** (worker died) is found on retry by the Pre-bill being *Emitindo* with a `preparing` Issuance of the same request: its amount rows are deleted and it is materialised again (idempotent by Issuance id). An issued unit's outcome (`issued`, its first and last numbers) and the request's count are written in the commit transaction with the Drafts, so a run that dies after the commit is never reported refused or not run; a unit whose Pre-bill is *Minuta emitida* by a `done` Issuance of the same request is reported issued.
- **Commit re-check:** under the Pre-bill's locks, before the number is taken, each Payor's Σ `issuance_amount` and Σ `issuance_discount` must equal its Draft's gross and discounts, and `issuance_exchange_rate` must hold one row per Pre-bill rate; otherwise `amounts-mismatch`. A run that outlived its lease and wrote over a resumed run's rows is refused instead of issuing totals its rows don't back.
- **Office:** each Payor's billing office, frozen at emission: the snapshot keeps it (`overrides.billingOffice`, with its origin) and so does the Payor's `prebill_payor_total.billing_office_id`: the Payor's own office (`BA` §1.2, SISJURI `CAD_MULTIPAYER_PASTA.ORGNCODIG`), else the arrangement's (`BA` §1, *Escritório faturador*; SISJURI's pré-fatura takes the billing Caso's `PASTA.ORGNCODIG`, "Escritório que será faturado", never the Caso's own `PASTA.ESCRITORIO`, which is the Matter's Office), which is also frozen on the Pre-bill (`prebill.billing_office_id`). The issue never looks at a Matter's Office, nor at the arrangement or Payor as they are now: a Pre-bill canceled to adjust and issued again numbers each Payor in the series it froze. Payor rows from before 2026-12-04 hold no office and mean the Pre-bill's (`IssueTerms.OfficeOf`). No office → `no-billing-office`, a defensive guard only (emission refuses an arrangement without an office, Billing Issue `no-billing-office`): set the office on the arrangement, cancel the Pre-bill and generate it again; never `no-series`, whose fix (a draft series) would not help. The issue dialog's preview shows, per Payor, its office and the number it would take, and every office's series (`allSeries`); the issue request's unit keeps the first number and, when every Draft took the same series, the last (null otherwise: the drafts' own numbers say).
- **Approval deadline:** `approval_due` stays empty until step 3c gives the arrangement its approval days; nothing shows *Prazo vencido* before then.
- **Payor data frozen:** the `addressee` JSON holds the Payor's Person id, name and tax ID as of the issue date (`IPersonDirectory`), the address chosen on the Payor (or the Person's first address), its PO number, its Invoice Contacts in order, the effective currency, languages and own discount with their origin (from the snapshot), and the Payment Terms used with their origin (Payor, arrangement or default). The snapshot predates Payment Terms (§3.5, plan step 2), so the terms are read from the arrangement at issue, the only time they matter.
- **Checks at materialisation:** for each Payor, Σ of its Issuance rows must equal its `prebill_payor_total` gross and discounts to the cent (both are `SplitSection`), and its net in its own currency must equal the stored `NetInPayorCurrency`; a difference refuses the unit with `amounts-mismatch` and logs an error for Operations. A Pre-bill whose Payor × Matter rows are still stored (`SplitStored`, generated before 2026-12-02 and not yet retired) is refused with `legacy-split`: cancel and generate it again.
- **Guards built in 3a:** `invalid-state`, `stale`, `recalculating`, `busy`, `net-not-positive` (a negative Payor net; zero is issued, O7), `payor-without-address`, `no-billing-office`, `no-series`, `series-exhausted`, `amounts-mismatch`, `legacy-split`, `expenses-not-supported` (expenses on the Pre-bill, until the expenses slice), `due-date-before-issue` (a typed due date before today). The issue dialog's preview shows every one of them it can know before the click (`legacy-split` and `expenses-not-supported` included) and disables *Emitir minutas* with the reason. `missing-exchange-rate` comes with the rate update (3b); `template-missing` with documents (step 5); `items-still-marking` with step 4.
- **Approval attachment** (the Client's e-mail as a PDF) is part of step 5, which brings `IFileStore` documents to Drafts; 3a records who approved on the Client's side (≤ 200) and a note (≤ 2,000).

#### 3.4.3 The issue path hardened before Invoices (plan step 4a, 2026-12-05)

Binding for the issue job (`invoice-issue`) from plan step 4a; it closes the six items §8 listed from the 3a reviews before step 4 issues Invoices on the same path.

- **(i) Fence by job attempt.** The worker's claim raises a job's attempt, including when it takes over a run whose lease expired, so the attempt is a fencing token. It is not strictly increasing: the runner gives an attempt back when it releases a claim before the run starts, or when a worker stopping puts the job back after its handler returned; so an equal attempt is only ever handed out after the run that held it has ended, and two live runs never share one. The Issuance stores the attempt of the run that owns it (`issuance.run_attempt`): written at Start and again when a run resumes a `preparing` Issuance, by an `UPDATE` that always runs and comes **before** the old rows are deleted, so it waits for a chunk an older run may be writing (a wait past 5 s there is a technical failure, counted as a start and retried, never `busy`: a `busy` refusal with no Issuance of its own would leave the Pre-bill *Emitindo*). Every later write of the unit takes the Issuance's row first with `WHERE run_attempt = mine AND state = 'preparing'` (Oracle: `FOR UPDATE WAIT 5` first): each chunk of Issuance rows is written in one transaction with that fence, and the commit takes it after level 8. A run that finds a higher stamp, or the Issuance no longer preparing, stops at once and writes nothing (`IssueFencedException`); the job runner already ignores the outcome of a run whose lease was lost. A failure path (`FailAsync`, the job's end included) takes the Issuance's row **before** deleting its rows, so a chunk still being written commits first and is deleted with the others: a failed Issuance never keeps rows; it refuses to touch an Issuance stamped by a newer run. The Issuance row is taken after the header (level 2) and the totals (level 8) and before the series (level 9) in every path that holds more than one of them, so the `PR` §3.8.8 order gains no cycle; a chunk transaction holds only it.
- **(ii) Issue date and number order.** The issue date is fixed at Start (today in the Tenant's time zone, by the worker's clock) and the numbers at commit. Each series row keeps the latest issue date it numbered (`invoice_series.last_issue_date`, written with the numbers, under the series lock; filled at the migration from the Drafts already numbered). Holding every series row it numbers in, the commit requires the unit's date to be **at least the latest date of those series and at least today by the worker's clock**. When it is earlier (a unit across midnight, resumed the next day, or run on a worker whose clock is behind one that already numbered the next day), the transaction rolls back (no number kept), the Issuance is dated forward to that day (`issuance.redated_at`), its rows are written again with due dates from the new date, and the unit commits again; after two re-dates it is refused `issue-date-changed`. A unit is **never dated back**: a date ahead of the worker's clock (set by a faster worker's start) is kept, and a unit resumed on a later day is dated forward at its resume. The Pre-bill's history (`DraftsIssued`) records the issue date and, when re-dated, the date it started with. Because the order rests on the series row and not on any clock, **in each series a higher number never has an earlier issue date**, whatever the workers' clocks say. The series' date is not a list field: only the issue reads it. *Invoices (4b), provisional:* whether an Invoice that crosses into a new **month** is re-dated or refused is an open question for the owner and the Domain Expert (§7, Q1 of 2026-12-05). Until it is answered, an Invoice is re-dated only **within the month it was dated in**; a re-date into the next month (at the commit or at a resume) is refused `issue-date-changed`, no number kept, and the User issues again (answer (b)). The rule is one function, `IssueDateRule.MayRedate`, so answer (a) (re-date across months too) changes one line. Drafts re-date across months (a Draft has no fiscal effect).
- **(iii) Scale test.** `DraftInvoiceIssueRunTests` (the issue path's run, clock and scale cases, one Tenant per class with an office and series per test): two issue jobs at once (the runner starts both, `JobLimits(PerTenant: 2)`; the test checks their units overlapped) over 20 Pre-bills of ten Payors each, 200 Drafts in one office's series, with the day turning at midnight after the tenth commit: the numbers are one contiguous range, each Pre-bill's Drafts consecutive in Payor order, the dates never go down along the numbers, and at least one unit was re-dated. A second test moves the clock back (a worker behind): a later unit is dated forward to the series' day, and a resumed unit keeps its later date. Both run on PostgreSQL and Oracle (CI). The 200-Invoice version comes with step 4b on the same harness.
- **(iv) Test seam.** The commit's checkpoints are an injected `IIssueCheckpoints` (production: a no-op singleton), replacing the process-wide static hook; a test registers its own on its own host, so a hook never reaches another test's jobs. A checkpoint inside the chunk transaction (after the fence, before its commit) lets tests hold an older run there while a newer run resumes, or while the job's end fails the unit.
- **(v) Oracle locks in the job.** The job raises its command timeout to 5 minutes, so on Oracle an `UPDATE` waiting for a lock would stall that long. The job now takes the header, the totals row and the Issuance row with `SELECT … FOR UPDATE WAIT 5` first (as sections and series already did), so a lock wait ends `busy` after 5 s. Request paths keep their plain no-op update, bounded by the request's own command timeout (their query budgets on Oracle are unchanged).
- **(vi) One failing unit doesn't end the request.** Each start of a unit is counted first, by an atomic update while it is pending (`issue_request_unit.attempts`). A technical exception in a unit starts it again (it resumes; its `preparing` rows are written again); on the start after the third (`IssueRequestUnit.MaxAttempts`), the unit is refused **`failed`**, its Issuance `failed`, the Pre-bill back to its *Encaminhada* state, no number kept, and the request goes on with its other units. The issue job may run five times (`JobLimits.MaxAttempts`), more than a unit's three starts, so a unit that kills its worker on every start is refused `failed` on the job's fourth run and the other units still run; if further units kept killing workers, the job's own limit would end it and they would say `not-run`. *Clarified 2026-12-05 (Fable review of 4a):* a start is counted before it does anything, so a start the worker abandons (stopping, cancelled) counts as one of the three. A second unit that also kills its worker on every start then has only the job's fifth run left: its second start is the job's last, the job's limit ends the request, and that unit and every later one say `not-run` (its Issuance `failed`, no number kept). So the guarantee is one poisoned unit per request; a request of 500 units is never left *Emitindo*, but two poisoned units end it. Cancellation, a lost lease and a database that can't count the start still end the run, and the job retries as before.
- **Bookkeeping.** A unit's outcome is written by a conditional update while it is still pending, so a refusal (a `busy` at Start, the job's end) never overwrites a unit a commit issued; the commit writes *issued* in its own transaction and wins over a refusal written meanwhile. The request's issued and refused counts are recomputed from its units (≤ 500 rows by key) after each unit, in the commit, and at the end, never incremented in memory, so two runs writing at once can't lose one. The job's end reloads what it changes after failing a unit's Issuance, and ends the request; since nothing would run it again, a `busy` there (a commit holding the Pre-bill past 5 s) is tried again up to four times before it is logged, and a unit the late commit issued stays issued.

#### 3.4.4 Plan step 4b-1 as built (2026-12-05): Invoices from a Pre-bill

Binding for *Emitir fatura* from a Pre-bill, on the issue path of §3.4.3. Built with the rates kept, as 3a; the Faturas list and page come with 4b-2 (§8).

- **States.** `forwarded-invoice` (*Encaminhada para faturar*) and `invoiced` (*Faturada*), with their CHECK values on both databases. **Encaminhar para faturar** is `POST /api/prebills/{id}/forward` with `document: "invoice"` (`"draft"`, the default, as before): *Revisada* (±) → *Encaminhada para faturar*, `prebills.forward`, the same guards as for a Draft. **Recolher** works from either *Encaminhada* state. A Pre-bill *Encaminhada para faturar* can be cancelled; a *Faturada* one cannot (the cancels of §3.7 come with step 7).
- **`draft-required`.** A Pre-bill whose snapshot says `draftRequired: true` is refused *Encaminhar para faturar* (409 `draft-required`), the preview lists the problem, and the issue refuses the unit at its start. Snapshots carry `draftRequired` from plan step 3c; until then nothing is refused.
- **Issue.** `POST /api/prebills/{id}/issue` and the bulk `POST /api/prebills/issue` take `document`; the route admits `draft-invoices.issue` or `invoices.issue` and the handler requires the one of the document (403 otherwise). The request, job, units, fence, re-date and bookkeeping are those of §3.4.3; the Issuance records its document. The preview answers for the document the Pre-bill's state issues (`document` in the answer) and shows the Series Kind it chose.
- **Series.** `InvoiceSeries.Choose` with the Pre-bill's currency against the Functional Currency (BRL), fees (expenses are still refused, `expenses-not-supported`), and the office's active kinds: foreign currency, then fees, then standard. Every Payor of a unit takes the same kind, so each office locks one series row, in office order (level 9). The Invoice keeps its series and kind.
- **The `invoice` table.** As `draft_invoice` without the approval columns, plus `series_kind`, `legacy_key` (unique; the history Pre-load, step 9), the cancel columns (step 7), `state` (`Issued`, `Canceled`), `invoice_number` (`NUMBER` is reserved on Oracle); unique `(series_id, invoice_number)`; the §4 list indexes; cross-module keys to `client` and `office` (ADR-0031).
- **Commit effects** (§3.4 step 6), in the same transaction as the numbers: the Pre-bill's Fixed-fee Instalments on it → *Billed* (found among its arrangement's instalments *on a Pre-bill* whose id is one of this Pre-bill's line sources, by the unique `(prebill_id, source_id)`); its Billing Periods on it → *Billed* (by `billing_period (prebill_id)`); one Cap Ledger `Consume` row per arrangement and currency with the Pre-bill's net reservation (the sum of its Reserve and Release rows), which the arrangement's running sums, the nightly check and a later reversal all ignore: the remaining does not change (`M3` §7 q4 (a)). The commit takes no arrangement lock (level 1): while the Pre-bill is *Emitindo*, only it changes these rows (its instalments are locked, its periods are not offered to another Pre-bill, its ledger rows are its own), and an arrangement save with a stale instalment version conflicts. The history records `InvoicesIssued` (numbers, Issuance, series, issue date, the date it started with when re-dated), and each Invoice an `Issued` event. Time Entries stay *on the Pre-bill* and locked until 4c (§3.4 step 7); `InvoicesIssued` to other modules is 4c too.
- **Issue date bounds** (Fable review of 4a; tightened below, "Re-dating, both bounds"). (1) Holding the series rows, the commit refuses the unit **`clock-ahead`** when its date (its own, or the date the series and the clocks require) is later than the database's day five minutes from now, by the **database clock** (`clock_timestamp()` on PostgreSQL, `SYSTIMESTAMP` on Oracle, in the Tenant's time zone): a worker whose clock runs ahead never moves a series' last issue date forward for good. Nothing is kept; the error is logged. (2) The month rule of §3.4.3 item ii (provisional).
- **Re-dating, both bounds** (*amended 2026-12-05, reviews of 4b-1*). The unit's date must be at least the series' last date, today by the worker's clock **and today by the database's clock**: a worker running behind the database never dates an Invoice in the month that has just ended (it is re-dated forward, or, for an Invoice across a month, refused `issue-date-changed`). The upper bound compares instants: a date later than the database's day **five minutes from now** is refused `clock-ahead`, so only in the last five minutes before midnight can a worker or series slightly ahead date the next day; a worker hours ahead in the evening never pushes an office's series into tomorrow (or the next month) while every other worker is still on today. A unit **resumed** in a later month is refused `issue-date-changed` at its resume, before its rows are written again. *Recovery:* if a series' last issue date is ever ahead of the database's day (a hand fix, a host with a wrong clock), every issue of that series is refused `clock-ahead` until that day; nothing is lost and no API lowers the date (a lower date could put a higher number before a lower one). Support sets it back to the latest issue date of the series' documents, in one statement, with a line in the series history (`InvoiceSeriesChange`, action `corrected`).
- **Platform-billed rows and the Pre-load** (*added 2026-12-05*). An instalment billed by our Invoices keeps the Pre-bill that billed it (`fixed_fee_instalment.billed_prebill_id`); with *on a Pre-bill*, that makes it the platform's (`OwnedByPlatform`), and a Pre-load re-run or the Cutover's delta never writes the legacy's status over it (the legacy still shows it pending; without the guard the next generation would bill it twice). A Billing Period on or billed by one of our Pre-bills (`billing_period.prebill_id` set) is the platform's in the same way. `ApplyLegacy` throws for both, so a later step that forgets the guard fails loudly. Tested by `SisjuriInstalmentsPreloadTests` (re-run after a platform invoice).
- **Structural guards.** Unique `invoice (issuance_id, payor_position)`: one Invoice per Payor of an Issuance (never fires; the header lock and the states hold any second issue). The CHECK on `invoice.series_kind` is named `CK_INVOICE_KIND_OF_SERIES` on both databases (Oracle names constraints per schema; `CK_INVOICE_SERIES_KIND` is `invoice_series.kind`'s).
- **Oracle.** The commit's recount of the request's counts takes the `issue_request` row with `FOR UPDATE WAIT 5` first, so a wait there is `busy` after 5 s instead of the job's 5-minute command timeout (§3.4.3 item v).
- **Pre-load** (§6.3): each Invoice series' `last_issue_date` is the latest `RCR.FATURA.DATA_EMI` (day) of its band, any situation, never a day after the Pre-load's; rows dated after it are kept and reported per office (`legacy-invoice-future-dated`, a warning). Raised only, so a re-run after the platform issued keeps the platform's day. Draft series: `RCR.FATURAMINUTA` has no issue date the step reads, so none.
- **Permission.** `invoices.issue` (the Faturista and the Administrador de faturamento, by migration with a Profiles history row, as 3a); the Workflow Templates and the interview move it out of `pending` (templates and interview version 3: the new-version banner and Notification of `WT` §3.7).
- **Screens.** The Pre-bill page's issue bar: *Encaminhar para faturar* beside *Encaminhar para minuta*; *Emitir faturas* and *Recolher* on *Encaminhada para faturar*; the issue dialog for Invoices; the Invoices' numbers on a *Faturada* Pre-bill (listed, not linked, until the Faturas page of 4b-2); each disabled action says why; Feature Guide and tour steps in the three languages.
- **Tests.** `InvoiceApiTests` (Example 1's invoice half and the production database clock; recall and `draft-required`; the separate issue permissions (403 each way, single and bulk); the three commit effects in one bulk request with the nightly check clean; `clock-ahead` (days and an hour ahead), a re-date within the month, the refusal across it, a worker behind the database, a resume in the next month; the Series Kind end to end with the preview naming the series the commit takes; `series-overlaps`), the 200-Invoice run of `DraftInvoiceIssueRunTests` (two jobs across midnight, gapless and chronological, on both databases), `InvoiceSeriesPreloadTests` (the latest legacy day, the future-dated row reported and ignored).

#### 3.4.5 Plan step 4b-2 (2026-12-05): the Faturas list and page, and the Pre-bills list's *Encaminhadas* tab

Binding for the screens of §3.15 that 4b-2 builds; the rest of §3.15 (send, reissue, cancel, PDFs, LEDES, the numbering banner) comes with its steps.

- **Faturas list** (`GET /api/invoices`, `invoices.view` or the visibility rule of §3.13, the same code as the Minutas list): tabs *Emitidas · Canceladas · Todas* with counts (one grouped count on the first page over **at most 50,001** of the filter's Invoices: above 50,000 every count is a lower bound, shown "50.000+", and the pager and export show no total), **totals per currency** of the chosen tab and filters (net, and gross with discounts, with `billing.view-amounts`) on the first page **when the filter holds ≤ 50,000 Invoices**; above that the totals say "Filtre para ver os totais" (a sum over millions of rows is not a request's work, §4). The filters are the list's `ListFields` (advanced filter and chips): number (range), series, Series Kind, office, Client, arrangement, billing attorney, issue date, due date, currency, gross, discounts, net, net in the Payor's currency, state, Pre-bill number. Sorts: issue date (default, newest first), number, due date; keyset on the sort key and the id (`ListCriteria`), never OFFSET. **Not filterable or sortable:** the Payor's name (a contains search over millions of Invoices has no index; filter by Client instead), the net as a sort key (no index; filter it instead); replaces, sent and document state come with steps 5-7. The screen's advanced filter offers every field but the series id, which only the API and the export take: series kind and office name the series together, and the series list is `invoice-series.manage`'s. Columns: number (with prefix), Client, Payor, issue date, due date, currency, net, state, Pre-bill (link). Row *Ações*: *Abrir*, *Abrir pré-fatura*. Export (ADR-0048) source `invoices`: every list field, the filters and order of the screen.
- **Invoice page** (`GET /api/invoices/{id}`, `/matters?after`, `/history?before`): the header (number with prefix, series and kind, state, Client, Payor, arrangement, Pre-bill link, issue and due dates), totals, the Payor's currency and rate, the addressee as issued, the rates kept; sections *Casos* (the Payor's amounts per Matter from the Issuance, keyset 50 by Matter position and kind, with discount lines) and *Histórico* (events, keyset 50). The lines with the Payor's share (`PayorLineShares`) come with 4d; until then the page links to the Pre-bill's lines (at 100%).
- **Pre-bill page:** the Invoice numbers link to their pages.
- **Pre-bills list:** tab **Encaminhadas** (both forwarded states, one count) and tabs **Minuta emitida** and **Faturadas**. On *Encaminhadas*, bulk *Emitir* over a selection (≤ 500 Pre-bills, as before) or **the filter** ("todas as 1.240 encaminhadas para faturar"): `POST /api/prebills/issue` with `{ document, filter: { clientId, arrangementId, batchId, billingAttorneyId, feesTo }, expectedCount }`. The server reads once the ids and versions of the Pre-bills *Encaminhada* for that document matching the filter (in the list's order, newest first, at most 5,001) and decides every answer from that read: 409 `nothing-to-issue` when there are none, 422 `too-many` above 5,000, 409 `counts-changed` (with the count) when it is not `expectedCount`, 409 `already-issuing` when one of them is still pending in a queued or running issue (two Users issuing the same filter; two requests saved at the same instant both pass, and their units are refused one by one as before). Otherwise it writes **one request per 500** Pre-bills, their units and **their jobs in one transaction** (a request never exists without its job; the single issue does the same), answering 202 `{ jobIds, total }`. `expectedCount` is a count, not a set: a Pre-bill recalled and another forwarded meanwhile pass it, and every Pre-bill taken still matches the filter and is forwarded for the document; each unit is re-checked under its Pre-bill's lock (`invalid-state`, `stale`). The screen follows every job and sums their outcomes; an answer that is not the request (404, 403, or five failures running) stops the following and says the issue goes on in the background. The document is chosen in the dialog; a filter over both forwarded states issues only the chosen one's.
- **Visibility** of an Invoice: as a Draft's (§3.13): `invoices.view`, the issue and draft Permissions, or the billing attorney, or a reviewer of its Pre-bill while their Active Profile reviews.

#### 3.4.1 Item status after commit: one generation at a time

Three acts change the status of a Pre-bill's Time Entries after their own commit: issue (*Billed*), *Cancelar e corrigir* (back to "on the Pre-bill") and *Cancelar e liberar* (*Unbilled*, off the Pre-bill). They run in the worker because the target Pre-bill has 1,000,000 entries, so they must never overlap or arrive out of order.

- **The generation.** The Pre-bill header holds `item_status_generation` *g* and `item_status_done` *d* (both start at 0). Each of the three acts, in its own commit, checks *d* = *g* (else 409 **`items-still-marking`**), sets *g* + 1 and writes one outbox message `PrebillItemStatus { prebillId, generation: g + 1, target: billed | on-prebill | released, invoiceRef }`.
- **The consumer** (Time & Expense, worker). It keeps, per Pre-bill, `prebill_item_sync (prebill_id, generation, target, after_entry_id)` in its own schema. A message with a generation **below** the stored one is stale and skipped; an equal one resumes from `after_entry_id`; a higher one replaces the row. It pages the Pre-bill's item ids by keyset through Billing's `IPrebillLineSources` (`(prebill_id, id)`, 5,000 at a time) and, per batch, in one transaction: sets the target status on the entries still linked to this Pre-bill (`UPDATE … WHERE id IN (…) AND prebill_link = ?`), writes their history rows, and moves `after_entry_id`. At the end it publishes `PrebillItemStatusDone { prebillId, generation }`, and Billing sets *d* = that generation when it equals *g* (header only, level 2).
- **Refusals while *d* < *g*:** both cancels and Reemitir answer 409 `items-still-marking`, "Os lançamentos desta pré-fatura ainda estão sendo atualizados (62%); tente em alguns minutos". *Retornar à revisão* and every review edit on a Pre-bill back *Em ajuste* answer the same, and so does the start of a new issue. The screens show the progress (`GET /api/prebills/{id}` returns `itemStatus: { generation, done, progress }`) and retry by themselves every 5 s. The progress comes from the consumer's position over the line count.
- **Why no entry ends *Billed* on a cancelled Invoice, and none is lost:**
  1. At most one generation is in flight per Pre-bill, because no act starts generation *g* + 1 until *d* = *g*.
  2. Messages are delivered at least once (outbox); a redelivered or late message has a generation below the stored one and is skipped, so an old "billed" can never land after a newer "released".
  3. Each batch is idempotent: it sets a target, it doesn't toggle, and it touches only entries still linked to this Pre-bill.
  4. The keyset covers every line source of the Pre-bill, and `after_entry_id` only moves forward with its batch's commit, so a crash resumes without skipping.
  5. The entries are locked to the Pre-bill throughout (`TimeEntry.Locked`), so no User changes them in between.

  So when *d* = *g*, every entry of the Pre-bill has exactly the status of generation *g*, which matches the Pre-bill's state. A property test interleaves issue, both cancels, redeliveries and crashes at random batch boundaries, on both databases, and checks this.

### 3.5 Payment Terms and the due date

**SISJURI** (`SSJR.FAT_FN_DATAVENC(office, client, caso, currency)`, ATU:9861-10453; called for the invoice queue at ATU:3710 and for the minuta at ATU:3797):

1. **Where the terms come from:** the Caso's rows in `SSJR.CAD_CAS_DIASVENC` when it has any (ATU:9885-9897), else the Client's in `SSJR.CAD_CLI_DIASVENC` (from ATU:10157), else the old rule (ATU:10437-10441).
2. **Type D, days after issue:** the reference date = issue date + *n* days, or + *n* business days of the office when `DIASUTEIS = 'S'` (`RCR.FN_PROXDIAUTIL`, ATU:9899-9911; Client rule ATU:10162-10166).
3. **Type M, days of the month:** the first listed day, in ascending order, that falls on or after the reference date in the same month (a day beyond the month's end means its last day; with business days, the next business day, and February above 28 the previous business day of the month's end); if none, the smallest listed day of the next month (ATU:9913-10000).
4. **Type S, days of the week:** otherwise, the first listed weekday on or after the reference date in that week, else the next week's (`ULTIMO` flag for the last such weekday; ATU:10001-10150; Client rule from ATU:10283).
5. **Old rule:** issue date + `SUGVENCNAC` days (national currency) or `SUGVENCINTER` (other currencies), preferences per Client, then the next business day (ATU:10437-10441).
6. **Not found by a rule:** the next business day of the result (ATU:10444-10448).

**Platform:** **Payment Terms** on the Billing Arrangement (`paymentTerms`, copied from the Client's default when the arrangement is created, `BA` rule "Client defaults are copied", ADR-0045 note of 2026-11-30), overridable per Payor (`BA` §1.2 override list gains it). Fields: days after issue and whether they are business days; allowed days of the month (list of 1–31, with business-day adjustment); allowed weekdays with "last of the month" flag; **default when none: SISJURI's old rule**, the Client's own days or else the Tenant Settings `billing.defaultDueDays.national` and `.foreign` (from `SUGVENCNAC` / `SUGVENCINTER`), by the Invoice's currency. One pure function `PaymentTerms.DueDate(issueDate, terms, BusinessCalendar)` (Billing Domain) computes it; conformance cases in `tests/conformance/due-dates.json`, generated from the legacy function's branches above (both suites run it). The Billing Arrangements list gains `paymentTerms` as a list field (a summary text column: filter by "has terms", sort and export; the detail is not filterable: long structured value, as CLAUDE.md allows).

**As built (plan step 2, 2026-12-03).** Terms are stored as JSON (`billing_arrangement.payment_terms`, `billing_arrangement_payor.payment_terms_override`, `client_payment_terms.terms`); the Client's default is copied when an arrangement is created (by a User or with a new Matter) and never read at issue. The list field is `hasPaymentTerms` (filter and sort) with the summary in the export (`payment_terms`). Where SISJURI's two copies of the rule differ, the Client copy (from ATU:10157) is followed for both: a month day beyond the month's end is its last day; with business days, the next business day in the month, else the previous one; the next month's smallest day is likewise capped, then moved to the next business day. Not ported, as defects of the legacy function: the Caso copy's next-month fallback that adds the day number as business days (`FN_PROXDIAUTIL(…, vliDiaMes)`, ATU:9981) and its error for day 31 in a 30-day month; the weekday branch's month taken from the day after the one found (ATU:10075, 10358). A weekday found is the earliest listed weekday on or after the reference date; "last of the month" is the last listed weekday of the reference month, or of the next month when that one is already past (SISJURI picks by weekday number within the month's last partial week, ATU:10083-10149, 10366-10430). A day found by a month day or weekday moves to the next business day of the billing office when the Tenant Setting `billing.dueDateNextBusinessDay` is on (default; off keeps SISJURI's behaviour, which never moves it); every other result moves (ATU:10444-10448). Without terms, the days after issue are the Client's own `client_payment_terms.days_national` / `days_foreign` by the Invoice's currency (Functional Currency or not), else the Tenant's `billing.defaultDueDays.*` (`PaymentTerms.DefaultDays`, conformance `defaultDays`). Stored terms are compared as values, never as text (PostgreSQL's jsonb returns its own canonical text). Pre-load: `CAD_CLI_DIASVENC` → Client default terms; a Client's own `SUGVENCNAC` / `SUGVENCINTER` → its own days; `CAD_CAS_DIASVENC` → the arrangement billing the Caso's fees this month (several Casos differing: the group's lead Caso's, or the Client's when it has none, `payment-terms-member-differs`); arrangements without Caso rows take their Client's; a row whose value is missing or out of range is left out and named in the Data Issue `payment-terms-invalid` on the Client or the arrangement (a missing D value is ignored, as SISJURI's `MIN`); month days whose `DIASUTEIS` differ count as business days only when all are (`payment-terms-business-mixed`); `S` rows read `TO_CHAR(date, 'd')` with Sunday = 1 (NLS territory Brazil).

**For Issuance (plan step 3, binding).** The due date is computed on the **calendar of the Payor's billing office** (`IBusinessDays.GetAsync(officeId)` of the office frozen for that Payor at emission, §3.4.2: its own office, else the Pre-bill's), never the Tenant calendar (`GetAsync(null)`). The number is taken with `InvoiceNumbering.TakeAsync` inside `PrebillLocks.GuardAsync`, so a series lock that times out (PostgreSQL `lock_timeout`, Oracle `WAIT 5`) is the refusal `busy` (409), like every other Pre-bill lock. The editor's due date example already counts on the billing office's calendar (`GET /api/payment-terms/rules?arrangementId=` returns `officeId`; `ClientPaymentTermsService.BillingOfficeAsync`): the arrangement's billing office (`billing-arrangements.md` §1); at issue, the one frozen for each Payor (§3.4.2). A Client's default terms and an arrangement with no office yet show the firm's calendar.

### 3.6 Exchange rate and Payor split at issue

Built exactly as `PR` §3.10 decided (owner decision 2026-12-02): the arrangement setting "Data do câmbio" (`prebill-date` / `issue-date`), *Atualizar câmbio* on by default from a Pre-bill and off from an approved Draft Invoice, always changeable, the recompute with caps re-reserved, one rate per issue, the old-rate warning (`billing.exchangeRateAgeWarningDays`, default 7, `PR` §7 D3), and the audit event. This Spec adds only:

- **The rates are copied** into `issuance_exchange_rate` (from, to, rate `numeric(18,10)`, rate date, source, bulletin, look-back days), SISJURI's `SSJR.FAT_CAMBIOFATURA (FATURA, ORGNCODIG, COD_CONV, VALOR)` (ATU:19185-19188) and `FAT_CAMBIOMINUTA` (ATU:20075-20079). The document prints them ("Taxa de câmbio: 1 USD = 5,2000 BRL, PTAX de 04/01/2027").
- **The Payor × Matter split is materialised** in `issuance_amount` (§3.2), which `prebill_payor_amount` was kept for (ADR-0057 Consequences). `prebill_payor_amount` stops being written for any Pre-bill; the M5 migration copies its rows for Pre-bills already *invoiced* (none exist before M5) and the table is dropped one release later.
- SISJURI also lets the operator type a rate on the print queue (`BF/Frames/EmissaoFaturaFilaImpCambioFA.pas:39-45`). **Not ported**: rates come only from Indicators (`M3B` §3.5); a Tenant that needs a contractual rate records it there as source "Tenant" (`M3B` §3.5).

### 3.7 Cancel and reissue

Guards common to every cancel of an Invoice (each a 409 with its code):

- `items-still-marking`: the item status of the last act is still being applied (§3.4.1).

- `invoice-has-receipts`: Receivables (M7) registered `IInvoiceCancelGuard` and a payment is recorded. SISJURI refuses when the invoice was received (`OperacaoFaturaDetalheFA.pas:107-127`, also through Protheus at :90-96). Until M7 the guard does not exist and nothing refuses.
- `invoice-has-service-tax-invoice`: the NFS-e module (M6) registered its guard and a valid NFS-e exists for the Invoice. SISJURI refuses with a valid NF (`OperacaoFaturaDetalheFA.pas:143-159`). The NFS-e is cancelled there first, under its own rules (M6).
- `carried-balance-used`: a later Pre-bill drew from or consumed a Carried Balance this Invoice carried (`M3` §3.5). SISJURI only warns (`OperacaoFaturaDetalheFA.pas:171-201`); the platform refuses with the later Pre-bills named, because reversing this Invoice's Carry would leave the later Draw unbacked. Cancel the later one first.
- Reason required (≤ 2,000). Cancel date = today (*Decided 2026-12-03, §7 D1 (a)*; SISJURI dates it by `FAT_FN_DATAEMICANCFATURA(office, 'C')` and refuses a cancel date before the issue date, CAD02:856-866).

**Credit notes:** none. Neither legacy system has a credit note or "fatura de desconto" (searched: `BF`, `CAD02`, `LD`, `BKO`); SISJURI corrects by cancel and reissue only. A correction after the Client paid belongs to Receivables (M7: credit, refund or a negative adjustment), not to billing. Noted for M7.

#### 3.7.1 Reemitir (one Invoice, same amounts)

For an Invoice whose amounts are right but whose address, contacts, PO number, invoice texts or due date are wrong. One transaction, levels 2 (header), 2a (the Invoice) and 9 (series) of `PR` §3.8.8:

- the old Invoice → *Cancelada* (reason, `replaced_by`);
- a new Invoice, same Issuance and Payor position (same amounts, rates, lines), new number from the same series, issue date today, the **current** Payor data (address, contacts, PO from the arrangement's current Payor, matched by Payor id; refused with `payor-removed` when the Payor is no longer on the arrangement, and with **`payor-person-changed`** when that Payor is now another Person (another CNPJ or CPF): "O pagador mudou; use Cancelar e corrigir", because a different debtor is a different Invoice, with its own taxes and NFS-e), the texts and due date typed in the dialog, `replaces` = the old one;
- nothing else changes: entries, instalments, periods, Cap Ledger, the Pre-bill (still *Faturada*);
- the PDF of the new Invoice is queued; the old Invoice's documents stay.

SISJURI: the operator picks the cancelled invoice in the issue queue (`BF/Frames/EmissaoFaturaFilaImpSubstituidaFA.dfm:97-103`, `WHERE A.SITUACAO = 'C'`), and the new one records it in `RCR.FATURA_SUBSTITUIDA (FATURA, ORGNCODIG, FATURA_ANTIGA, ORGNCODIG_ANTIGA, OBSERVACAO)` (ATU:19191-19195). There the invoice is cancelled first, with all its effects, and issued again from the queue; the platform does it in one step and touches no item.

#### 3.7.2 Cancelar e corrigir (all of the Pre-bill's Invoices → Pre-bill *Em ajuste*)

*Decided 2026-12-03 (§7 O1 (a)).* For amounts that are wrong. One transaction (levels 1, 2, 2a, 3 all, 7, 8 of `PR` §3.8.8):

- every *Emitida* Invoice of the Pre-bill → *Cancelada*; numbers kept;
- the Pre-bill → *Em ajuste* with the instruction, editable again (`PR` §3.3);
- **items stay on the Pre-bill**: Time Entries go back from *Billed* to "on a Pre-bill" (`IPrebillItems.UnmarkBilledAsync`, after commit, a new item-status generation, §3.4.1), instalments and periods back to *OnPrebill*; the Pre-bill is editable once that generation is done;
- Cap Ledger: a `Unconsume` row turns the consumption back into a reservation (remaining unchanged); Carry and Draw rows stay (the Pre-bill still exists). *Note for step 7 (review of 4b-1):* `CapLedgerWrites.Reversal` skips `Consume` rows and writes a `Release` of the net reservation, which suits *Cancelar e liberar* (§3.7.3) but not this: *Cancelar e corrigir* writes its own `Unconsume` and must not reuse `Reversal` as it is;
- the valuations stay frozen until review thaws them (`PR` §3.3).

When the Pre-bill is issued again, the new Invoices record `replaces` per Payor position, and their documents print "Substitui a fatura N". Review work is never lost: this is the improvement over SISJURI, where cancelling releases everything (CAD02:665-797) and the pré-fatura is not restored (no code sets `PRE_FATURA.SITUACAO` back from 6; UF:3770-3773 shows 6 also for "cancelled with billing history").

#### 3.7.3 Cancelar e liberar lançamentos (all of the Pre-bill's Invoices → Pre-bill *Cancelada*)

As SISJURI's cancel (`FAT_PK_ATUALZ_DADOS.PD_CANCELAFATURA`, CAD02:573-924). One transaction (levels 1, 2, 2a, 3 all, 7, 8 of `PR` §3.8.8), then the item release after commit (§3.4.1):

| What | SISJURI | Platform |
|---|---|---|
| Time Entries | back to `SITUACAO = 'N'`, `FATURA` cleared (CAD02:665-671) | *Unbilled*, off the Pre-bill (`IPrebillItems.ReleaseBilledAsync`, a new item-status generation, §3.4.1; history row kind `billing`, action `invoice-canceled`) |
| Expenses, flat-fee services | same (CAD02:700-706, 735-741) | with their Spec; the same contract |
| Fixed-fee Instalments | back to `'N'` (CAD02:770-776) | *Pending* (`PE` §6.1), and `billed_prebill_id` cleared in the same transaction (the Pre-load's guard, §3.4.4, then lets a re-run write the legacy's status again; the column references `prebill`, so it never points at a Pre-bill that doesn't exist) |
| Success fees, additional invoices | reset (CAD02:778-797) | with their Spec |
| Item percentages per Payor | restored (`PDATUALIZA_LANC_FATURA`, CAD02:799; ATU:7189-7480) | nothing to do: the platform never splits an item's percentage across invoices |
| Carried Balance, per-invoice cap | `FAT_SALDOLIMITE` back to `'N'` or flagged cancelled (CAD02:826-842) | reversing Carry/Draw rows (`M3` §3.5 "Cancelling the Pre-bill reverses its ledger rows"); guard `carried-balance-used` above |
| Overall cap | consumption recomputed live from non-cancelled invoices (`M3` §3.4, OBJ:2893) | `Release` row for this Pre-bill's consumption (remaining goes up) |
| Excess periods of Misto / Valor mínimo | rolled back `add_months(-PERCOBFIXO)` (CAD02:887-897) | `billing_period` rows of the Pre-bill → *Open* |
| Advances (*adiantamento*) | set to `'I'` (CAD02:901-905) | M7 |
| Draft Invoices | cancelled by trigger (`FAT_TBEU_FATURA_CANCEL_MINUTA`, ATU:13493-13507) | already *Faturada*; stay so, linked to the cancelled Invoice |
| Write-offs, deferred entries | — | stay (`PR` §7 O7) |
| Closing | `CAD_PD_INSEREFECHAMENTO('FATURAMENTO_CAN')` (CAD02:854) | M7's period close; no effect here |

The Pre-bill → *Cancelada* (`PE` §3.2) with the reason and "faturas N, M canceladas". The next batch bills the released items in a new Pre-bill (`PB` §3.4).

#### 3.7.4 What is never offered

- Deleting or renumbering an Invoice or a Draft Invoice.
- Editing an issued amount (the Pre-bill review is the only place amounts change).
- Cancelling one Payor's Invoice alone with its items (an item is billed by the whole Pre-bill; §7 O5).

### 3.8 The document

#### 3.8.1 What is printed

| Document | When | Template part | Notes |
|---|---|---|---|
| Invoice PDF | every Invoice | invoice | header, addressee, Matters (or one heading, `BA` §5) with **this Payor's share per Matter** (`issuance_amount`), totals, discounts in `BA` §3 order, rates, payment method and bank account, texts; the reserved "Retenções" block (M6); when the Pre-bill has a time detail, a reference to it ("Detalhamento de horas completo da pré-fatura N, a 100%: M lançamentos, volumes 1–k, anexo") |
| Time detail (*Detalhamento de horas*) | **rendered once per Pre-bill** (per Issuance), when the template has time detail and the Pre-bill has time lines; **attached to every Payor's Invoice** (the same file, not a copy, not a per-Payor render) | time detail | **The full time detail of the Pre-bill at 100%**, for every Payor (*Decided 2026-12-03, §7 O6 (a)*): every line, per Matter (real Matter when "as one Matter" with "show each entry's matter"), day, Professional (billed-as) or Category per the template, Narrative, worked and billed hours (`Durations`, ADR-0044 §3), rate, value; Matter subtotals. **Its title and the header of every page state, in the invoice language, that it is the complete time detail of the Pre-bill and not the Payor's share** (pt-BR "Detalhamento de horas completo da pré-fatura N (100%) — não corresponde à parcela deste pagador"; en "Complete time detail of prebill N (100%) — not this payor's share"; es "Detalle completo de horas de la prefactura N (100%) — no corresponde a la parte de este pagador"), and its cover page lists the Payors and their shares, so a Payor can reconcile it with its Invoice. **Split in volumes of ≤ 20,000 lines** (§4). With one Payor at 100% the wording is the same, minus "not this payor's share". When a Pre-bill's Payors have different invoice languages, it is rendered once per language among them (usually one), each attached to the Invoices in that language |
| Cover letter | when the template has it | cover letter | in the cover-letter language (`BA` §1 `coverLetterLanguage`) |
| Draft Invoice PDF | every Draft Invoice | same parts | the word **MINUTA** across each page and "Minuta nº N – sujeita à aprovação" in the header |

SISJURI's equivalents are Crystal Reports `FaturamentoTimeSheet`, `FaturamentoFixo`, `FaturamentoAdicional`, `FaturamentoCartaCobranca[Rateio]`, `FaturamentoRecibo` (`BF/Reports/`; choice in `pdGeraRelatorioFaturamento`, UF:1880-1901). LegalDesk 12's Telerik reports are `Faturamento TimeSheet.trdp`, `Faturamento Fixo.trdp`, `Faturamento Carta de Cobrança.trdp` (`LD/Analise Gerencial/Oracle/Relatórios/Faturamento/`; registered in `SIS_RELATORIO`, I04:18832-18855). The built-in templates reproduce their content.

#### 3.8.2 Templates

- An **Invoice Template** (`invoice_template`): code, name in three languages (ADR-0056 localized names), parts (invoice, time detail, cover letter), and per part and language a `.trdp` file in `IFileStore` (`tenants/{slug}/invoice-templates/{id}/{version}/{part}.{lang}.trdp`), versioned: a new upload is a new version; issued documents record the version they used.
- **Built-in templates** ship with the platform (`src/Modules/Billing/Documents/Templates/*.trdp`, three languages each): *Horas detalhadas* (SISJURI `FaturamentoTimeSheet`), *Honorário fixo* (`FaturamentoFixo`), *Resumida* (no time detail). A Tenant can copy and replace them.
- **Choice:** the Pre-bill Batch's override (`PB` §3.3 "Invoice template"), else the Payor's override, else the arrangement's `invoiceTemplate` (`BA` §1, "Arrives with Invoices": it arrives now), else the Tenant default (Tenant Setting `billing.defaultInvoiceTemplate`). Language: the Payor's effective invoice language. SISJURI chooses per Caso (`RCR.FATPASTA.TIPO_RELAT` / `RCR.PASTA.COD_REL`) and the cover letter per Client (`COD_RELCARTACOB`), by appending the code to the report file name (`fnRetornaTipoRelat`, UF:2609-2680; `fnSelecionaRelatorio`, REL:204-230); it has no per-language file. LegalDesk 12 uses one fixed report name and ignores the Client's "Tipo de relatório" (`BackOfficeFaturaViewsController.cs:35`; `PCOHelper.cs:206-223`). Per-language templates are the improvement.
- **Data, never SQL.** A template binds only to the **Invoice Print Model**, a documented, versioned object model (`Billing.Contracts`, `InvoicePrintModel` v1: document, addressee, Matters, discount lines, rates, totals, time detail rows streamed as an `IEnumerable`) passed as a Telerik `ObjectDataSource`. LegalDesk 12's `.trdp` files run their own SQL (`CAD_IDIOMA IC ON IC.ID_IDIOMA = CLP.ID_IDIOMACARTA`, inside the report); that is not allowed here: SQL in a Tenant file would bypass tenancy and ADR-0003 (`docs/legacy/configurable-conditions.md:39`). The upload validates that the report declares no SQL data source (`templates-sql-not-allowed`).
- **Licence and runtime:** Telerik Reporting (ADR-0005) renders in `Host.Worker` on Linux (SkiaSharp engine); its licence key is a secret (AWS Secrets Manager / `.env.local`), never in Git.

#### 3.8.3 Rendering and storage

- **Job** `invoice-document` (worker, `JobLimits(PerTenant: 2)`, priority above Exports), one per document, queued by the Issuance commit, by *Gerar documento de novo* and by *Reemitir*.
- **Output:** PDF/A-2b (archive), stored at `tenants/{slug}/invoices/{yyyy}/{invoiceId}/v{n}/{part}[-{volume}].pdf` through `IFileStore` (ADR-0012), with `invoice_document` rows (owner: Invoice or Draft Invoice, part, volume, language, version, template and template version, size, SHA-256, state `queued` / `ready` / `failed`, error, generated at).
- **Download:** a signed link (ADR-0048), straight to disk; never through `fetch` + Blob. The Invoice page shows each part and volume.
- **Regenerate** (*Gerar documento de novo*, `invoices.issue`): a new version from the same Issuance and addressee, for a template fix. Earlier versions stay; the page shows the latest and "versões anteriores". The version **sent** to the Client is marked on its send event. Amounts can't change, because the Print Model is built from the Issuance.
- **Failure:** retried twice; then the document is `failed` with the reason, the Invoice shows *PDF não gerado* with *Tentar de novo*, and the issuer is notified. An Invoice exists without its PDF; sending waits for it.
- **Retention:** issued documents are never deleted (the Tenant's offboarding export takes them).

#### 3.8.4 Preview before issue

*Prévia do documento* on the issue dialog renders the first Payor's invoice part (no time detail) from a dry run of steps 3-5 in memory, watermarked "PRÉVIA". It answers in the request when the Pre-bill has ≤ 500 Matters (≤ 3 s), else as a job. It replaces SISJURI's proof copy (*conferência*, type 5, ATU:18225).

#### 3.8.5 Later

Tenant Admins designing templates in the Telerik web report designer (ADR-0005), with a sandboxed Print Model sample. Until then, Legal Desk services upload a Tenant's `.trdp` (`invoice-templates.manage`).

### 3.9 Sending to the Client

*Enviar ao cliente* (Draft Invoice or Invoice, single or bulk ≤ 500, `invoices.send`): an e-mail through `Platform/Notifications` (MailKit; Mailpit locally) to the document's Invoice Contacts (primary in *To*, the others in *Cc*, `addressee` frozen at issue), in the invoice language, with the PDF parts attached when their total is ≤ 10 MB, else a signed link valid 30 days (ADR-0048). Subject and body come from a per-Tenant message template in three languages (Tenant Setting `billing.invoiceEmail`, with placeholders for number, Client, Matter, due date, total). Each send is an event (to, cc, document versions, message id, who, when); failures are shown and retried by *Enviar de novo*. LegalDesk 12 does the same with documents picked from its GED (`BackOfficeFaturaViewsController.cs:116-156`). The arrangement's `sendByEmail` per-Payor override (`BA` §1.2) decides whether "enviar após gerar o PDF" is ticked by default.

### 3.10 E-billing (LEDES) hand-off

An Invoice of an arrangement whose effective E-billing Profile is enabled (`BA` §6, ADR-0045 §7) offers *Exportar LEDES* (and the Invoices list a bulk export): the file is built by `EB` Part B ("Building the lines (from an issued Invoice)") from the **Issuance** (amounts, discount lines, rates) and the Pre-bill's lines with **this Payor's share of each line** (`PayorLineShares`, §3.2, one forward pass per Matter, so a 1,000,000-line file streams in ≈ 20 MB), with the Payor's PO number and the invoice number including the series prefix. It runs as an Export (ADR-0048, worker, signed link), with the pre-export checks of `EB`, and **`total-mismatch` checks, before the file is completed, that the Payor's line totals per Matter equal its Issuance amount `g(p, m)` and that their sum equals the Invoice total**; a mismatch aborts the file (it can only mean a defect: the shares are built to add up) and raises an alert, never a file that disagrees with the Invoice. A Draft Invoice can export a LEDES **preview** marked as such in INVOICE_DESCRIPTION ("MINUTA"), for vendors that review drafts; *Default*. SISJURI computes per-line e-billing values on every issue (`EBILL_PD_VALORES_FATURA`, ATU:8970; `_MINUTA`, ATU:8794; called at ATU:19215-19216, 20101) but neither legacy system writes a LEDES file (`docs/legacy/ebilling-research.md:9`).

### 3.11 NFS-e hand-off (M6)

- **Event:** the Issuance commit writes an outbox message `InvoicesIssued { issuanceId, invoiceIds }` (Platform Messaging). M6's NFS-e module consumes it and decides, per Invoice, whether an NFS-e is due (SISJURI: office flag `EMITENFE` and Client `CLICNFDESPESA`, `fnEmiteNotaFiscalEletronicaFatura`, UF:1571-1611).
- **Read contract:** `IInvoiceDirectory` (`Billing.Contracts`): an Invoice's issuer (billing office), Payor (Person, tax ID, address as frozen), service code and ISS setting from the snapshot (`BA` §1), amounts per Matter and Item Kind from the Issuance, currency and rates, issue date. NFS-e never reads Billing tables (ADR-0007).
- **Guard:** `IInvoiceCancelGuard` (registered by NFS-e and Receivables; §3.7).
- **What M5 does not do:** queue, number or transmit any NFS-e. SISJURI emits NFS-e from a separate screen over the invoices with `NFEMITIDA = 'N'` (`RCR.VW_FILAIMPRESSAO_NF`; `BF/Frames/NFEmissaoNewFA.pas:205-226`); M6 decides whether that stays a separate step or follows the Invoice automatically.

### 3.12 Contracts with other modules

| Contract (`*.Contracts`) | Owner | Used by | Purpose |
|---|---|---|---|
| `IPrebillItems.MarkBilledAsync`, `UnmarkBilledAsync`, `ReleaseBilledAsync` (new) | Time & Expense | Billing (worker) | §3.4.1: each call carries the Pre-bill's item-status generation and target; stale generations are skipped; batches of 5,000 |
| `IPrebillLineSources` (new) | Billing | Time & Expense | pages a Pre-bill's line sources `(prebill_id, id)` keyset 5,000 |
| `IInvoiceDirectory` (new) | Billing | NFS-e, Receivables, Dashboard | read an Invoice (§3.11) |
| `IInvoiceCancelGuard` (new) | NFS-e, Receivables | Billing | refuse a cancel with a code |
| message `InvoicesIssued`, `InvoicesCanceled` (new) | Billing | NFS-e, Receivables | outbox, at-least-once; consumers idempotent |
| message `PrebillItemStatus { prebillId, generation, target }` / `PrebillItemStatusDone` (new) | Billing / Time & Expense | Time & Expense / Billing | §3.4.1 |

### 3.13 Permissions

New keys in `Permissions` (`Identity.Contracts`), labels in three languages, named once (ADR-0036 §4). Edit implies view ("view follows edit", `access-by-permission.md` §3.5). Amounts need `billing.view-amounts` as everywhere.

| Permission | pt-BR | en | es | Lets a User |
|---|---|---|---|---|
| `invoices.view` | Ver faturas e minutas | View invoices and draft invoices | Ver facturas y borradores | menus Minutas and Faturas, pages, downloads, LEDES export |
| `draft-invoices.issue` | Emitir minutas | Issue draft invoices | Emitir borradores | issue Draft Invoices |
| `draft-invoices.approve` | Registrar aprovação de minutas | Record draft approvals | Registrar aprobaciones de borradores | record and undo approval |
| `draft-invoices.cancel` | Cancelar minutas | Cancel draft invoices | Anular borradores | cancel Drafts and recall the Pre-bill |
| `invoices.issue` | Emitir faturas | Issue invoices | Emitir facturas | issue Invoices; regenerate documents |
| `invoices.send` | Enviar faturas e minutas ao cliente | Send invoices to clients | Enviar facturas al cliente | e-mail Drafts and Invoices |
| `invoices.reissue` | Reemitir faturas | Reissue invoices | Reemitir facturas | §3.7.1 |
| `invoices.cancel` | Cancelar faturas | Cancel invoices | Anular facturas | §3.7.2, §3.7.3 |
| `invoice-series.manage` | Gerenciar séries de faturas | Manage invoice number series | Administrar series de facturas | §3.3 |
| `invoice-templates.manage` | Gerenciar modelos de fatura | Manage invoice templates | Administrar modelos de factura | §3.8.2 |

**Built-in grants** (*Decided 2026-12-03, §7 O4*: as proposed, except that the **Faturista also cancels Invoices**); one migration `InvoicePermissions`, both providers, history by `system`; the Administrador has everything:

| Profile | view | draft issue, approve | draft cancel | issue, send | reissue | cancel | series, templates |
|---|---|---|---|---|---|---|---|
| Faturista | yes | yes | yes | yes | yes | **yes** | no |
| Administrador de faturamento | yes | yes | yes | yes | yes | yes | yes |
| Administrador financeiro | yes | no | no | no | no | no | no |
| Sócio revisor | yes (own arrangements only, below) | no | no | no | no | no | no |
| Others | no | | | | | | |

A Sócio revisor sees the Drafts and Invoices of Pre-bills where they were a Section Reviewer or the billing attorney (the same visibility rule as `PR` §3.2; as a Section Reviewer only while their Active Profile grants `prebills.review-own` or `prebills.review-edit`, owner decision 2026-12-04, `PR` §7 O11), so a partner can follow the Client's approval. LegalDesk 12 has no grants for these actions (its fatura controller is read-only, `BackOfficeFaturaViewsController.cs:67`; its pré-fatura grants are `ALTERAR, EMITIR, CANCELAR, WO`, `BKO/03-permissoes.md:70-80`). The Readiness Scan lists SISJURI users' access to the billing menus per profile for the Tenant Admin (ADR-0036; not mapped automatically).

### 3.14 API

All under `invoices.view` (or the visibility rule above); amounts need `billing.view-amounts`; writes carry `Idempotency-Key`; problems 422 `{ path, code, message }`, 403, 409 `stale` / `invalid-state` / `recalculating` / guard codes.

| Method and path | Notes |
|---|---|
| `POST /api/prebills/{id}/issue` | `{ document: draft\|invoice, updateRate, dueDates?: {payorPosition: date}, sendAfterPdf, version }` → 202 `{ jobId }` (always a job; a small Pre-bill finishes in < 2 s and the screen waits for it) |
| `POST /api/prebills/issue` | bulk: `{ document, prebillIds (≤ 500) \| filter + expectedCount, updateRate, sendAfterPdf }` → 202 |
| `POST /api/prebills/{id}/issue/preview` | the dialog's numbers: per Payor gross, discounts, net (and in Payor currency), due date, series, rate before → after; and `documentPreview` (§3.8.4) |
| `GET /api/draft-invoices?state&clientId&arrangementId&officeId&billingAttorneyId&from&to&overdue&q&sort&after&pageSize` | keyset (issue date desc, id), 25–100; tabs counts on the first page |
| `GET /api/draft-invoices/{id}` | header, addressee, amounts per Matter (paged 50), discount lines, rates, documents, events (paged) |
| `POST /api/draft-invoices/{id}/{approve\|undo-approval\|send}`, `POST /api/draft-invoices/{bulk-action}` | ≤ 500 |
| `POST /api/prebills/{id}/draft-invoices/cancel` | cancel the Drafts and recall the Pre-bill, `{ instruction, version }` |
| `POST /api/draft-invoices/issue-invoices` | from approved Drafts: `{ draftIds \| prebillIds, updateRate }` → 202 |
| `GET /api/invoices?state&clientId&arrangementId&officeId&seriesId&billingAttorneyId&currency&from&to&numberFrom&numberTo&q&sort&after&pageSize` | keyset on (sort key, id); sort by issue date, number, due date, net |
| `GET /api/invoices/{id}` | as the Draft, plus `replaces` / `replacedBy`, hand-off states (LEDES exports, later NFS-e and receivable) |
| `GET /api/invoices/{id}/matters?after` · `/lines?matterId&after&pageSize` | the Payor's Matters (Issuance, paged 50); the lines with this Payor's share computed on read (keyset ≤ 200) |
| `POST /api/invoices/{id}/{send\|reissue\|regenerate-document}` | reissue: `{ reason, texts?, dueDate?, version }` |
| `POST /api/prebills/{id}/invoices/{cancel-and-correct\|cancel-and-release}` | `{ reason, instruction?, version }` |
| `GET /api/invoices/{id}/documents/{documentId}/download` | 302 to a signed link |
| `POST /api/invoices/{id}/ledes` | an Export (ADR-0048) |
| `GET/POST/PUT /api/invoice-series[/{id}]`, `POST /api/invoice-series/{id}/reserved` | §3.3 |
| `GET/POST/PUT /api/invoice-templates[/{id}]`, `POST /api/invoice-templates/{id}/files` | §3.8.2; upload ≤ 20 MB per `.trdp` |
| `GET /api/invoice-jobs/{jobId}` | progress, per-Pre-bill outcomes, numbers |

Exports (ADR-0048): new sources `invoices` and `draft-invoices` (every list field) and `invoice-matters` (Payor × Matter amounts).

**List fields** (`ListFields`, CSV export and the web advanced filter, as CLAUDE.md asks): Invoices: number, series, office, Client, arrangement, Payor, billing attorney, issue date, due date, currency, gross, discounts, net, net in Payor currency, state, replaces, sent (yes/no), document state, Pre-bill number. Draft Invoices: the same plus approval deadline, overdue, approved at. Not listed: `addressee` (structured), the document file keys.

### 3.15 Screens (`docs/ux/reference-patterns.md`; Feature Guide and Guided Tour per page)

Menu Faturamento: *Pré-faturas*, **Minutas** (`/draft-invoices`), **Faturas** (`/invoices`); Administração: **Séries de faturas**, **Modelos de fatura**.

- **Pre-bill page** (`/prebills/:id`): when *Encaminhada*, the primary action *Emitir minuta* or *Emitir fatura* opens the **issue dialog** (§3.4); when *Emitindo*, a progress badge and the issue's live result; when *Minuta emitida* / *Faturada*, a card "Documentos" listing each Payor's Draft or Invoice (number, state, net, PDF), linking to their pages. Disabled actions say why ("Aguardando aprovação de 1 de 2 minutas", "Seu perfil não permite emitir faturas").
- **Pre-bills list:** new tab **Encaminhadas** (both forwarded states, with counts) with bulk *Emitir*; tabs *Minuta emitida* and *Faturadas*.
- **Minutas list** (`/draft-invoices`): status tabs with counts *Aguardando aprovação · Aprovadas · Faturadas · Canceladas · Todas*; chips Cliente, Regra, Escritório, Sócio responsável, período, *Prazo vencido*; columns number, Client, Payor, arrangement, issue date, approval deadline (warning badge when past), net (with `billing.view-amounts`), state, sent; row *Ações*: *Abrir*, *Baixar PDF*, *Enviar ao cliente*, *Registrar aprovação*, *Emitir fatura*, *Cancelar minuta e ajustar pré-fatura*; bulk send, approve and issue; *Exportar*.
- **Draft Invoice page** (`/draft-invoices/:id`): header (number, state, Client, Payor, Pre-bill link, deadline), banner *Prazo vencido*, cards (totals, rates, addressee and contacts), tabs *Casos* (paged amounts), *Lançamentos* (lines, keyset, virtualized as `PR` §3.15), *Documentos* (parts, volumes, versions), *Histórico* (sends, approval, cancel).
- **Faturas list** (`/invoices`): tabs *Emitidas · Canceladas · Todas* (M7 adds receivable tabs); totals tabs per currency for the filtered set (Conta Azul money-list pattern, reference-patterns "totals tabs"); chips as above plus Série and número de–até; columns number (with prefix), Client, Payor, issue date, due date, currency, net, state, sent, PDF state; row *Ações*: *Abrir*, *Baixar PDF*, *Enviar ao cliente*, *Reemitir*, *Exportar LEDES* (when enabled), *Cancelar…*; bulk send and LEDES.
- **Invoice page** (`/invoices/:id`): as the Draft page, plus "Substitui / Substituída por" links, and the cancel dialog that offers the three ways with what each does, in user words ("Os lançamentos continuam na pré-fatura, que volta para ajuste" / "Os lançamentos voltam a ficar disponíveis para a próxima pré-fatura").
- **Séries de faturas** and **Modelos de fatura** (Administração): list pages with the standard patterns; series page shows next number, last issued, reserved ranges and history.
- **Empty states** (reference-patterns "Empty state with the primary action"), each saying what fills the list and the next step:
  - *Minutas:* "Nenhuma minuta ainda. Minutas são emitidas a partir de pré-faturas encaminhadas para minuta." with *Ver pré-faturas encaminhadas*;
  - *Faturas:* "Nenhuma fatura emitida ainda. Emita a partir de uma pré-fatura encaminhada para faturar ou de minutas aprovadas." with *Ver pré-faturas encaminhadas*; with filters on, "Nenhuma fatura com estes filtros" and *Limpar filtros*;
  - *Séries de faturas:* "Nenhuma série de numeração. Cada escritório faturador precisa de uma série antes da primeira fatura." with *Nova série*.
- **First use: numbering not confirmed.** Until the Tenant Admin confirms the numbering (§6.6), the Faturas, Minutas and Pre-bill pages show a banner: "Antes da primeira fatura, confira a numeração: a próxima fatura do escritório São Paulo será 18.345." It has *Conferir numeração* for `invoice-series.manage`; for others it says "Peça ao administrador de faturamento para confirmar a numeração". The issue actions are disabled with the same reason, never a bare 409. A new Tenant with no legacy sees "Crie a série de numeração do escritório" instead.
- **Tours** (`tour.json`, steps on `data-tour` anchors; `optional` / `only` for state-dependent ones):
  - issue dialog: the rate switch and its default, the due date, the "first number" summary;
  - Draft page: *Registrar aprovação*, the deadline badge, *Cancelar minuta e ajustar pré-fatura*;
  - Invoice page: the three cancel ways, *Reemitir*, the reference to the complete time detail, PDF versions;
  - Séries: next number, reserved ranges, *Confirmar numeração* (`only` while unconfirmed);
  - the lists: tabs, *Prazo vencido*, bulk issue.

Screens never compute an amount; every amount is the server's.

**Feature Guide** (`web/src/features/invoices/guide/` and `draft-invoices/guide/`, pt-BR, en, es; tours for every page above), sections in user words:

- what a Draft Invoice is and when the arrangement requires it; who approves it and what the deadline does;
- why each Payor gets its own document and how the cent is split;
- how invoice numbers work: per billing office, no gaps, cancelled numbers kept, continuing the old system's numbers; why the number isn't the NFS-e number (citing Lei 5.474/1968 art. 20 and the OAB Code of Ethics art. 52: a law firm issues a *fatura*, never a *duplicata*);
- the exchange rate at issue (with `PR` §3.10's guide section, moved here);
- how the due date is computed from the Payment Terms;
- Reemitir vs Cancelar e corrigir vs Cancelar e liberar: what happens to the hours, instalments and caps;
- why amounts on an issued invoice never change, and how to regenerate its PDF;
- why every Payor's invoice comes with the complete time detail of the Pre-bill at 100% (not its own share), and how to reconcile it with the Payor's share per Matter printed on the invoice;
- why a cancel can wait a few minutes ("lançamentos sendo atualizados").

A Rule Note in the Help Reference (`web/src/help/reference/`, `rulesAsOf` 2026-12-03, sources) for "Fatura de advogado: sem duplicata, sem protesto" (art. 52), approved by the Domain Expert. Help Assistant golden cases for each section (`tests/help-assistant/golden/`).

### 3.16 Audit

- `invoice_event` per Draft Invoice and Invoice: issued (Issuance, numbers, rates kept or updated), sent (to, versions), approved, approval undone, document generated (version), canceled (way, reason), reissued (old → new), LEDES exported.
- `prebill_event`: issuing, issued, issue failed (reason), drafts canceled (instruction), invoices canceled (way).
- Series history: every change of next number, ceiling, reserved range.
- Time Entry history kind `billing`: `billed`, `unbilled-invoice-canceled`, `released-invoice-canceled` (one row per entry, written by the batch).
- Cap Ledger rows `Consume`, `Unconsume`, `Release` (§3.4, §3.7).

## 4. Volumes and performance

**Expected volumes per Tenant** (assumptions until the Readiness Scan counts `RCR.FATURA` per office and year, `RCR.FATURAMINUTA`, `RCR.FATPASTA`, `SSJR.TIME_SHEET_FATURA` per invoice, and the BLOB tables' sizes; largest firm = the planning case of `PE` §4: 20,000 Pre-bills a month):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `invoice` (platform-issued) | 1,300 a month (1.3 Payors per Pre-bill) | 26,000 a month | 1,600,000 |
| `invoice` (migrated history) | 50,000 | 3,000,000 (15 years of a large firm) | 3,000,000 (fixed) |
| `draft_invoice` | 200 a month | 8,000 a month | 500,000 + migrated (≤ 1,000,000) |
| `issuance` | = Pre-bills issued | 20,000 a month | 1,300,000 |
| `issuance_amount` | ≈ 2 per Invoice (Payors × Matters × kinds) | 60,000 a month; **250,000 for one target Pre-bill** (500 × 500) | 4,000,000 + targets + migrated (≈ 6,000,000 from `FATPASTA`) |
| `issuance_discount` | ≤ 2 per Matter and Payor | | 5,000,000 |
| `invoice_document` | 1–3 per Invoice per version | 80,000 a month | 5,000,000 |
| PDFs in `IFileStore` | 100 KB per Invoice | 3 GB a month; one target Pre-bill: time detail 50 volumes × ≈ 2 MB = **100 MB once**, plus 500 invoice parts × ≈ 300 KB = 150 MB | 150 GB + migrated BLOBs (§7 O3) |
| `invoice_event` | ≈ 4 per document | | 15,000,000 |
| `invoice_series` | 1–3 per office | ≤ 200 | ≤ 200 |
| `issue_request` / `issue_request_unit` (plan step 3a) | 1 per issue act / 1 per Pre-bill issued | 1,000 a month / 20,000 a month | 60,000 / 1,300,000 (kept as the issue's audit; a cleanup may later drop units older than 2 years) |
| Lines read by an issued document | 30 | **1,000,000** (target Pre-bill, `PR` §4) | — |

**Queries and indexes** (both migrations; all new):

- *Issue unit:* the header, sections (≤ 500), arrangement-level lines and discount lines by `prebill_id` (existing indexes); the snapshot; Issuance writes as multi-row inserts of 500. **No line is read** (§3.2). Statements: ≈ 10 + 1 per 500 Issuance rows (target: ≈ 510 inserts, in ≤ 13 transactions of 20,000 rows).
- *Commit:* ≤ 25 statements whatever the size: locks (header, ≤ 500 sections in one `FOR UPDATE` ordered by position, Cap Ledger row, totals, ≤ 3 series rows), the documents' numbers in one `UPDATE … CASE` per 500, instalments and periods by `prebill_id` (indexed `fixed_fee_instalment (prebill_id)`, `billing_period (prebill_id)`, new), the Cap Ledger row, the outbox row.
- *Issue requests (plan step 3a):* the unit rows by `(request_id, seq)` (primary key order), ≤ 500 per request, read whole by `GET /api/invoice-jobs/{id}` (≤ 50 KB); the Pre-bill's last request by `issue_request_unit (prebill_id)`.
- *Query budgets (plan step 3a, `tests/budgets.json`):* `GET /api/draft-invoices` 5 (visibility, the grouped count of the first page, the page, its Clients and arrangements), `POST /api/prebills/{id}/forward` 13 (the header and every section locked, the totals, the save and its event, the issue panel read back), `POST /api/prebills/{id}/issue` 7 (the request and its units saved, the job queued, the request read back), `POST /api/draft-invoices/{id}/approve` 12 (13 on Oracle) and `POST /api/prebills/{id}/draft-invoices/cancel` 14 (16 on Oracle); each constant in the number of Payors and Matters.
- *Forward, Recolher, Retornar à revisão (plan step 3a):* the header by key and every section's lock as the other state changes (≤ 500 rows); no line read.
- *Mark billed* (Time & Expense): keyset over `prebill_line (prebill_id, id)` (new, or the existing `(prebill_id, matter_position, kind, day, id)` when the plan prefers it), 5,000 ids per transaction: `UPDATE time_entry SET billing_status = 'Billed', invoice_ref = ? , version = version + 1 WHERE id IN (…)` in chunks of 1,000 (Oracle IN limit). 1,000,000 entries = 200 transactions.
- *Lists:* `invoice (state, issue_date desc, id)`, `(client_id, issue_date, id)`, `(arrangement_id, issue_date, id)`, `(office_id, issue_date, id)`, `(billing_attorney_id, issue_date, id)`, `(series_id, number)` unique, `(prebill_id)`, `(due_date, id)`, `(legacy_key)` unique where not null; `draft_invoice (state, approval_due, id)` for *Prazo vencido* and the same others. Counts per state: one grouped count over `(state, …)` with the filter, first page only. Text search `q` on number and Client name through the Client index (`ILegalDirectory` search, ≤ 200 Client ids, then IN).
- *Invoice page:* header by key; Matters `issuance_amount (issuance_id, payor_position, matter_position)` keyset 50; lines `prebill_line (prebill_id, matter_position, kind, day, id)` keyset ≤ 200 with the Payor share computed per page.
- *Document jobs:* the invoice part reads the Issuance only (≤ 500 Matters); the time detail streams the Pre-bill's lines by the same keyset in pages of 2,000, one volume (≤ 20,000 lines) per render, passed to Telerik as an `IEnumerable` read once; there is no per-Payor line detail (§3.8.1, O6), so a Pre-bill's lines are read for printing **once**, whatever its number of Payors.
- *Numbering:* the series row by primary key; reserved ranges by `(series_id, from)` (≤ 100 rows).
- **Whole-set scans:** none in a request. The Pre-load (§6) and the Parity Run (§6.5) stream whole legacy tables once, ordered, by design.

**Pagination:** every list keyset (25–100); lines keyset ≤ 200; events keyset 50; bulk actions ≤ 500 ids or a filter with `expectedCount` (409 `counts-changed`, as `PR` §3.9). Never OFFSET.

**Memory per request and job:**

- *Issue unit:* the sections, arrangement lines and snapshot (≤ 5 MB at the target), the in-memory split of one section at a time (≤ 500 parts), insert buffers of 500 rows: **≤ 64 MB at the target, ≤ 8 MB typical**. CPU: `SplitSection` over 500 sections × 500 Payors ≈ 30 ms (`PR` §3.8.4).
- *Document jobs:* Telerik holds a report's data in memory while it paginates, so the time detail is **cut into volumes of ≤ 20,000 lines** (≈ 400 pages, ≈ 2 MB of PDF): one volume ≈ 20,000 rows × ≈ 1 KB of model ≈ 20 MB of data plus the renderer's page objects, **budget ≤ 400 MB per render, hard cap 512 MB** (measured in the performance suite before the template ships; the volume size is a constant lowered if the measure exceeds it). An invoice part (≤ 500 Matters) is far below it (≤ 100 MB).
  - **How the cap is enforced:** each render runs in a **child process** of `Host.Worker` (`Host.Worker render <job>`), started with `DOTNET_GCHeapHardLimit` = 512 MB, so a render that exceeds it fails alone with an out-of-memory error. The job records `render-memory-exceeded`, retries once with half the volume size, then marks the document `failed`. The worker's own heap and the other jobs are never at risk. The pod's memory limit (Helm) is the outer bound: 2 renders × 512 MB + the worker's 512 MB + headroom = **2 GB**. A pod limit alone was rejected, because exceeding it kills every job of the worker, not one render.
  - Two renders per worker at most (`JobLimits`).
- *API:* an Invoice page ≤ 100 KB; a lines page ≤ 200 rows (≈ 60 KB). The browser holds one page of each tab and the virtualized lines grid of `PR` §3.15 (≤ 5 pages of 100). PDFs never pass through the browser's memory (signed link).
- *E-mail:* attachments only when ≤ 10 MB total, streamed from `IFileStore`.

**Time and timeouts:**

| Operation | Typical | Target Pre-bill (1,000,000 lines, 500 Matters, 500 Payors) | Where |
|---|---|---|---|
| Issue unit (steps 1, 3-6) | < 1 s | ≤ 20 s (250,000 Issuance rows ≈ 15 s, commit ≤ 1 s) | worker |
| Rate update (step 2) | < 1 s | ≤ 6 s (`PR` §3.10) | worker |
| Commit transaction (numbers held) | ≤ 100 ms | ≤ 1 s | worker |
| Mark billed | < 1 s | ≤ 4 min (200 × ≈ 1 s) | worker, after commit |
| Invoice PDF (invoice part) | ≤ 3 s | ≤ 30 s | worker |
| Invoice parts | ≤ 3 s each | 500 × ≤ 3 s = 25 min of render time, ≈ 13 min at 2 renders in parallel | worker |
| Time detail (100%) | ≤ 3 s | **once per Pre-bill**, attached to the 500 Invoices: 50 volumes × ≤ 40 s ≈ 35 min of render time, ≈ 17 min at 2 in parallel (per-Payor detail would have been 500 × 35 min ≈ 290 render-hours and 50 GB: rejected, O6) | worker |
| Bulk issue of 1,000 typical Pre-bills | ≤ 5 min at 2 units in parallel | — | worker |
| List / page requests | p95 < 300 ms | same | request |
| Reissue, cancel-and-correct, cancel-and-release (transaction) | < 500 ms | ≤ 2 s (+ item release after commit, ≤ 4 min) | request; item release in the worker |

Lock waits: `lock_timeout` 5 s (`PR` §3.8.8). The series row is held for ≤ 1 s, so 26,000 Invoices a month on one office never queue noticeably (≈ 1 a minute in working hours).

**Per-Payor billing office (2026-12-04).** One nullable column on `billing_arrangement_payor` (read with the arrangement, ≤ 2,000,000 rows in 5 years) and one on `prebill_payor_total` (written with the row at generation; read by `prebill_id`, existing index), each with a cross-module key to `office` and no index of its own (offices are never deleted; nothing looks rows up by office). The issue reads one calendar per distinct office of the Payors (cached 30 s per Tenant, `IBusinessDays`) and locks one draft series row per such office (a handful; usually one) in office order, within the same ≤ 1 s commit; the preview reads those series in one query and their names in one reference-list call. No extra query per Payor, no line read, no new list. Query budgets unchanged (`POST /api/prebills/{id}/issue` only writes the request). Tested by `DraftInvoiceApiTests` (two Payors in two offices numbered in their own series, other counters unchanged; cancel-and-adjust stays per Payor; a third office without a series refuses the issue and no counter moves) and `BillingOfficePreloadTests` (SISJURI Payor office mapped, unmapped, then fixed and re-run).

**Issue path hardening (plan step 4a, §3.4.3).** Per unit: one more short statement (the start counted, one row by primary key), one more statement per chunk of 5,000 Issuance rows (the fence on the Issuance row by primary key; ≤ 50 at the target Pre-bill), one in the commit and one in a failure; the counts recomputed from the unit rows (two counts over ≤ 500 rows by the primary key's prefix, and one update) after each unit; on Oracle, one `FOR UPDATE WAIT 5` before each of the header, totals and Issuance locks of the job. The series' last date is read and written with the series row the take already locks. A re-date (only across midnight or behind a faster worker) writes the unit's rows once more (≤ 20 s at the target, typically < 1 s). Four columns, no index (read with their row by key); the migration fills `last_issue_date` with one `UPDATE` over the series (≤ 200 rows), each a max over that series' Drafts. Memory unchanged. No request path changes, so no query budget moves.

**Invoices from a Pre-bill (plan step 4b-1, §3.4.4).** The commit adds, whatever the size: the instalments on the Pre-bill (an index range on `fixed_fee_instalment (arrangement_id, status, …)` with a semi-join on the unique `prebill_line (prebill_id, source_id)`; a handful of rows), the periods by `billing_period (prebill_id)`, one grouped sum over `cap_ledger (prebill_id)`, one database-clock read, one `FOR UPDATE WAIT 5` on Oracle, and the Invoices instead of the Drafts: ≤ 8 more statements, still ≤ 1 s. No line is read. The issue panel reads the Invoices by `invoice (prebill_id, invoice_number)` only on a *Faturada* Pre-bill, so the forward and cancel budgets don't move. The Pre-load adds two aggregate queries per office and band on `RCR.FATURA` (≤ 200 offices). Memory unchanged. Two more unique indexes on `invoice`, `(office_id, invoice_number)` and `(issuance_id, payor_position)` (the latter replaces the plain `issuance_id` one), cost one index entry each per Invoice. Saving a series (create, or a changed last number) reads the office's other Invoice series (≤ 4 rows, `invoice_series (office_id, …)`), off any hot path. The instalment gains `billed_prebill_id` (written with its row, read with it); 4b-2 makes it a foreign key to `prebill` with its index (Oracle locks a child table without one on a parent's key change).

**Faturas list and page, Encaminhadas tab (plan step 4b-2, §3.4.5).**

- *Rows:* the `invoice` table of §4's table (1,300 typical, 26,000 largest a month; 1.6 million platform-issued plus up to 3 million migrated in 5 years).
- *List queries* (`GET /api/invoices`), each on an index: the visibility predicate (none for `invoices.view`; else `billing_attorney_id` or an `EXISTS` on `prebill_reviewer (professional_id, prebill_id)`); the counts per state, one grouped count over at most 50,001 rows of the filter (`SELECT state … FETCH FIRST 50001`, then grouped: a bounded read at 4.6 M Invoices, ≤ 50 ms on an index range), first page only; the **totals per currency**, one grouped sum on the first page only when the counts are exact (≤ 50,000 rows read, ≤ 150 ms); the page, a keyset seek on the sort's index: `(state, issue_date, id)` / `(issue_date, id)`, `(invoice_number, id)` (**new**, both migrations), `(due_date, id)`; the page's Clients (one `IClientDirectory` call), arrangements (one query) and offices (one `IReferenceLists` call); the list never reads the billing attorneys' names (the screen shows none; the export and the Invoice page do). **Budget `GET /api/invoices` = 8**, measured for a User who sees only their own Invoices with billing attorneys on the page (the access check, the User's Professional, counts, totals, page, Clients, arrangements, offices; a User who sees every Invoice skips the Professional); a next page one less without counts and totals.
- *Filters* use the list indexes of §4 (Client, arrangement, office, billing attorney, series `(series_id, invoice_number)`, due date); the others (currency, amounts, kind, Pre-bill number) narrow what an indexed filter or the tab reads. The Payor's name is not offered (no index; §3.4.5).
- *Invoice page:* the access check, the User's Professional when they don't see every Invoice, the header by key plus its Client, arrangement, office, billing attorney's name, rates (≤ 5 rows) and Matter count: **budget `GET /api/invoices/{id}` = 10**, measured as the list's, each statement by key; Casos `issuance_amount (issuance_id, payor_position, matter_position)` keyset 50 with discounts and names (4 queries); history `invoice_event (document_id, at, id)` keyset 50.
- *Export:* the export job streams the filtered set in the screen's order (ADR-0048), ≤ 4.6 million rows at 5 years, describing pages of 500 (Clients, arrangements); never in a request.
- *Encaminhadas tab:* the Pre-bill list's existing grouped count gains two states (no new query); the tab filters `state IN (forwarded-draft, forwarded-invoice)` on `prebill (state, …)`. *Bulk issue by filter:* one read of ≤ 5,001 ids and versions (the filter's indexes, ≈ 200 KB), one count of those pending in an active request (a semi-join on `issue_request_unit (prebill_id)`), then ≤ 10 requests of ≤ 500 units (multi-row inserts) and their ≤ 10 jobs in one transaction, ≤ 1 s; each job as §4's issue unit. The request answers 409 rather than issuing when the count the User saw no longer holds.
- *Memory:* a list page ≤ 100 rows (≈ 40 KB), an Invoice page ≤ 20 KB, the bulk request ≤ 5,000 ids (≈ 200 KB) in the server; the browser holds one page per tab.
- *Pre-load and series admin (follow-ups of 4b-1):* the series admin's overlap check takes the office's Invoice series rows `FOR UPDATE` (≤ 4 rows, `invoice_series (office_id, …)`) in the save's transaction, so two concurrent saves serialise; the Pre-load reads the same rows once per office to report overlaps. No hot path.
- *Tested by* `InvoiceListApiTests`: tabs and counts, totals and their cap (counts "at least" above the bound, lowered for the test), every sort's keyset without gaps or repeats across pages of 25 (60 Invoices of one issue date), filters, visibility (the billing attorney; a Section Reviewer only while their Active Profile reviews; list, page, Matters, history and export), budgets measured for that User; the *Encaminhadas* tab and bulk by filter (issued, `counts-changed`, `nothing-to-issue`, `too-many`, `already-issuing`, the split into requests with every Pre-bill in one request and each request's job, the bounds lowered through `InvoiceLimits`; a User who may issue but not see Pre-bills); `InvoiceSeriesPreloadTests` (`series-overlap`); the e2e tour of each new page.

**Load on others:** the issue's commit locks the Pre-bill (already not editable) and one to three series rows (serialising issues of the same office for ≤ 1 s each), never its arrangement row (§3.4.4), so another unit of that arrangement never waits for it. Mark-billed transactions touch only the Pre-bill's own locked entries, so no timekeeper ever waits. Document rendering is CPU-bound in the worker, never in the API; one Tenant's 50 volumes don't starve others (`JobLimits(PerTenant: 2)` and fair claiming, `notifications-and-jobs.md` §1).

**How it is tested:**

- Unit and conformance: `InvoiceSeries.Choose` and allocation with reserved ranges (`tests/conformance/invoice-series.json`); `PaymentTerms.DueDate` (`tests/conformance/due-dates.json`, cases from every branch of `FAT_FN_DATAVENC`, both suites); Issuance materialisation = `SplitSection` on read, to the cent (property test over `PR` §4's random act sequences, then issue).
- Integration on PostgreSQL and Oracle (CI): issue (draft, invoice, from drafts, with and without rate update), concurrent issues of one office never produce a gap or duplicate (two workers, 200 Invoices, assert numbers = a contiguous range), crash between steps (no number kept), reissue, both cancels with every reversal of §3.7.3, guards, permissions and the amount gate, keyset lists without gaps or repeats.
- Query budgets (`tests/budgets.json`, `[QueryBudget]`): `GET /api/invoices`, `GET /api/draft-invoices`, `GET /api/invoices/{id}`, `/matters`, `/lines`, `POST /api/prebills/{id}/issue` (the request), reissue and both cancels.
- Performance suite (weekly): the target Pre-bill issued (budgets above, statements counted), mark billed of 1,000,000 entries, one 20,000-line time-detail volume (time and peak memory in the child process), the LEDES stream of a 1,000,000-line Payor file (≤ 32 MB), bulk issue of 1,000 typical Pre-bills.
- e2e: issue dialog, draft approval and invoice from draft, send (Mailpit), reissue, cancel-and-correct, the tours.

## 5. Acceptance Examples

All data synthetic. Amounts in BRL unless said; `PrebillMath` rounding (`PE` §3.6). Office SP is office 1; its series: standard next 18.345, reserved range 18.400–18.499; foreign-currency next 900.121; draft next 731.

1. **Draft required, two Payors.** Arrangement A (`draftRequired`, 5 days), Payors Empresa Fictícia 60% and Fictícia Holding 40%. Pre-bill P1: fees 10.000,00, discount 10% → net 9.000,00, *Encaminhada para minuta*. *Emitir minuta* on 2027-01-05 → Draft Invoices **731** (5.400,00) and **732** (3.600,00), *Aguardando aprovação*, deadline 5 **business days** later by `IBusinessDays` of office SP: 2027-01-06, 07, 08, 11, 12 → **2027-01-12** (Tuesday; the weekend is skipped); P1 *Minuta emitida*. *Registrar aprovação* on both → *Aprovada*. *Emitir fatura* (rate kept by default) → Invoices **18.345** (5.400,00) and **18.346** (3.600,00), same Issuance; Drafts *Faturada*; P1 *Faturada*; series next 18.347.
2. **Approval missing.** As 1, only 731 approved, `billing.draftApprovalRequired` on: *Emitir fatura* refused, "Aguardando aprovação de 1 de 2 minutas" (`drafts-not-approved`).
3. **Payor cent.** Pre-bill net 1.000,01, Payors 50/50: each `Money.Round(500,005)` = 500,01, Σ 1.000,02, remainder −0,01 to the largest share, tied, so to the first Payor (`PE` §3.6 `Allocation.Spread`) → Invoices **500,00** and **500,01**; Σ = 1.000,01.
4. **Rate updated at issue.** Arrangement in BRL, Rate Table in USD, "Data do câmbio" = issue date. Pre-bill P2 fees USD 10.000,00 at the frozen rate 5,0000 (of 2026-11-30) → 50.000,00; discount 10% → 45.000,00. Issued straight to Invoice on 2027-01-05 with *Atualizar câmbio* on; PTAX of 2027-01-04 = 5,2000 → fees 52.000,00, discount 5.200,00, net **46.800,00**; Payors 60/40 → **28.080,00** / **18.720,00**; `issuance_exchange_rate` USD→BRL 5,2000 of 2027-01-04. The Invoices are in BRL, the Functional Currency, so they take the **standard** series (18.347, 18.348), not the foreign-currency one.
5. **Rate kept from an approved Draft.** As 4 but via Drafts issued on 2026-12-01 at 5,0000 (net 45.000,00, approved). Invoice issued on 2027-01-05 with the default (off): net **45.000,00**, the Drafts' Issuance reused. Turning it on shows "Os valores serão diferentes da minuta aprovada: 45.000,00 → 46.800,00" and asks again.
6. **Foreign-currency series.** Arrangement in USD at office SP with `foreign-currency` series: its Invoice takes **900.121**, and the standard series doesn't move.
7. **Reserved range.** The standard series' next is 18.399. A bulk issue of three Pre-bills with one Payor each takes **18.399, 18.500, 18.501**.
8. **No gap on failure.** Two Invoices of one Pre-bill; the commit fails after taking 18.502–18.503 (simulated): it rolls back; the next issue takes 18.502.
9. **Reemitir.** Invoice 18.345 (5.400,00, Payor Empresa Fictícia) had the old address. The Payor's billing address is updated on the arrangement; *Reemitir* on 2027-01-08 → 18.345 *Cancelada* "substituída pela fatura 18.504"; Invoice **18.504**, 5.400,00, new address, "Substitui a fatura 18.345"; P1 stays *Faturada*; 18.346 untouched; no entry changes.
10. **Cancelar e corrigir.** P1's Invoices 18.346 and 18.504 are cancelled (reason "horas indevidas"); P1 → *Em ajuste*; entries back to "on a Pre-bill". The reviewer writes off 2 hours worth 1.000,00 (`PR` §3.6) → gross 9.000,00, discount 900,00, net **8.100,00**; forwarded and issued again → Invoices **18.505** (4.860,00, "Substitui a fatura 18.504") and **18.506** (3.240,00, "Substitui a fatura 18.346").
11. **Cancelar e liberar, with a cap.** Arrangement C, overall cap 100.000,00, opening 0. Pre-bill P3 reserved 30.000,00 (remaining 70.000,00); issued → `Consume` 30.000,00 (remaining 70.000,00). *Cancelar e liberar lançamentos* → `Release` 30.000,00 (remaining **100.000,00**), entries *Unbilled*, P3 *Cancelada*; numbers kept.
12. **Carried balance guard.** Arrangement D (per-invoice cap 10.000,00): Invoice of P4 carried 2.000,00; P5 drew 2.000,00 and is *Faturada*. Cancelling P4's Invoice is refused, `carried-balance-used`, naming P5.
13. **Recall after the draft.** Draft 733 sent; the Client asks to remove 3 hours from a Matter. *Cancelar minuta e ajustar pré-fatura* with instruction → Drafts 733 (and its sibling) *Cancelada*; the Pre-bill *Em ajuste*, banner with the instruction; after review and forward, the new Drafts are **735, 736** (734 was taken meanwhile by another Pre-bill).
14. **Due date by Payment Terms.** Terms: 10 days after issue, then day 15 or 30. Issue 2027-01-05 → reference 2027-01-15 → day 15 → due **2027-01-15** (Friday, business day). Issue 2027-01-21 → reference 2027-01-31; day 30 (2027-01-30) is before it, so the smallest day of the next month, 15 → **2027-02-15** (Monday; next-business-day check keeps it).
15. **Default due date.** No terms; `billing.defaultDueDays.national` = 30. Issue 2027-01-05 → 2027-02-04 (Thursday) → **2027-02-04**.
16. **Zero Invoice.** Arrangement whose overall cap is exhausted, with `billing.billWhenCapExhausted` on (the pilot's `EMIPREFATLIMTOTALEXCEDIDO = S`, `M3` §3.4): net 0,00 → Invoice **18.507** issued at 0,00 so the entries are billed (§7 O7); a negative net is refused `net-not-positive`.
17. **Document.** Invoice 18.345 in en (Payor override): template *Horas detalhadas* v3. P1 has 40 lines and two Payors: parts invoice (this Payor's 60% share per Matter, 5.400,00) + the time detail with all 40 lines at 100% (9.000,00 net of the Pre-bill), titled "Complete time detail of prebill P1 (100%) — not this payor's share", the same file attached to 18.346; `invoice_document` v1 ready; *Gerar documento de novo* after template v4 → v2; the send event on 2027-01-06 names v1.
18. **Target Pre-bill.** 1,000,000 lines, 500 Matters, 500 Payors: issue unit ≤ 20 s; 500 Invoices with consecutive numbers; 250,000 `issuance_amount` rows; entries marked billed ≤ 4 min; one time detail of 50 volumes (1,000,000 lines at 100%) rendered once and attached to the 500 Invoices, each Invoice printing its share per Matter and the reference to the complete time detail.
19. **LEDES.** Invoice 18.347 of an e-billing arrangement (1998B), Payor PO "PO-55": INVOICE_NUMBER "18347" (no prefix), INVOICE_TOTAL = the Payor's Issuance total 28.080,00; `total-mismatch` absent.
20. **Pre-load continuity.** Legacy office 1: `RCR.FATURA` max national 18.344, reserved 18.400–18.499 in `FAT_EXCESSAO_NUMFAT`, `DIFNUMFATINTER = S`, `NUMINIFATINTER` 900.000, max foreign 900.120; `FATURAMINUTA` max (`CONFERENCIA = 'N'`) 730. Pre-load → series standard next **18.345**, foreign-currency next **900.121**, draft next **731**, reserved range copied (as this section's setup).
21. **Parity.** Legacy invoice 18.200 (office 1, pre-bill 7001): `VALOR_FAT_H` 1.575,00, `DESCONTO` 157,50, `DATA_VENC` 2026-10-15; ours from the replay: 1.575,00, 157,50, due date from the migrated terms 2026-10-15 → `equal`.

## 6. Pre-load

### 6.1 Sources and the tables taken over

The invoice history comes from **SISJURI** where it is the back-office, and from **LegalDesk 12's `FAT_FATURA` mirror** where it is not (Protheus tenants; LegalDesk 12 copies Protheus `NXA` there, `Instalação LegalDesk 12 - Sync com Protheus (Carga Inicial).sql:3239-3247`), chosen as the other Billing steps choose (`LD_BACKOFFICE`, `BA` §8). Where SISJURI is the source, LegalDesk 12's `FAT_FATURA` rows are its own copies (SYNC:5802-5825, 31681) and are archived only.

**Archived with every column** (ADR-0029/0030; `BillingArrangementsPreload.ArchivedTables`, `src/Modules/Billing/Preload/BillingArrangementsPreload.cs:101-118`, already holds `RCR.FATURA`, `RCR.FATPASTA`, `RCR.TOTADV`, `RCR.FATURAMINUTA`, `SSJR.TIME_SHEET_FATURA`, `SSJR.CONDVENCIMENTOS_FATURA`, `SSJR.CONDVENCIMENTOS_MINUTA`, `RCR.CONDICOESCASOSFATURA`, `SSJR.CONDICOESCASOSMINUTA`, `SSJR.FAT_CAMBIOFATURA`, `SSJR.FAT_CAMBIOMINUTA`, `SSJR.CONDICAOEXITO_MINUTA`/`_FATURA`), this Spec's step adds:

- SISJURI: `SSJR.DESPESA_FATURA`, `SSJR.LANCTABELADO_FATURA`, `SSJR.FATURAADICIONAL_MINUTA`, `SSJR.FAT_TOTADV_MINUTA` (ATU:20020), `SSJR.FAT_MINUTA_CASOAGRUPAMENTO` (ATU:20063), `RCR.FATURA_SUBSTITUIDA`, `SSJR.FAT_EXCESSAO_NUMFAT`, `SSJR.CAD_CLI_DIASVENC`, `SSJR.CAD_CAS_DIASVENC`, and the document tables `RCR.IMAGEM_REL`, `IMAGEM_CARTA`, `IMAGEM_RECIBOFAT`, `IMAGEM_CONF`, `IMAGEM_RELMINUTA`, `IMAGEM_CARTAMINUTA`, `IMAGEM_CONFMINUTA` (REL:140-168; `BF/Forms/OperacaoMinutaF.pas:739`) **without their BLOB column**, whose content goes to `IFileStore` instead (§6.4; §7 O3);
- LegalDesk 12: `FAT_FATURA`, `FAT_FATURA_CASO`, `FAT_FATURA_IMPOSTOS`, `FAT_FATURA_PROF`, `FAT_RATEIOFATURA_PROF`, `FAT_RATEIOFATURA_CASO`, `FAT_TIMESHEET_PAGADOR`, `FAT_DESPESA_PAGADOR`, `FAT_TABELADO_PAGADOR` (LDS1:7530-7684, 8793-8911, 9201-9405).
- Not here: `RCR.NOTAFISCAL` (M6), `FIN_CONTASRECEBER`, `CONTR_*_RECEBIMENTO`, `FAT_ADIANTAMENTO` (M7), the print-queue working tables `RCR.FILA_IMPRESSAO*`, `SSJR.FAT_CAMBIOFATURA_TMP` (per-user working rows, not records; `PE` §6.3 makes the same call for pre-bill working tables).

The base DDL of SISJURI's invoice tables is not in the repositories (only views, functions and triggers in ATU/OBJ); the step reads their columns from the dictionary (`ALL_TAB_COLUMNS`), as the archive does, and the Readiness Scan's structure print (`make legacy-structure`, dictionary only) lists them for the mapping below.

### 6.2 Mapping (SISJURI)

Step `billing.invoices` (order after `billing.arrangements` and `time-entries`; registered in `PreloadSteps`), legacy key by natural key, so it can run again (ADR-0017):

| Legacy | Platform | Notes |
|---|---|---|
| `RCR.FATURA` (key `ORGNCODIG`, `NUMERO`) | `invoice`, legacy key `rcr.fatura:<orgncodig>/<numero>`; `origin = legacy` | Office by `ORGNCODIG`; Client `COD_CLIENTE`; Payor Person by `COD_ENDERECO` (the Person the Clients and Matters step mapped); currency; `DATA_EMI`, `DATA_VENC`; amounts `VALOR_FAT_H`, `VALOR_FAT_D`, `DESCONTO`; state: `A` → *Emitida*, `C` → *Cancelada* with `DATA_CANC`/`USUARIOCANC`; `P` (*Pago*) and `V` (*Parcialmente pago*) → *Emitida*: valid issued invoices, their payment status kept on the row (`legacy_payment_status` `paid` / `partially-paid`) for Receivables (M7) to take over; **no Data Issue** (*Decided 2026-12-03, §7 D4*); pre-bill link `NUMPREFAT` kept as text (legacy pre-bills are not migrated, ADR-0055 §6) |
| `RCR.FATPASTA` | `issuance_amount` of the invoice's legacy Issuance (one per legacy invoice group: the invoices sharing `NUMPREFAT`, or one per invoice when empty) | Per Matter (by Client and Caso code, as `BA` §8 finds Matters): `VALOR_H` gross, `DESCONTO` + `DESCONTO2` discounts. A Caso with no Matter: Data Issue `invoice-matter-unknown`, row kept with the codes |
| `SSJR.FAT_CAMBIOFATURA` | `issuance_exchange_rate` | `COD_CONV` → pair through `RCR.TABCONV` (`M3B` §6.1) |
| `RCR.FATURA_SUBSTITUIDA` | `invoice.replaces` | |
| `RCR.FATURAMINUTA` (key `ORGNCODIG`, `NUMERO`, `CONFERENCIA`) with `CONFERENCIA = 'N'` | `draft_invoice`, key `rcr.faturaminuta:<orgncodig>/<numero>`; `P` → Aguardando aprovação (only possible as a Problem, below), `A` → Aprovada (same), `F` → Faturada with `FATURA` link, `C` → Cancelada | Proof copies (`'S'`) are archived only. Open ones (`P`, `A`) stay the Cutover Problem `open-legacy-draft-invoice` (`PE` §6.3) |
| `SSJR.TIME_SHEET_FATURA` (`VALIDA = 'S'`, `SITUACAO = 'F'`) | Time Entries' invoice reference (Time & Expense, `invoice_ref` = the invoice's id), billing status *Billed* already set by `TimeEntriesPreload` | Entries billed by several invoices (per-Payor percentages) point to the first by number; all links are kept in the archive. An entry whose invoice is cancelled has `SITUACAO = 'N'` in SISJURI and migrates Unbilled (CAD02:665-671) |
| `SSJR.CONDVENCIMENTOS_FATURA` | instalment → invoice link (`PE` §6.1 already keeps the keys "for milestone 5": now resolved to ids) | |
| `SSJR.FAT_EXCESSAO_NUMFAT` | `invoice_series_reserved` | |
| `SSJR.CAD_CLI_DIASVENC`, `CAD_CAS_DIASVENC`; preferences `SUGVENCNAC`, `SUGVENCINTER` | Client default and arrangement Payment Terms (a Caso's rows go to its own arrangement; a group whose Casos differ: Data Issue `payment-terms-member-differs`, the lead Caso's terms win); Tenant Settings `billing.defaultDueDays.*` | Per-Client preferences (`CAD_FN_PREFERENCIA(…, client)`) become the Client's own days, national and foreign-currency (§7, owner decisions of 2026-12-03) |
| preferences `APROVACAOMINUTA`, `DIFNUMFAT*`, `NUMINIFAT*`, `MOEDAOFICIAL` | `billing.draftApprovalRequired`; series kinds and first numbers; Functional Currency check | |

Legacy invoices are **read-only history**: their pages show amounts per Matter, dates, numbers, replacements and the migrated PDF; they have no lines (the entries link to them), no actions but download and LEDES export of the amounts (`EB` from a legacy Invoice: one line per migrated entry of the invoice, with the legacy value; `total-mismatch` when the entries don't add up, reported, never forced).

**Mapping (LegalDesk 12 mirror, Protheus tenants):** `FAT_FATURA` (`TIPO = 'F'`) → `invoice` with key `ldesk.fat_fatura:<id_fatura>`, number `NUMERO`, office `ID_ESCRITORIO`, `SITUACAO` P/PR/R → *Emitida*, C → *Cancelada* (`DefaultBackOfficeFaturaView.cs:101-106`), amounts `VALOR_HONORARIOS`, `VALOR_DESCONTO`, `VALOR_DESPESAS`, `COTACAO`; `FAT_FATURA_CASO` → `issuance_amount`; `TIPO` `MF`/`MP` → `draft_invoice`; entries through `FAT_TIMESHEET_PAGADOR.ID_FATURA`. Numbering continuity takes `MAX(NUMERO)` per office from this mirror (Protheus keeps numbering until the Cutover).

### 6.3 Numbering at the Pre-load and at the Cutover

Per office: series `standard` next = `MAX(NUMERO) + 1` over the national band (as ATU:10592-10790 computes it, excluding reserved ranges); one series per band whose preference is `S`, next = max in band + 1 (or its `NUMINIFAT*` when empty); `draft` next = `MAX(FATURAMINUTA.NUMERO WHERE CONFERENCIA = 'N') + 1`. The step **never lowers** a next number (a re-run after platform Invoices exist keeps the higher of the two), and reports per series: legacy max, next, reserved ranges. A legacy number above a band's ceiling, or a number inside a reserved range, is a Data Issue (`legacy-number-in-reserved-range`), never a refusal. With `DIFNUMFATINTER` and `DIFNUMFATDESP` both on, the highest band stops at `NUMINIFATDESP + NUMINIFATINTER − 1`, below SISJURI's band of foreign-currency expense-only invoices (ATU:10729-10738; `foreign-expenses-band-not-mapped`); a start left at 0 (SISJURI's `NVL` default) is a band not used and sets no ceiling. A `FAT_EXCESSAO_NUMFAT` row that is not a range (first below 1, or after the last) is reported (`reserved-range-invalid`) and not loaded; one overlapping another range of the series is loaded and reported (`reserved-range-overlap`). A re-run keeps a ceiling a Tenant Admin changed (`invoice_series.last_number_set_by_user`). Each Invoice series' last issue date is the latest `RCR.FATURA.DATA_EMI` of its band, never a day after the Pre-load's; rows dated later are reported per office (`legacy-invoice-future-dated`) and kept (§3.4.4). "The Pre-load's day" is the migration host's day in Brasília, while the issue compares days in the Tenant's time zone: the same for the pilot (Brasília); a Tenant in another time zone would differ by at most a day at its edges (a follow-up when such a Tenant is pre-loaded). A run that raises an existing series' last issue date writes a series history line (`preloaded`, "last issue date … → …") and counts the series as updated.

### 6.4 Documents (BLOBs)

*Decided 2026-12-03 (§7 O3 (a)), sized first by the Readiness Scan:* each `IMAGEM` BLOB of the invoice and minuta tables is streamed (one row at a time, `OracleDataReader` with `InitialLOBFetchSize = 0` and a stream read, never the whole LOB in memory) through `IFileStore.OpenWriteAsync`, the multipart upload of 8 MB parts (ADR-0048 §5), so memory stays at one part whatever the size, to `tenants/{slug}/invoices/legacy/{orgncodig}/{numero}/{part}.pdf`, recorded as `invoice_document` version 0 (`origin = legacy`, SHA-256). Resumable by legacy key; skips documents already stored with the same hash. **Size limit per file: 200 MB** (Tenant-overridable in the run's settings); a larger LOB is not copied: its archive row keeps the metadata and length, and a Data Issue `legacy-document-too-large` names the invoice, for the firm to export it by hand before the Cutover. An upload that fails mid-way is aborted (no partial file) and retried on the next run. The Readiness Scan reports count and total size per table first (`DBMS_LOB.GETLENGTH` sums, no content read).

### 6.5 Invoice-total Parity Run (extends `PE` §7.1, ADR-0055 §7)

The Pre-bill Parity Run already replays SISJURI's invoices of the last 12 closed months and compares Matter and Payor fees and discounts to the cent (`PE` §7.1; `PrebillParityPreload.cs`). M5 adds, per invoiced unit:

| Compared | Legacy | Ours | Outcome when different |
|---|---|---|---|
| Payor invoice net (`VALOR_FAT_H − DESCONTO`) and gross | `RCR.FATURA` | the replay's Issuance per Payor | `differs` (already); Divergences as `PE` §7.1 |
| Number of invoices and Payor shares | rows per unit | Payors of the migrated arrangement | `payor-count-differs` |
| Rate | `FAT_CAMBIOFATURA` | the replay's rate for the invoice date | `rate-differs` (explained when the legacy rate was typed, `EmissaoFaturaFilaImpCambioFA.pas:39-45`) |
| Due date | `DATA_VENC` | `PaymentTerms.DueDate(DATA_EMI, migrated terms)` | `due-date-differs` (explained when `DATA_VENC` was typed: differs from `FAT_FN_DATAVENC`'s result over the legacy terms, computed in the run) |
| Series and number | `NUMERO` in its band | `InvoiceSeries.Choose` for the invoice's currency and kinds | `series-differs` |
| Taxes | `IRRF`, `PIS`, `COFINS`, `CSLL`, `ISS` | — | not compared until the tax Spec (M6) |

**Pre-load reconciliation** (every run, all years, not only 12 months): per office × year-month × currency × state, count and Σ of `VALOR_FAT_H`, `DESCONTO`, `VALOR_FAT_D` in `RCR.FATURA` against the migrated `invoice` rows; and Σ `FATPASTA` against Σ `issuance_amount`. Every bucket must be equal; any difference is a Problem `invoice-history-mismatch` (blocks the Cutover). One grouped query per side.

**Volumes:** history up to 3,000,000 invoices and ≈ 6,000,000 `FATPASTA` rows: read as one stream each, ordered by (`ORGNCODIG`, `NUMERO`), pages of 2,000, written in multi-row inserts of 500, one transaction per page: ≈ 1,500 pages, **≤ 30 min**, ≤ 32 MB. Time Entry links: `TIME_SHEET_FATURA` streamed ordered by `COD_TIMESHEET`, matched to migrated entries by legacy key in pages of 2,000 (the `TimeEntriesPreload` index on legacy key): up to 15,000,000 rows, ≤ 60 min. BLOBs: bounded by network; resumable; reported progress.

### 6.6 Cutover

The final delta (ADR-0017) re-runs `billing.invoices`: new legacy invoices, cancellations and replacements since the Pre-load arrive; the series' next numbers move up to legacy max + 1. The Cutover checklist shows, per series, "última fatura do sistema anterior: 18.344 · próxima: 18.345", for the Tenant Admin to confirm before the first platform issue (*Confirmar numeração*, `invoice-series.manage`); issue is refused with `numbering-not-confirmed` until then.

The checklist also asserts that **each office's Invoice series ranges are disjoint** (`[first, last]`, no last = up to the maximum; §3.3, D3): an overlap (a band from the final delta against a series a Tenant Admin added, or two series created at the same instant, which the admin save's lock can't see, §3.4.5) is a Cutover Problem naming the office and the two kinds, and *Confirmar numeração* stays disabled until the lower series is given a last number below the other's first in *Séries de faturas*. The Pre-load reports the same pairs as the warning `series-overlap` and the series list flags them (*Faixa sobreposta*). Built with step 12.

## 7. Open questions

Each cites what was checked and why it is not enough. **All answered on 2026-12-03** (the answers follow each question; the sections above apply them); kept as history.

**Product owner:**

- **O1. What "cancel an Invoice" does to its Pre-bill.** Checked: SISJURI releases every item and never restores the pré-fatura (CAD02:665-797; no code sets `PRE_FATURA.SITUACAO` back from 6, UF:3770-3773) and corrects by cancel + reissue linked in `FATURA_SUBSTITUIDA` (ATU:19191-19195); LegalDesk 12's "Cancelar fatura" asks which state the pré-fatura should go back to (*Pendente de revisão, Revisão concluída, Em análise do faturamento, Cancelada*) but saves nothing (`BOV/Fatura/CancelarFaturaModal.vue:64-94`; `Index.vue:110-114`). The legacy doesn't say which is right for the platform, because neither had a Pre-bill whose review edits survive. Options: **(a)** three actions, *Reemitir* (one Invoice, same amounts), *Cancelar e corrigir* (Pre-bill back to *Em ajuste*, items stay), *Cancelar e liberar* (SISJURI's); (b) SISJURI only (cancel releases; reissue = cancel + new Pre-bill), simpler but loses the review and the link; (c) (a) without *Cancelar e liberar*. **Recommendation (a):** it is LegalDesk 12's intent (choose where the pré-fatura goes) done fully, and it keeps SISJURI's way for the cases that need it.
  - **Answered 2026-12-03 (a):** the three actions *Reemitir*, *Cancelar e corrigir* (Pre-bill → *Em ajuste*, review kept), *Cancelar e liberar*.
- **O2. Recall after the Draft Invoice is issued** (`PR` §7 O9). Checked: SISJURI cancelling a minuta sends the pré-fatura to 2 "Reemitir minuta" when other valid minutas exist, else 0 cancelled (`OperacaoMinutaDetalheFA.pas:95-120`), and its trigger releases the minuta's items (`cad_tbu_minuta_cancel`, ATU:13472-13491); LegalDesk 12 refuses to recall or cancel a pré-fatura with a minuta (`BKO/10-estados-e-regras.md:44-45, 81`). Options: **(a)** cancel all the Pre-bill's Drafts and put it *Em ajuste*, items linked, review kept; (b) back to *Encaminhada para minuta* (SISJURI's "reemitir"), no edit possible; (c) cancel the Pre-bill too. **Recommendation (a)**: a Client asking for a change is the common reason, and (a) lets the reviewer make it; (b) is (a) followed by *Encaminhar* with no edit.
  - **Answered 2026-12-03 (a):** *Cancelar minuta e ajustar pré-fatura* cancels the Drafts and puts the Pre-bill *Em ajuste*, review kept.
- **O3. Migrate the legacy invoice PDFs?** Checked: SISJURI keeps each document as a BLOB per invoice (`RCR.IMAGEM_REL` and six others, REL:140-168); LegalDesk 12 keeps them in its GED (`ImportarControleOrcamentario.cs:157-224`). Their size is unknown until the Readiness Scan. Options: **(a)** stream them to `IFileStore` and show them on the migrated Invoice (§6.4); (b) archive only (the archive row without the BLOB, so they are lost to users); (c) (a) for the last *N* years. **Recommendation (a)**, with the size reported first; reprinting an old invoice is a daily request and the legacy can't be kept running after the Cutover (ADR-0001).
  - **Answered 2026-12-03 (a):** migrate them, sized first by the Readiness Scan (§6.4).
- **O4. Built-in grants** of §3.13, notably Faturista with reissue but not cancel, and the Sócio revisor seeing the Drafts of their Pre-bills.
  - **Answered 2026-12-03:** as proposed, with one change: **the Faturista also has `invoices.cancel`**. The Administrador de faturamento has everything; the Sócio revisor sees their own (§3.13).
- **O5. Issue all Payors together** (default) **or one Payor at a time.** Checked: SISJURI's queue selects invoice rows per Payor and can bill a minuta only when `PERCENTUAL = 100` (`EmissaoFaturaSelecaoFA.pas:360-365`), so in practice per pré-fatura; the Cap Ledger, periods and the leftover cent are per Pre-bill (`M3`, ADR-0055). **Recommendation: together**; a single Payor's correction is *Reemitir*.
  - **Answered 2026-12-03:** together.
- **O6. Time detail when a Pre-bill has many Payors.** Checked: SISJURI prints each Payor's invoice with its own report and its items at the Payor's percentage (`SSJR.TIME_SHEET_FATURA.PERCENTUAL`, ATU:12600-12617; `pdGeraRelatorioFaturamento`, UF:1880-1901); LegalDesk 12's report reads the pré-fatura's lines (`Faturamento TimeSheet.trdp`, parameter `PreFatura`, I04:20223-20235). Neither was built for 1,000,000 lines × 500 Payors: per-Payor detail would be 500 renders of 50 volumes each (≈ 290 render-hours, 50 GB). Options: (a) the full lines at 100% on every Payor's Invoice; (b) each Payor's own share of every line; (c) **a shared annex per Pre-bill with all lines at 100% (worked and billed), each Invoice with its share per Matter and a reference to the annex, and per-Payor line detail with its shares only when that Payor's lines are ≤ N** (Tenant Setting `billing.payorLineDetailMax`, default 2,000). **Recommendation (c)** (§3.8.1): a typical one- or two-Payor Pre-bill prints exactly as (b), and the target Pre-bill renders the detail once (≈ 17 min, 100 MB).
  - **Answered 2026-12-03 (a):** every Payor's Invoice carries the **full time detail at 100%**, rendered **once per Pre-bill** and attached to every Payor's Invoice, and the report says clearly, in its title and page header in the invoice language, that it is the complete time detail of the Pre-bill, not the Payor's share. No per-Payor line detail and no `billing.payorLineDetailMax` (§3.8.1, §4).
- **O7. Zero-amount Invoices.** Checked: SISJURI refuses a minuta whose net is not positive (`TBI_MINUTA_VALIDA_VALORES`, ATU:11189-11280), but at the pilot `EMIPREFATLIMTOTALEXCEDIDO = S` bills Casos whose cap is exhausted, at 0,00, so their entries are billed (`M3` §3.4; owner decision in M3, `billing.billWhenCapExhausted`); a Misto period with no excess also gives a zero Pre-bill (`M3` §7 question 2). Options: **(a)** issue and number zero Invoices like any other (the Client sees the hours the cap covered, and the numbering shows every billing act); (b) a Tenant Setting `billing.numberZeroInvoices` (default on) which, off, closes a zero Pre-bill as *Faturada* with an unnumbered "Demonstrativo" document instead. **Recommendation (a)**, as at the pilot; (b) only if a firm asks.
  - **Answered 2026-12-03 (a):** zero Invoices are numbered and issued like any other.

**Domain Expert** (researched; each says what the code doesn't settle):

- **D1. Issue and cancel dates.** Is the Invoice dated the day it is issued, or may it be dated the last day of an open closing month (SISJURI `FAT_FN_DATAEMICANCFATURA(office, 'E'/'C', …)`, ATU:17804-17806, CAD02:856-866; its body is not in the repository; the reference-environment reading in `M3B` §3.4 says: today when `UTILFECHAMENTOFAT = 'N'`, else the last day of the oldest open closing month when earlier, unless the office already issued later)? The date drives the rate (`PR` §3.10), the due date and, in M6, the NFS-e competence. Options: (a) always today (default); (b) SISJURI's rule as a Tenant Setting; (c) the issuer picks any date in an open month. Blocks plan step 3's date only.
  - **Answered 2026-12-03 (a):** always today, for both the issue and the cancel date.
- **D2. Approval deadline lapse.** When the Client doesn't answer within the deadline, is the Draft approved tacitly (some engagement letters say so) or does it just wait? Checked: LegalDesk 12 stores `PRAZO_APROVACAO_MINUTA` and does nothing with it (`DefaultBackOfficeRegraFaturamentoView.cs:786-824`; placeholders only, `PreFaturaProcessarMinutaTab.vue:22-61`); SISJURI has no deadline. Default: wait, with a warning and a notification; option: a per-arrangement "aprovação tácita" flag. Blocks nothing (the flag can come later).
  - **Answered 2026-12-03:** the default. The Draft waits; *Prazo vencido* badge and chip, and a notification to the billing attorney; no tacit-approval flag for now.
- **D3. Numbering rules the Tenants follow.** We found no statute for a law-firm *fatura*'s number (Lei 5.474/1968 arts. 19-20 concern *duplicatas*, which art. 52 of the OAB Code of Ethics forbids for fees). Does any firm need numbering per CNPJ (company) rather than per billing office, or a yearly restart ("2027/0001")? SISJURI is per office, never restarting (ATU:10539-10841). Default: per office, continuous. Blocks plan step 2 only if the answer is "per company".
  - **Answered 2026-12-03:** continuous per billing office; no per-CNPJ series, no yearly restart.
- **D4. `RCR.FATURA.SITUACAO` P and V.** SISJURI writes `'A'` on issue (ATU:17350, where a type-4 minuta gets `'P'`) and `'C'` on cancel; `P` and `V` appear in filters (`BF/Forms/OperacaoFaturaF.pas:282-284`; ATU:458) and in the Parity Run's scope (`PE` §7) with no meaning found in the code. What are they, and are they valid invoices? Blocks the Pre-load mapping of those rows (until then: *Emitida* with a Data Issue).
  - **Answered 2026-12-03:** `P` = *Pago*, `V` = *Parcialmente pago*: valid issued invoices with a payment status. Pre-load as *Emitida* with the payment status kept for Receivables (M7); no Data Issue (§6.2).

**Open since 2026-12-05** (owner and Domain Expert):

- **Q1. An Invoice whose issue crosses midnight into a new month.** The unit was dated on the last day of a month at its start and commits (or resumes) on the first day of the next, or its series already numbered that day. (a) Re-date it into the new month, as Drafts are; (b) refuse it `issue-date-changed`, no number kept, and the User issues again. Checked: SISJURI has no re-date, but it does **not** date an invoice with `sysdate`: `pdGeraFatura` takes `vldDataEmi := ssjr.fat_fn_dataemicancfatura(orgncodig, 'E', 'F')` (ATU:17803-17806), right after registering the month in its closing table (`cad_pd_inserefechamento('FATURAMENTO_EMI', 'yyyy-mm')`, ATU:17801; `SSJR.CAD_FECHAMENTO`), and its cancel checks that the same function's date is not before `DATA_EMI`, so the date can differ from today. The function's **body is not in the source tree** (only in the database's definitions); its definition is needed from the owner (no data) before Q1 is answered and before the history Pre-load (step 9), since it may also explain legacy dates after the day they were issued (`legacy-invoice-future-dated`). The month matters for the firm's monthly closing and, later, for the NFS-e competence (M6). Built: **(b), provisional** (§3.4.3 item ii, `IssueDateRule`), behaviour unchanged until answered.

**Owner decisions of 2026-12-03 on the step-2 defaults** (PRs #274 and #278; each had been built with a default and listed for confirmation):

- **Payment Terms D5 = A, two sets of Client days.** As SISJURI's old rule (ATU:10437-10441): an Invoice without Payment Terms is due the Client's own national days (`SUGVENCNAC`) in the Functional Currency and its foreign-currency days (`SUGVENCINTER`) in any other currency, else the Tenant's; both are pre-loaded (§3.5).
- **Payment Terms D2 = A, "last of the month" never before the reference date.** The last listed weekday of the reference month, or of the next month when it is already past (fixes SISJURI's defect, ATU:10083-10149).
- **Payment Terms D3 = C, a Tenant Setting.** `billing.dueDateNextBusinessDay` (default on): a due date found by a month day or weekday that falls on a weekend or a Firm Holiday of the billing office (`IBusinessDays`) moves to the next business day; off keeps SISJURI's behaviour.
- **Payment Terms D7 = A, the lead Caso wins.** Casos of one group with different terms: the group's lead (mother) Caso's terms, not the first by code; the Client's when the lead Caso has none.
- **Numbering D3 = A, as SISJURI.** An Invoice with fees, expenses included, is numbered in the office's fees series (DIFNUMFATHON band, ATU:10625-10640, 10668-10681); only expense-only Invoices take the expenses series (§3.3).

## 8. Delivery plan (PR-sized)

Each step ships both migrations where it touches the schema, its Feature Guide sections and tours, its query budgets and its list fields.

1. **This Spec and the glossary entries** *(internal)*.
2. **Invoice Numbering Series and Payment Terms** *(feature)*: `invoice_series`, reserved ranges, `InvoiceSeries.Choose` and allocation with conformance; Administração › Séries de faturas; Payment Terms on Client defaults, arrangement and Payor override (list fields), `PaymentTerms.DueDate` with conformance; Tenant Settings `billing.defaultDueDays.*`, `billing.draftApprovalRequired`; their Pre-load (§6.2 last rows, §6.3). Examples 6, 7, 14, 15, 20.
3. **Issuance and Draft Invoices** *(feature)*: `issuance*` tables, the issue job (steps 1-6) for Drafts, Pre-bill states *Emitindo* / *Minuta emitida*, the rate at issue (`PR` step 15 folds in here), approve / undo, *Cancelar minuta e ajustar pré-fatura* (O2), Minutas list and page, permissions `invoices.view`, `draft-invoices.*`. Examples 1 (draft half), 2, 3, 4, 13.
   *Clarified 2026-12-03 (plan step 3 split, §3.4.2):* step 3 needs Pre-bills *Encaminhada para minuta*, and nothing reaches that state yet (`PR` plan step 14, forward and recall, is not built; batches that skip review, `PB` §3.3, are not built either). It also bundles a whole-Pre-bill money recompute (the rate update) and an arrangement field that doesn't exist (`draftRequired` with its approval days, `BA` §1). So it ships in three PRs:
   - **3a** *(feature)*: the Pre-bill states *Encaminhada para minuta*, *Emitindo*, *Minuta emitida* and *Em ajuste*; the minimum of `PR` step 14 that issuing needs (**Encaminhar para minuta** from *Revisada* (±), **Recolher** from *Encaminhada para minuta*, **Retornar à revisão** from *Em ajuste*, Permission `prebills.forward`); the `issuance*` tables, `draft_invoice`, `invoice_event`, the issue request and the `invoice-issue` job (steps 1, 3-6) with the rates **kept** (the Pre-bill's frozen rates copied into `issuance_exchange_rate`, the old-rate warning); due dates (§3.5); approve / undo; *Cancelar minuta e ajustar pré-fatura* (O2); Minutas list, page and export; the issue dialog; permissions `invoices.view`, `draft-invoices.*`. Examples 1 (draft half), 3, 13.
   - **3b** *(feature)*: *Atualizar câmbio* at issue (`PR` §3.10 items 3-4 and 7, `PR` step 15): the recompute with caps re-reserved and the dialog's before → after. Example 4 (draft half).
   - **3c** *(feature)*: `draftRequired` and its approval days on the arrangement and Payor (`BA` §1, list fields, Pre-load of LegalDesk 12 `MINUTA_OBRIGATORIA` / `PRAZO_APROVACAO_MINUTA`), the approval deadline on new Drafts, the *Prazo vencido* badge, chip and notification (D2), and the guard that an arrangement with `draftRequired` is never forwarded *para faturar*.
   Example 2 (*Emitir fatura* refused) belongs to step 4, which issues Invoices.
   *Before step 4 reuses the 3a issue path for Invoices (from the 3a reviews, 2026-12-04):* (i) fence a resumed unit from a run that outlived its lease by stamping the Issuance with the job attempt and checking it at commit (3a refuses a mixed result with the commit re-check, §3.4.2, but doesn't stop the old run writing); (ii) issue date versus number order across midnight or a resume: the issue date is fixed at Start and the number at commit, so a unit started at 23:59 can commit after one started at 00:00 with a higher number and an earlier date; at commit, refuse (or re-date) a unit whose issue date is no longer today in the Tenant's zone (§3.3 "chronological per series"); (iii) the §5 concurrency case at scale: two workers, 200 Invoices, gapless and chronological, on both databases; (iv) the test hooks of the issuer as an injected seam instead of a static; (v) the Oracle header lock with `WAIT 5`, so a lock wait in the job is `busy` instead of a 5-minute command timeout (predates 3a); (vi) one unit's technical exception no longer fails the whole request after its retries (refuse it `failed` and run the rest).
4. **Invoices** *(feature)*: issue from Pre-bill and from approved Drafts, *Faturada*, instalments, periods, Cap Ledger `Consume`, outbox `InvoicesIssued`, the item-status generation and `MarkBilledAsync` (§3.4.1, with its property test), `PayorLineShares` and its conformance file, the `PR` §3.8.8 lock levels 2a and 9 with a concurrency test per new path, Faturas list and page (empty states, the numbering banner), `invoices.issue`. Examples 1, 3, 5, 8, 16, 18 (issue part).
   *Clarified 2026-12-05 (plan step 4 split):* step 4 bundles the issue path's hardening from the 3a reviews, a new document and its numbering, the commit's reversible effects on instalments, periods and the Cap Ledger, a cross-module item-status protocol with its consumer in Time & Expense, and new screens. So it ships in four PRs, each correct on its own:
   - **4a** *(fix)*: the six items above, as §3.4.3 (fence by job attempt, the series' last issue date with re-date forward at commit, the two-job scale test across midnight and the clock-behind test, the injected test seam, Oracle `WAIT 5` in the job, a failing unit refused `failed` while the rest run, bookkeeping by conditional updates). Both migrations (`issuance.run_attempt`, `issuance.redated_at`, `issue_request_unit.attempts`, `invoice_series.last_issue_date`). No new screen; the issue messages gain `issue-date-changed`.
   - *One live Invoice per Pre-bill and Payor (review of 4b-1):* 4b-1 guards it per Issuance (unique `(issuance_id, payor_position)`) and by the Pre-bill's states. 4d (Invoices from approved Drafts) and step 7 (reissue, cancel and issue again) must decide and enforce it across Issuances: at most one *Emitida* Invoice per (Pre-bill, Payor position), the replaced one *Cancelada*.
   - **4b** *(feature)*, *split 2026-12-05 into two PRs*: **4b-1** (backend and the Pre-bill page, §3.4.4) and **4b-2** (the Faturas list and page with their export and list fields, and the Pre-bills list's *Encaminhadas* tab with the bulk issue by filter). Scope: **Encaminhar para faturar**, the states *Encaminhada para faturar* and *Faturada*, the `invoice` table and its series (`InvoiceSeries.Choose` for Invoices), *Emitir fatura* from a Pre-bill with rates kept, in the commit the Fixed-fee Instalments and Minimum and Excess Periods → *Billed* and the Cap Ledger `Consume`, the Faturas list and page, `invoices.issue` (and its Workflow Template key moved out of `pending`), the `draft-required` guard. Time Entries stay "on the Pre-bill" and locked until 4c, which nothing a User can do tells apart (§3.4 step 7).
     *4b-2 also carries the 4b-1 review follow-ups:* the Pre-load warning `series-overlap` and the series list's *Faixa sobreposta* flag, the office's series rows locked in the series save (§3.4.5 Volumes), `fixed_fee_instalment.billed_prebill_id` → `prebill` (both migrations), and the §3.7.3 and §6.6 notes.
   - **4c** *(feature)*: the item-status generation (§3.4.1), `PrebillItemStatus` outbox messages, the Time & Expense consumer with `MarkBilledAsync`, `items-still-marking`, `InvoicesIssued`, the property test.
   - **4d** *(feature)*: *Emitir fatura* from approved Drafts (reusing their Issuance, level 2a, `draft-not-approved`), the Drafts → *Faturada*, and `PayorLineShares` with its conformance file.
5. **Documents** *(feature)*: Invoice Print Model v1, built-in templates (three languages), `invoice_template` and upload, the `invoice-document` job in a memory-capped child process, the time detail at 100% in volumes, rendered once per Pre-bill and attached to every Payor's Invoice with its "complete, not your share" title (O6), PDF/A, `IFileStore`, signed downloads, regenerate, preview; performance case of a 20,000-line volume. Example 17.
6. **Send to the Client** *(feature)*: e-mail to Invoice Contacts, `invoices.send`, Tenant message template. 
7. **Reissue and cancels** *(feature)*: §3.7.1-§3.7.3, guards and `IInvoiceCancelGuard`, Cap Ledger `Unconsume` / `Release`, `UnmarkBilledAsync` / `ReleaseBilledAsync`. Examples 9-12.
8. **LEDES from Invoices** *(feature)*: `EB` Part B wired to the Issuance; Draft preview. Example 19.
9. **Pre-load of invoice history** *(feature)*: step `billing.invoices` (§6.1-§6.2), legacy Invoice pages, Data Issues, the reconciliation Problem; `P`/`V` rows as *Emitida* with their legacy payment status (D4); the synthetic legacy schema gains the new tables in `infra/legacy-oracle/init`; `Migration.Tests` rows in `scripts/oracle-shard-timings.tsv`.
10. **Legacy documents** *(feature)*: §6.4, resumable BLOB streaming.
11. **Invoice-total Parity Run** *(feature)*: §6.5 additions and the reconciliation report on the Migration Report. Example 21.
12. **Cutover numbering confirmation** *(feature)*: §6.6.
13. **Hand-off contracts for M6/M7** *(internal)*: `IInvoiceDirectory`, `InvoicesCanceled`, guard registration tests. (Can ship with step 4 if small.)

Steps 2, 3 and 5 can run in parallel; 4 needs 2 and 3; 7 needs 4; 9-11 need 2 and 4. The `PR` §3.8.8 amendment (levels 2a and 9) ships with step 3, the first path that takes them.
