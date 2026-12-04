# Spec: Expenses (billing milestone 5b)

**Status:** Proposed 2026-12-04 for milestone **5b Expenses**, which the owner added on 2026-12-04 between M5 (Draft Invoice → Invoice) and M6 (NFS-e), at about 1.5–2 weeks (`docs/PLAN.en.md`, "Billing milestones"). Research is done (legacy code and DDL scripts only; no real data). **Every tax rule in §3.10 needs Domain Expert sign-off** before it ships, and §7 lists the questions. Wording follows `GLOSSARY.md` and `docs/terminology.md`; legacy evidence is cited as `file:line` (ADR-0014).

**References.** **SISJURI v11 is the reference** for amounts, classes, numbering, Pre-load and parity. **LegalDesk 12 is the UX reference** for recording and approving expenses (its *Despesa* and *Aprovação de Despesa* screens) and for the Pre-bill review. Its BackOffice edition has already decided how expenses join the new pré-fatura (`BKO/12-decisoes.md:90-96`), and this Spec follows those decisions except where §1 "Deviations from LegalDesk 12 BackOffice" says otherwise, each with its reason.

Abbreviations:

| Abbr. | Path |
|---|---|
| `S11` | `/mnt/e/Projetos/sisjuriv11` |
| `BF` | `S11/BCSFaturamento` |
| `BC` | `S11/BCSCadastro` |
| `ATU` | `BF/Scripts/Atualizacao/00 - Atualizacao.sql` |
| `OBJ` | `BF/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql` |
| `UF` | `BF/Units/uFaturamento.pas` |
| `UFOP` | `BF/Units/uFuncoesOperacaoPreFatura.pas` |
| `LANC` | `S11/Repositorio/Compartilhado/Frames/LancDespesaFA.pas` (and its `DMs/LancDespesaDM.dfm`) |
| `DDM` | `BF/DMs/DespesaDM.dfm` |
| `DFA` | `BF/Frames/DespesaFA.pas` |
| `LD` | `/mnt/e/Projetos/_trunk/LegalDesk` |
| `LDO1` | `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql` |
| `SYNC` | `LD/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql` |
| `BODDL` | `LD/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql` |
| `PFD` | `LD/WebAPI/Controllers/OData/PreFaturaDespesaViewsController.cs` |
| `SDC` | `LD/WebAPI/Controllers/OData/SolicitacaoDespesaViewsController.cs` |
| `ADV` | `LD/.ia/manual-advogado/index.html` (section *Despesa*, lines 130-154) |
| `RUL` | `LD/.ia/rules.md` |
| `BKO` | `LD/.ia/BackOffice` |
| `TE`, `BA`, `PE`, `PR`, `INV`, `EB`, `M3B` | `docs/specs/time-entries.md`, `billing-arrangements.md`, `prebill-emission.md`, `prebill-review.md`, `invoices.md`, `ebilling.md`, `billing-methods-m3b.md` |
| `TAX` | `docs/rules/brazilian-tax-legislation.md` |

## 1. Status and scope

ADRs followed: ADR-0045 (Item Kind *expenses*, Billing Coverage, `separateExpenses`, Billing Stopped), ADR-0047 (one emission unit per arrangement), ADR-0055 (snapshot, one money function `PrebillMath`, Parity Run), ADR-0057 (Pre-bill layers, Item Stage, lock order), ADR-0041 (valuation in Billing; Time & Expense stays rate-free), ADR-0033/0034 (Professionals; calendar days), ADR-0036 (Permissions), ADR-0044 (Tenant Settings), ADR-0056 (Localized Names for Tenant lookups), ADR-0019 (configurable entity), ADR-0028/0029/0030 (Data Issues, Legacy Archive), ADR-0016/0017 (legacy keys, Pre-load and Delta), ADR-0026 (portable data), ADR-0031 (cross-module foreign keys), ADR-0048 (keyset, worker exports), ADR-0046 (guides), ADR-0003 (no business logic in the database). **No new ADR:** expenses are an Item Kind that ADR-0045 already defines, and every Billing table built for M2–M5 already carries the kind (`PR` §3.12, `INV` §1 "Out").

**In:**

- **Expense** (*Despesa*) records in Time & Expense: a cost a Professional paid for a Client's Matter, to be billed to that Client. Record, edit, duplicate, delete; approval (*Pendente / Aprovada / Recusada*); list with filters, totals, CSV export.
- **Expense Types** (*Tipos de despesa*): a Tenant list with Localized Names, each with an **Expense Class** (*reembolsável* or *tributável*) for every Office, as SISJURI keeps it.
- **Billing:** expense lines on the **same Pre-bill and the same Invoice** as the fees by default; a separate Pre-bill (so a separate Invoice) when the arrangement has `separateExpenses`, or when the Matter's expenses are covered by another arrangement; currency conversion; gross-up and admin fee on taxable expenses; Payor split.
- **Pre-bill review** of expense lines: remove, non-billable, write-off, defer, transfer, add.
- **Issue:** the `expenses-not-supported` refusal goes (`INV` step 4, PR #298); Invoices carry fees, taxable and reimbursable expenses apart; expense-only Invoices take the `expenses-only` series where the office has one (`INV` §3.3); cancel and reissue release or keep expenses as they do Time Entries.
- **Hand-offs:** LEDES expense lines (`EB` §B), the amounts the NFS-e Spec (M6) needs, split by Expense Class.
- **Pre-load** of expense types, office classes, expenses, approval requests and expense-invoice links (every row and column of the tables taken over), and the **expense parity** of `VALOR_FAT_D` / `VALOR_FAT_D_TRIB`.
- Permissions, list fields, Feature Guide and Guided Tours.

**Out (named so later Specs keep them):**

- **Firm expenses** (*despesa de Escritório*, `TIPO = 'E'` / `DESPESA = 'E'`, charged to an Office and Practice Group, never billed), **petty-cash advances** (*Caixinha* / *Adiantamento*), **budget control** (*Prestação de contas*, projects and items), **payment requests** (*Solicitação de pagamento*), Fluig and Protheus integrations: Payables and Budget Control. Their legacy rows are copied to the Legacy Archive by this slice (§6.1) and mapped by those Specs.
- **Mileage** (*Localidade, Quilometragem, Ida / Ida e Volta*, `UTILIZA_LOCALIDADE`): later; the columns are archived, and migrated expenses keep their typed amount.
- **Client expense terms** (*Particularidade de despesa*: minimum, maximum, unit value, quantity; `RUL:3242`, `RUL:2485`): out, as LegalDesk 12 BackOffice decided (`BKO/12-decisoes.md:93`).
- **Receipt OCR** (LegalDesk 12 `import.ocr.modal.js`). Receipt attachments are step 9 of §8, after the billing path.
- **Expense corrections by index** (`RCR.TIPODESP.PERC_CORRECAO`, `SSJR.CAD_TIPODESP_HIST`): archived; question D9.
- **Taxes and withholdings** themselves: M6. This slice gives M6 the class split and states the proposed rules (§3.10), marked for sign-off.

**What the legacy does (summary; details in each section).**

- **SISJURI** has two layers. `SSJR.TS_DESPESA` holds what a Professional records, with approval *P / A / C* (`LANC:254-281, 416-471`). `RCR.DESPESA` is the billable ledger that pré-faturas, write-offs and invoices read, with `SITUACAO` *N* (not billed) / *F* (billed) / *W* (write-off) and `COBRAR` (`DDM:120-250`; `BF/Frames/DespesaFA.dfm:12-52`). With the default preference `SINCDESPESA = 'S'` the ledger is fed from Finance and cannot be created by hand in billing (`BF/DMs/DespesaDM.pas:139-152`; `DFA:104-123`). `SSJR.DESPESA_FATURA` links each expense to the invoice, minuta or write-off, per Payor percentage (`ATU:7283-7357, 8235-8238, 22250-22251`).
- **Class:** the class that bills is **only the office row**, `SSJR.CAD_TPDESC_ESCRITORIO (TIPODESP, ORGNCODIG, TIPO_COBRANCA)` with *R* (reimbursement) or *H* (billed like fees, so taxable) (`BC/DMs/VincTpDespEscritorioDM.dfm:24-62`), kept by hand per type and office (`BC/Forms/VincTpDespEscritorioF.pas`). `RCR.TIPODESP.TIPO_COBRANCA` (default *R*, `BC/DMs/TiposDespesaDM.dfm:77-80`; `BC/Frames/TiposDespesaFA.pas:89-90`) is only the form's default for new office rows: billing never reads it. The billing views **inner-join** the office row on `a.tipo = h.tipodesp AND b.orgncodig = h.orgncodig` (`ATU:1049, 1087, 1133-1134`), and `SSJR.FAT_FN_VALORD_TRIB_REEM` returns 0 when there is none (`ATU:11126-11185`, `WHEN OTHERS`). So **an expense whose type has no row for the billing office never reaches a pré-fatura**. The view splits every expense into `valor` (R) and `valord_tributaveis` (H) (`ATU:1033-1034`).
- **Same pré-fatura and invoice by default**; two pré-faturas when the Caso has `SEPARA_DESP_PRE = 'S'` (time rows tagged `AH`, expense rows `D`, `ATU:4535, 4965`; a new pré-fatura when they differ, `ATU:7973-7976, 8003, 8014`) or when its expenses are grouped under another Caso (`PASTADESPESA`, `ATU:8012-8013`). One invoice shows both, with `VALOR_FAT_H`, `VALOR_FAT_D`, `VALOR_FAT_D_TRIB` (`ATU:17344-17348, 18127-18150`). There is no separate document type: no *nota de débito*. The *recibo* is an extra print of the same invoice number (`UF:1224-1230`).
- **Taxable expenses carry gross-up and an admin fee**, percentages on the Client, overridable on the Caso (`GROSSUP_DESP_TRIB`, `TXADM_DESP_TRIB`; `ATU:4443-4444`), computed by `SSJR.FAT_FN_VALORGROSS_UP` (gross-up = base / (1 − p/100) − base; admin fee = p/100 × base; `ROUND`, or `TRUNC` when `ARREDIMP = 'T'`; `ATU:9532-9567`) and applied per Payor (`ATU:17721-17727`).
- **NFS-e:** issued when `VALOR_FAT_H + VALOR_FAT_D_TRIB > 0`; reimbursements alone trigger it only when the Client has `CLICNFDESPESA = 'S'` (`UF:1571-1611`, at 1598-1603; `BC/Frames/ClienteFA.dfm:162-173`).
- **LegalDesk 12** mirrors both layers (`APT_SOLICITACAODESPESA` ← `TS_DESPESA`, `LDO1:10764-10880`; `FIN_DESPESACLIENTE` ← `RCR.DESPESA`, `LDO1:25104-25200`; sync `SYNC:5482-5518, 6382-6426`), records and approves expenses (`ADV:134-151`; `SDC:316-500`), and reviews them on the pré-fatura (`FAT_PREFATURA_DESPESA`, `LDO1:12270-12392`; `PFD:68-510`). Its expense type has **no class column** (`LDO1:4093-4148`); its BackOffice decided the class must be required (`BKO/12-decisoes.md:93`) and that review edits no expense value (`:94`). Its new engine still refuses expenses (`BKO/10-estados-e-regras.md:70`).

**Deviations from LegalDesk 12 BackOffice** (`BKO/12-decisoes.md:93-94`), each for SISJURI parity, since SISJURI is the billing reference and the Parity Run replays it (ADR-0055 §7):

- **Review actions** (§3.7): BackOffice allows only *retirar* and *não cobrar* on expense lines (`:94`). The platform also offers write-off, defer, transfer and *Incluir despesas*, because SISJURI has them (write-off `ATU:8199-8260`; transfer `DespesaTransfereFA`; include `OperacaoPreFatIncluirLancBaseFA.pas:196-209`), LegalDesk 12's classic review has them (`PFD:68-95, 199-510`), and `PR` §3.12 already designed every action kind-neutral. Value edit stays out, as BackOffice decided (question D2).
- **Expenses grouped on another Matter** (§3.6 step 7): BackOffice puts it out (`:93`). The platform supports it, because ADR-0045 §2 models it as Billing Coverage (fees in one arrangement, expenses in another) and the Pre-load already maps SISJURI `PASTADESPESA` to coverage (`BA` §8); no extra code is needed.
- **Currency defaults** (§3.6 step 3): the same two settings BackOffice named, with BackOffice's defaults (`:93`, "padrão emissão e soma por moeda"): `billing.expenseRateDate = emission-date` and `billing.expenseSubtotalByCurrency = on` for new Tenants; a migrated Tenant takes its SISJURI preferences (`DTCONVDESP`, `SUBTOTALMOEDA`; §6.2).
- **Client expense terms** (*particularidade*) stay out, as BackOffice decided.

**In plain words.** A lawyer who pays a court fee, a courier or a trip for a Client's case records it as an expense: the date, the case, the type, the amount and what the Client will read. A reviewer approves it. At the next billing run, approved expenses go onto the same pre-bill as the case's hours, in their own tab, and onto the same invoice, unless the firm agreed with that Client to bill expenses separately or on another arrangement. Each expense type says whether it is a **reimbursement** (passed on at cost: court fees, travel) or **taxable** (billed as part of the service, so it can carry gross-up and an admin fee). That split is per office, because tax rules differ by city. The invoice shows fees, taxable expenses and reimbursements apart, so the NFS-e (next milestone) can tax the right base. Old expenses come over from SISJURI or LegalDesk 12 with their billing status, and a parity check proves the expense totals of old invoices are reproduced.

## 2. Terms

New glossary entries (proposed in this PR, `GLOSSARY.md` § Billing and § Time):

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Expense | Despesa | Expense | Gasto | A cost a Professional paid for a Client's Matter, recorded with its date, Expense Type, currency, amount and Narrative, to be billed to the Client |
| Expense Type | Tipo de despesa | Expense type | Tipo de gasto | The kind of cost an Expense records (court fees, travel, copies), from a Tenant list with Localized Names; carries the Expense Class |
| Expense Class | Classe da despesa | Tax treatment | Tratamiento fiscal | Reimbursable or Taxable, per Expense Type and Office (one row each; the type's default class only fills new rows) |
| Reimbursable Expense | Despesa reembolsável | Reimbursable expense | Gasto reembolsable | Billed at cost for the Client's account; outside the fees and, by default, outside the NFS-e (§3.10) |
| Taxable Expense | Despesa tributável | Taxable expense | Gasto gravado | Billed as part of the service: in the taxable base with the fees, may carry gross-up and an admin fee |
| Expense Approval | Aprovação de despesa | Expense approval | Aprobación de gastos | The review of a recorded Expense before it can be billed: *Pendente / Aprovada / Recusada* |

UI wording (`docs/terminology.md` §"Time, expenses and flat-fee services"): *Despesas* / *Expenses* / *Gastos*; *Lançar despesa* / *Record expense* / *Registrar gasto*; *Cobrável* / *Billable* / *Facturable*; *Situação* (*Pendente / Faturada / Write-off*) / *Billing status* (*Unbilled / Billed / Written off*) / *Estado* (*pendiente / facturado / castigado*). LegalDesk 12 shows the rejected approval state as *Cancelada*; the platform says *Recusada* / *Rejected* / *Rechazado*, as Time Approval does, because "cancelled" reads as deleted. The en label of Expense Class is "Tax treatment", because North American users do not classify expenses this way and the label must say what it decides.

## 3. Behaviour

### 3.1 Expense Types (Time & Expense)

| Field | pt-BR | en | es | Type | Required | Rules | Legacy |
|---|---|---|---|---|---|---|---|
| name | Nome | Name | Nombre | Localized Name ≤ 100 | yes | Unique per Tenant in each language, ignoring case (ADR-0056) | `RCR.TIPODESP.DESCRICAO` (50); `CAD_TIPODESPESA.DESCRICAO` (100), `CAD_IDIOMA_DESPESA` |
| code | Código | Code | Código | text ≤ 20 | no | Unique | `TIPO`; `CODIGO` |
| defaultClass | Classe padrão | Default tax treatment | Tratamiento fiscal predeterminado | reimbursable / taxable | yes | Default *reimbursable* (`TiposDespesaFA.pas:89-90`). Only fills new office rows; never read by billing, as SISJURI | `TIPO_COBRANCA` R/H |
| officeClasses | Classe por unidade | Tax treatment by office | Tratamiento fiscal por oficina | list of (Office, class) | yes, one row per active Office | The class that bills. A new type gets a row for every active Office with its default class; a new Office gets a row for every type with its default class; the Tenant Admin changes them. A row can't be removed while the Office is active (`office-class-required`) | `SSJR.CAD_TPDESC_ESCRITORIO` |
| billable | Cobrável | Billable | Facturable | yes/no | yes | Default for new expenses of this type; default yes | `COBRAR`; `COBRAVEL` |
| defaultNarrative | Descrição padrão | Default narrative | Descripción predeterminada | text ≤ 2,000, per language | no | Fills an empty Narrative when the type is picked (`LANC:640-649`) | `TEXTOPADRAO`; `DESCRICAO_PADRAO` |
| active | Ativo | Active | Activo | yes/no | yes | An inactive type can't be used, also on edit (as Activity Types, `TE`) | `STATUS`; `ATIVO`, `DATA_INATIVO` |
| ebillingCode | | | | | | Through the E-billing Mapping (`EB` §102), not a column here | |
| customFields | | | | | | `IConfigurableEntity` "ExpenseType" | |

**Class resolution** (pure function `ExpenseClasses.For(type, officeId)`, `TimeExpense.Contracts`): the Office row's class, **or none**. As in SISJURI, there is no fallback to the default class (`ATU:1133-1134`, inner join; `ATU:11126-11185`): an expense whose type has no row for the office is not billed, and the platform says so instead of dropping it silently (§3.6 step 1, Billing Issue `expense-class-missing`; question D12). Because new types and Offices get their rows at once (above), only migrated data can lack one. SISJURI resolves it with the office of the billing view (`b.orgncodig` of `SSJR.FAT_PASTAFATURAMENTO`), which is the billing office of the pré-fatura. The platform uses the **Pre-bill's billing office, the same resolved office that chooses the Invoice Numbering Series and computes the due date** (`INV` §3.3 "Which series", §3.5 "For Issuance"), so a Pre-bill whose class office differs from its series office can't happen (question D7). Archived, not mapped: `PCTCNUMEROCONTA`, `PCTCNUMEROCONTACLI` (accounting, for Accounting Export), `DIRF`, `VALOR_UNITARIO`, `UTILIZA_LOCALIDADE` (mileage), `PERC_CORRECAO`.

Screen: **Administração › Tipos de despesa** (`expense-types.manage`), a Reference List page like Activity Types: list, add, edit, deactivate; the class per Office in a side panel ("Em São Paulo esta despesa é tributável"). Each change is history.

### 3.2 The Expense (Time & Expense)

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| professional | Profissional | Timekeeper | Profesional | Professional | yes | Active (`RUL:2416`, `professional-inactive`). Who may choose whom: §3.4 |
| matter | Caso | Matter | Asunto | Matter | yes | Not with expenses blocked (`matter-expenses-blocked`, `RUL:2145`); a closed Matter accepts days up to its close date plus the tolerance, as Time Entries (`RUL:2178`; exemption `expenses.closed-matter`); not a Matter of the firm's own Client (`expense-firm-client`, `RUL:2751`) |
| expenseType | Tipo de despesa | Expense type | Tipo de gasto | Expense Type | yes | Active (`expense-type-inactive`) |
| spentOn | Data | Date | Fecha | date | yes, default today | Not in the future (`future-date`; LegalDesk 12 `SolicitacaoDespesaFutura.cs`); the calendar day, as ADR-0034 |
| currency | Moeda | Currency | Moneda | currency | yes, default the Functional Currency | Active currencies (`ADV:140`) |
| amount | Valor | Amount | Importe | money, 2 decimals | yes | > 0 (`amount-not-positive`, `ADV:151`); at most 999,999,999,999.99 |
| quantity | Quantidade | Quantity | Cantidad | decimal, 2 decimals | yes, default 1 | > 0. Informative and for LEDES units; the amount is typed, never quantity × a rate (mileage is out) |
| narrative | Descrição | Narrative | Descripción | text ≤ 4,000 | yes | What the Client reads; filled from the type's default narrative in the Matter's invoice language when empty |
| note | Observação | Internal note | Nota interna | text ≤ 2,000 | no | Never shown to the Client |
| billable | Cobrável | Billable | Facturable | yes/no | default the type's | Changed only with `expenses.set-billable`, as Time Entries (ADR-0036 §8). A reason is required when set to no and the Tenant Setting `timeExpense.expenseNonBillableReasonRequired` is on (SISJURI `OBSNCOBRARDESPESA`, `DFA:134-195`); ≤ 200 |
| reviewer | Revisor | Approver | Aprobador | Professional | no | Who approves (§3.3). Empty = anyone with `expenses.approve` over this Professional |
| approval | Aprovação | Approval | Aprobación | Pendente / Aprovada / Recusada | read only | §3.3 |
| billingStatus | Situação | Billing status | Estado | Unbilled / Billed / WrittenOff | read only | As Time Entries |
| onPrebill, locked, invoiceRef, writeOff | | | | | read only | As Time Entries (`PE` §3.7, `INV` §3.4.1) |
| deferredUntil | Acumulada até | Held until | Diferido hasta | month | read only | Set by Defer on the Pre-bill (`PR` §3.6), as `time_entry.deferred_until` |
| customFields | | | | | | `IConfigurableEntity` "Expense" |

**Not stored:** the Expense Class (resolved per Pre-bill office, §3.1), the converted amount (Billing), the Category. Time & Expense stays rate-free and currency-conversion-free (ADR-0041): Billing converts at emission.

**Edit, duplicate, delete:** as Time Entries (`TE` "Edit, duplicate, delete"): edit with `version`; duplicate to another day (LegalDesk 12 *Copiar*, `ADV:136`); delete physically while *Pendente* or *Recusada* and not locked (`LANC:201-218`). An *Aprovada* expense can't be edited or deleted (`approved-locked`, `RUL:2737`; `LANC:416-471`); an approver may undo the approval while it is Unbilled and not on a Pre-bill. Editing a *Recusada* one sends it back to *Pendente*, after the confirmation "Esta despesa foi recusada. Corrigir e reenviar para aprovação?" (`LANC:416-471`; `ADV:151`).

### 3.3 Expense Approval

- **Tenant Setting** `timeExpense.expenseApprovalRequired` (*Exigir aprovação de despesas* / *Require expense approval* / *Exigir aprobación de gastos*), default **on** (question D8). When off, every saved expense is *Aprovada* by the system at once (recorded in history as such). No Workflow Template sets it (ADR-0059; `docs/specs/workflow-templates.md` §7 O2).
- **Only *Aprovada*, billable, Unbilled expenses reach a Pre-bill** (§3.6). In SISJURI only approved and paid requests reach the billable ledger (§1); LegalDesk 12 bills `FIN_DESPESACLIENTE`, which the sync fills from it (`SYNC:6382-6426`).
- **Who approves:** the named reviewer, or a holder of `expenses.approve` who sees that Professional's expenses (own Work Group Leaders, or `expenses.view-all`; ADR-0043 purpose *expenses*). Never one's own expense (`approve-own`), as Time Approval.
- **Actions** (one, a selection ≤ 500, or every pending expense of the filter, as Time Approval bulk actions): *Aprovar*; *Recusar* with a reason ≤ 200 (`reason-required`; `SDC:316-400`; `ADV:151`); *Desfazer aprovação*. Each result per expense (ok or refusal code), as LegalDesk 12 (`SDC:431-500`).
- **Notifications:** the Professional is notified of a rejection with the reason (LegalDesk 12 sends one, `SDC:316-400`).
- Screen: **Tempo › Aprovação de despesas**, the pending tab of the expenses list filtered to the expenses this User approves.

### 3.4 Who records and sees what

As Time Entries (`TE` "Who may record for whom"), with their own Permissions (§3.13): `expenses.record` (own Professional), `expenses.record-for-others`, `expenses.view-all`; Work Groups with the purpose *expenses* give Leaders the team's expenses (ADR-0043). A User with no Professional records nothing (`not-your-professional`). Recording for a colleague asks for the confirmation LegalDesk 12 shows (`ADV:151`, "Confirma a inclusão da despesa para o profissional indicado?").

### 3.5 List, totals and export (`GET /api/expenses`)

- **Filters** (`ListFields`): Professional, Matter, Client, Expense Type, date range, approval, billing status, billable, on a Pre-bill, currency, amount range, with Data Issues, created by, Custom Fields.
- **Sort:** date (default, newest first), amount, Professional, Matter, type, approval, created.
- **Status tabs with counts:** *Pendentes* (default for approvers), *Aprovadas*, *Recusadas*, *Todas*.
- **Totals** of the filtered set per currency (count and Σ amount); never converted (Time & Expense has no rates). Counts and totals are a separate request (`GET /api/expenses/summary`, same filters), as Time Entries' first page, with its own bound (§4; the bounds in §4 were decided by the owner on 2026-12-04, "all recommended").
- **CSV export** (ADR-0048 worker export): every field above, plus the legacy key, the Matter's and Client's codes and names, the type's name in the User's language, approval by/at, rejection reason, invoice number. The Narrative is exported; the internal note too (same visibility as the list).
- **Not filterable:** Narrative and note (long text; searched by the list's text search on Narrative only, ≤ 3 words, as Time Entries), Expense Class (it depends on the billing office of each Matter, so it is shown on the Pre-bill, not here).
- **Advanced filter** in the web list for every filterable field. `ListCoverageTests` covers the entity.
- **Paging:** keyset, 50 per page, at most 200 (§4).

### 3.6 Emission: expenses on the Pre-bill (Billing)

Changes to `PE` §3.4 (the unit of one arrangement):

1. **Which expenses.** Covered by the arrangement for their Matter, kind *expenses* and month (`IBillingCoverage`), *Aprovada*, billable, Unbilled, not on a Pre-bill, not deferred past the period, dated in the emission's expense range (`BA` §1 range; SISJURI `DATAINI_D` / `DATAFIM_D` on `RCR.PRE_FATURA`), kind not Billing Stopped (`ENC_DESP`, `BA` §11), and the expense's type not in the arrangement's or Client's **non-billable expense types** (`BA` §1 `nonBillableExpenseTypes`; LegalDesk 12 `CAD_REGRA_FAT_TIPODESPESA`, `CAD_CLIENTE_TIPODESPESA`, `BODDL:4626-4695, 1060-1130`). SISJURI's pré-fatura branch reads only `COBRAR = 'S'` (`ATU:1132`). Excluded expenses stay Unbilled and show on the Matter's unbilled list with the reason (question D6). **An expense whose type has no class row for the Pre-bill's billing office is left off too**, as SISJURI (§3.1), and raises the Billing Issue `expense-class-missing` per (Expense Type, Office), non-blocking for the rest of the unit, resolved by itself when the row is added (`expense-types.manage`); the Matter's unbilled list shows "tipo de despesa sem classe na unidade faturadora". Time & Expense fills the Item Stage with them (ADR-0057 §7), the same set-based path as Time Entries, with a unique key on the id.
2. **Line.** One `prebill_line` per expense, `kind = 'expense'`, `source_kind = 'expense'`: date, Professional, Expense Type, Narrative, quantity, original currency and amount, **Expense Class** resolved for the Pre-bill's billing office and frozen on the line (`expense_class`; question D7), and the converted amount.
3. **Currency.** An expense in another currency is converted to the arrangement's Billing Currency by the Exchange Rate of the expense date or of the emission date, Tenant Setting `billing.expenseRateDate` (`expense-date` / `emission-date`; SISJURI `DTCONVDESP` D/E, `ATU:1035-1036`); and either per line or summed per currency then converted, Tenant Setting `billing.expenseSubtotalByCurrency` (SISJURI `SUBTOTALMOEDA`). Defaults for a new Tenant: `emission-date` and on (summed per currency), as BackOffice decided (`BKO/12-decisoes.md:93`); a migrated Tenant takes its SISJURI preferences (§6.2). The conversion is `PrebillMath`'s (ADR-0055), with the rate row recorded on the line, and the update at issue (`PR` §3.10) applies to expense lines too.
4. **Amounts.** Per Matter section, two new columns `expenses_reimbursable` and `expenses_taxable`; `prebill_totals.expenses` splits the same way (both migrations). **Gross-up and admin fee** on the taxable expenses of the section, from the arrangement's `taxableExpenseGrossUpPercent` and `taxableExpenseAdminFeePercent` (new, copied from the Client; SISJURI Client defaults with Caso override, `ATU:4443-4444`): gross-up = base / (1 − p / 100) − base; admin fee = base × p / 100; each rounded by the one money rule (`Money.Round`), or truncated when the Tenant Setting `billing.truncateTaxableExpenseExtras` is on (SISJURI `ARREDIMP = 'T'`, `ATU:9532-9567`). They print as their own lines under expenses (questions D4, D5).
5. **Discounts.** Arrangement discounts with `AppliesToExpenses` apply to the expense total after conversion, in ADR-0045 §5's order, and are spread between the two classes in proportion to their amounts, remainder to the larger class (question D3).
6. **Payors.** Expenses split among Payors by the Payors' shares, through `SplitSection` per kind and class (`PR` §3.8.9); SISJURI splits `DESPESA_FATURA` by `PERCENTUAL` (`ATU:22248-22251`). **One difference:** SISJURI's split across the billing companies of one invoice (`w.percentual_pag_h` for fees, `w.percentual_pag_d` for expenses, `ATU:17413-17416`) can scale expenses by a different percentage than fees. The platform has no per-company percentage for expenses yet, so a migrated arrangement whose two percentages differ raises Data Issue `payor-expense-share-differs`, and the Parity Run explains the difference as `expense-company-share` (§6.3).
7. **Separate Pre-bills.** When the arrangement's `separateExpenses` is on (SISJURI `PASTA.SEPARA_DESP_PRE`; LegalDesk 12 `SEPARAR_HONOR_DESP`), the unit writes **two** Pre-bills: one with fees (time, instalments, everything else) and one with the expenses, each with its own sections and totals, the second named "… — Despesas". A new Pre-bill header column `content` (`all` / `fees` / `expenses`; SISJURI `HDA` A/H/D and `SEPARA_DESPESA`, `TEMHONORARIOS`, `TEMDESPESAS`) records which. Otherwise one Pre-bill carries both. When another arrangement covers a Matter's expenses (SISJURI `PASTADESPESA`, `ATU:8012-8013`), its own unit bills them, so its Pre-bill holds only expenses when it covers nothing else; that is coverage, not a flag (`BA` §8).
8. **Billing Issues:** `expense-class-missing` (step 1, non-blocking); `missing-exchange-rate` (existing) for a currency with no rate on the date; `no-billing-office` (`INV` §3.4 / §3.5; set at generation by the Pre-bill billing-office work, branch `billing/prebill-billing-office`) blocks the unit, because the class needs the office.
9. **Snapshot:** the class per (type, office) is part of the arrangement snapshot (ADR-0055 §2), so a regenerate reads the class then in force.

### 3.7 Pre-bill review of expense lines

The kind tab *Despesas* on the lines grid (`PR` §3.12) shows each expense line with its date, Professional, type, Narrative, quantity, original amount and currency, converted amount, and the class badge (*Reembolsável* / *Tributável*). The section footer shows fees, taxable expenses, gross-up, admin fee, reimbursable expenses and total.

| Action | Effect | Permission | Legacy |
|---|---|---|---|
| **Retirar** (remove) | The expense leaves the Pre-bill, Unbilled again when the Pre-bill is forwarded | Section edit (`PR` §3.2) | SISJURI `fnRetirarDespPreFat`, `UFOP:390-434`; LegalDesk 12 *RemoveDespesa*, `Calculations.cs:4633-4690` |
| **Não cobrar** (non-billable) | Stays on the Pre-bill, out of the totals, recorded; the expense becomes non-billable when the Pre-bill is issued | `expenses.set-billable` | `BKO/12-decisoes.md:94`; `PFD:68-95` *MarcarComoNaoCobravel* |
| **Write-off** | Written Off with a reason, when issued or at once, as time (`PR` §3.6) | `expenses.write-off` | SISJURI `ATU:8199-8260`; `PFD:199-385` |
| **Acumular** (defer) | As time (`PR` §3.6): whole expenses only, never split | Section edit | `PFD:68-95` *MarcarComoAcumulado* |
| **Transferir** | Move to another Matter of the same Client covered by this arrangement for expenses; the original Matter kept in history (`RUL:3119`) | `expenses.transfer` | SISJURI `DespesaTransfereFA`; `SYNC:23221-23328` |
| **Incluir despesas** | Pick approved, billable, Unbilled expenses of the covered Matters not yet on a Pre-bill (the emission rule of §3.6 step 1, a search with keyset) | Section edit | SISJURI `OperacaoPreFatIncluirLancBaseFA.pas:196-209`; `PFD:400-510` |
| **Voltar ao original** | Undo the above while not forwarded | Section edit | `PR` amendment |

- **No value edit** (BackOffice `BKO/12-decisoes.md:94`). SISJURI allows lowering (`PR` §3.12, `REVR:620-657, 1639-1680`); question D2. Edit Total and reviewer discounts apply to fees only (`PR` §3.12); an expense discount is an arrangement discount line.
- **Narrative:** editable with `time-entries.edit-narrative`'s sibling `expenses.edit-narrative`, written back to the expense (as time, `PR` §3.4).
- Bulk actions over a selection or the filter, with the same caps and Item Stage as time (`PR` §3.8). Every action declares the kinds it accepts; the server refuses an expense id on a time-only action (`kind-not-accepted`).

### 3.8 Issue, numbering, cancel (Billing)

- **The refusal `expenses-not-supported` is removed** from `DraftInvoiceIssuer` and `DraftInvoiceService` (PR #298, `INV` step 4).
- **Issuance:** `issuance_amount` gains `expense_class` (null for other kinds); per Payor and Matter the Invoice has fees, taxable expenses (with gross-up and admin fee in their own columns, as SISJURI `FATURA.GROSSUP_DESP_TRIB`, `TXADM_DESP_TRIB`) and reimbursable expenses. The Invoice total is their sum less discounts (taxes are M6's).
- **Numbering:** an Invoice that bills only expenses takes the office's `expenses-only` series when it has one (SISJURI `DIFNUMFATDESP` / `NUMINIFATDESP`, `ATU:10561-10565, 10616`); one with fees, expenses included, takes `fees-only` or `standard` (`INV` §3.3, decision D3 there). Draft Invoices keep one series per office (`ATU:10809-10820`). `InvoiceSeries.Choose` already takes "has fees" and "has expenses"; its conformance file gets expense cases.
- **Items → Billed:** the item-status generation (`INV` §3.4.1) covers expense lines: Time & Expense's consumer pages the Pre-bill's line sources of both kinds and sets `expense.billing_status`, `invoice_ref`, and non-billable for lines marked *Não cobrar*. The property test adds expenses.
- **Cancel and reissue** (`INV` §3.7): *Reemitir* keeps the expenses billed; *Cancelar e corrigir* puts them back on the Pre-bill; *Cancelar e liberar* makes them Unbilled. SISJURI does the same through `DESPESA_FATURA.VALIDA` (`ATU:7283-7357`) and refuses to change an expense linked to a valid minuta (trigger `SSJR.CAD_TAEIU_DESPESA_DADOS`, `ATU:11563-11780`); the platform's lock (on a Pre-bill or billed) gives the same protection.
- **Document:** the Invoice Template's expense block lists expenses grouped by type (default) or itemised, per the arrangement's `itemizeExpenses` (*Imprimir despesas discriminadas*; SISJURI `IMP_DESP_AGRUPA_DISCRIMINA`, `ATU:1036-1040`; LegalDesk 12 `IMPRIMIR_DESPESAS_DISCRIM`, `BODDL:4215`, Client `BODDL:881-887`), with subtotals per class. Print Model v2 adds the fields.

### 3.9 E-billing

LEDES: one line per expense (`EB` §B: type `E`, expense code through the E-billing Mapping of the Expense Type, units = quantity, unit cost = amount ÷ quantity rounded to 4 decimals, total = amount converted). `missing-expense-code` when the Profile requires it. Gross-up and admin fee: one invoice-level line each, kind `IE` (ADR-0038 §"Once"), pending the e-billing review of whether vendors accept them (question to the owner, not the Domain Expert).

### 3.10 Tax treatment (proposed; **every rule here needs Domain Expert sign-off**)

What the platform stores and hands to M6, and what M6 is proposed to do with it. This section states no rule as decided.

**What the law says** (research 2026-12-04, primary sources read where marked **[P]**, secondary **[S]** to be confirmed; `TAX` §4, §6, §7 has the general rules):

1. **ISS base is the service price.** LC 116/2003 art. 7 caput: "A base de cálculo do imposto é o preço do serviço" **[P]**; §2 excludes only materials of items 7.02 and 7.05. LC 116 has **no express exclusion for reimbursements**. Item 17.14 is *Advocacia*. https://www.planalto.gov.br/ccivil_03/leis/lcp/lcp116.htm
2. **Pure pass-throughs are outside the ISS base by case law**, costs built into the price are inside: STJ REsp 788.594/MG ("O mero reembolso de despesas, as quais não se encontram embutidas no preço global do serviço, não é considerado para efeito da aferição da base de cálculo do ISS") and, by analogy only (a temporary-labour agency, not a law firm), REsp 1.138.205/PR (repetitive) **[S]**. **It depends on the municipality:** São Paulo, Solução de Consulta SF/DEJUG 21/2025 item 13.2: "Os valores que transitam pela conta da consulente, exclusivamente a título de reembolso e sem caracterizar receita própria, não integram a base de cálculo do ISS" **[P]** (https://prefeitura.sp.gov.br/documents/d/fazenda/sc-21-2025-pdf); other municipal laws put reimbursements in the base **[S]**.
3. **Fixed ISS firms** (DL 406/1968 art. 9 §§1, 3 **[P]**; STF Tema 918 **[P]**; STJ Tema 1323 **[S]**) pay ISS per professional, not per invoice, so the question does not arise for them (`TAX` §4).
4. **IRPJ, CSLL, PIS, COFINS:** receita bruta includes "o preço da prestação de serviços em geral" and "o resultado auferido nas operações de conta alheia" (DL 1.598/1977 art. 12 II, III, wording of Lei 12.973/2014 **[P]**; Lei 9.718/1998 art. 3 **[P]**). The Receita Federal holds that reimbursements received by a service provider are revenue (Solução de Consulta COSIT 144/2023 **[S]**), and CARF held so for a law firm's client expenses (process 15504.008239/2009-71, 2015 **[S]**). **Sources conflict** with the pass-through reading of art. 12 III.
5. **Withholdings:** IRRF 1.5% on professional services (Lei 7.450/1985 art. 52 **[P]**; RIR/2018 art. 714 **[S]**) and CSRF on "o montante a ser pago" (Lei 10.833/2003 arts. 30-31 **[P]**; CSLL 1% only from 2027, `TAX` summary). No primary rule says whether reimbursements are in the withholding base **[S]**.
6. **IBS/CBS** (LC 214/2025 art. 12 **[P]**): the base is "o valor da operação" including "o valor integral cobrado pelo fornecedor a qualquer título" (§1); §2 IV excludes "os reembolsos ou ressarcimentos recebidos por valores pagos relativos a operações por conta e ordem ou em nome de terceiros, **desde que a documentação fiscal relativa a essas operações seja emitida em nome do terceiro**". https://www.planalto.gov.br/ccivil_03/leis/lcp/lcp214.htm
7. **NFS-e layout:** Nota Técnica SE/CGNFS-e 009 v1.01 groups base adjustments in `docAjusteBC`, with ISSQN code "4 – Reembolso de despesas" and IBS/CBS code "199 – Outros reembolsos ou ressarcimentos …", each referencing a document (NFS-e key, other fiscal document or non-fiscal document) **[P from a third-party copy; official library https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica]**. São Paulo says the NFS-e is not the document for amounts outside the service price (SC 21/2025 item 11 **[P]**), yet asks for one under the service code for reimbursements (item 13.5 **[P]**). **Conflict.**
8. **Nota de débito:** no federal primary rule makes it a fiscal document; São Paulo calls it an internal control instrument (SC 21/2025 item 13.2 **[P]**); COSIT 144/2023 says it does not cover costs billed to the client **[S]**.

**Proposed platform behaviour** (SISJURI's, written down; each item is a question in §7):

- **Taxable Expenses** (and their gross-up and admin fee) join the fees in the **service value** handed to M6 for ISS, IBS/CBS and withholdings (SISJURI base: `VALOR_FAT_H + VALOR_FAT_D_TRIB + GROSSUP_DESP_TRIB + TXADM_DESP_TRIB − DESCONTO`, `ATU:6426`).
- **Reimbursable Expenses** are handed to M6 apart and **left out of the NFS-e and of the ISS base by default**; a Client flag `issueNfseForReimbursements` (*Emitir NFS-e para despesas reembolsáveis*, default no; SISJURI `CLICNFDESPESA`) makes M6 include them, as `docAjusteBC` adjustments where the municipality accepts code 4, else in the service value (question D1).
- **Withholding and tax base** excludes reimbursable expenses by default. SISJURI computes taxes only when `(vpiValorH + vpiValorDTrib) > 0` (`ATU:21140`) and calls `pdImpostos` with `vpiValorH + vpiValorDTrib + vlnGrossUp_h` (`ATU:21310`): fees, the taxable expenses with their gross-up and admin fee (mode `'A'`, passed from `ATU:17983-17984, 18016-18017`), and the **fees gross-up** (`valor_grossup_h`); reimbursable expenses are not in it (question D1b).
- **IBS/CBS:** a reimbursable expense is excluded only when its third-party document is in the Client's name (LC 214 art. 12 §2 IV); the Expense gains, with M6, an optional "documento em nome do cliente" flag and document reference. Until M6 the class alone is stored (question D1c).
- **No nota de débito document** is generated: an expense-only Invoice is an ordinary Invoice (as SISJURI, `UF:1224-1230`).
- **Fixed-ISS firms** (`TAX` §4 setting) take no ISS per invoice whatever the class.
- **Rule Note** for the Help Reference: "Despesas reembolsáveis e tributáveis", with the citations above, `rulesAsOf` 2026-12-04, approved by the Domain Expert before the Feature Guide links it (ADR-0046).

### 3.11 Contracts with other modules

| Contract | Owner | Used by | Purpose |
|---|---|---|---|
| `IExpenseDirectory` (new, `TimeExpense.Contracts`) | Time & Expense | Billing, Dashboard | read expenses by id and page |
| `IPrebillItems` (extend) | Time & Expense | Billing | link, unlink, Item Stage fill, mark billed / released for kind `expense` |
| `ExpenseClasses.For` (new, pure) | Time & Expense | Billing | class per type and office; snapshot input |
| `IBillingCoverage` (exists) | Billing | Time & Expense | "not covered" badge, emission routing |
| outbox `ExpenseChanged` (new) | Time & Expense | Billing | revalue lines on a Pre-bill *Em revisão* (amount, currency, type, date, billable), as `TimeEntryChanged` (ADR-0041) |
| Dataset `expenses` (new) | Time & Expense | Dashboard | Widgets "Despesas pendentes de aprovação", "Despesas não faturadas"; scope = the list's (`[ScopeParity("expenses")]`) |

### 3.12 API

`GET/POST /api/expenses`, `GET/PUT/DELETE /api/expenses/{id}` (`DELETE ?version=`), `POST /api/expenses/{id}/duplicate`, `POST /api/expenses/approval` (`{ action: approve | reject | undo, ids | filter, reason? }`, per-id results), `GET /api/expenses/export` (worker, ADR-0048); `GET/POST /api/expense-types`, `GET/PUT /api/expense-types/{id}`; Pre-bill expense actions on the existing review endpoints with `kind: "expense"`. Problems are 422 `{ path, code, message }`; permission refusals 403 in the same shape.

### 3.13 Permissions (ADR-0036)

| Permission | pt-BR | en | es | Lets a User | Built-in grants (default; decided by the owner 2026-12-04) |
|---|---|---|---|---|---|
| `expenses.record` | Lançar despesas | Record expenses | Registrar gastos | record, edit, duplicate, delete their own Professional's expenses | Advogado, Sócio revisor, Coordenador, Gerente jurídico, Paralegal, Estagiário, Secretariado, Faturista, Administrador |
| `expenses.record-for-others` | Lançar despesas de outros | Record expenses for others | Registrar gastos de otros | the same for anyone | Secretariado, Faturista, Administrador |
| `expenses.view-all` | Ver todas as despesas | View all expenses | Ver todos los gastos | see anyone's | Sócio revisor, Faturista, Administrador, Administrador de faturamento, Gerente jurídico |
| `expenses.approve` | Aprovar despesas | Approve expenses | Aprobar gastos | approve, reject, undo | Sócio revisor, Coordenador, Faturista, Administrador |
| `expenses.set-billable` | Alterar cobrável da despesa | Set expenses billable | Cambiar facturable del gasto | billable flag, here and on the Pre-bill | Sócio revisor, Faturista, Administrador |
| `expenses.closed-matter` | Lançar despesa em caso encerrado | Expenses on closed matters | Gastos en asuntos cerrados | exemption, as `time-entries.closed-matter` | Faturista, Administrador |
| `expenses.write-off` | Marcar write-off de despesa | Write down expenses | Castigar gastos | Pre-bill write-off and undo | Sócio revisor, Faturista, Administrador |
| `expenses.transfer` | Transferir despesa | Transfer expenses | Transferir gastos | Pre-bill transfer | Faturista, Administrador |
| `expenses.edit-narrative` | Editar descrição da despesa | Edit expense narrative | Editar descripción del gasto | Narrative on the Pre-bill | Sócio revisor, Faturista, Administrador |
| `expense-types.manage` | Gerenciar tipos de despesa | Manage expense types | Gestionar tipos de gasto | Expense Types and office classes | Administrador, Administrador de faturamento |

An edit Permission implies view ("view follows edit", `access-by-permission.md` §3.5). Billing amounts on the Pre-bill keep `billing.view-amounts`.

*Decided 2026-12-04 by the owner* (`docs/specs/workflow-templates.md` §7 O8): "Administrador" in this table is the built-in Administrador only; the Administrador de faturamento gets `expenses.view-all` and `expense-types.manage` and nothing that records or approves; the Administrador financeiro gets none of these.

### 3.14 Screens (`docs/ux/reference-patterns.md`; Feature Guide and Guided Tour per page)

- **Tempo › Despesas** (`web/src/features/expenses`): list page with status tabs (*Pendentes / Aprovadas / Recusadas / Todas*) and counts, filter bar with chips, totals per currency, row *Ações* (editar, duplicar, excluir, aprovar, recusar; disabled with the reason: "Aprovada: peça ao aprovador para desfazer a aprovação", "Em pré-fatura", "Faturada"), bulk approve/reject, sticky pagination, one scroll. **Lançar despesa** form (quick add; also from the Matter's *Ações*, disabled with the reason when expenses are blocked) keeps Professional and date for the next entry. Empty states: "Nenhuma despesa lançada nesta semana. Use **Lançar despesa** para registrar custas, deslocamentos e cópias pagos para um cliente."
- **Tempo › Aprovação de despesas**: the same list, pending tab, filtered to what this User approves.
- **Administração › Tipos de despesa**: Reference List page with the default class and the class per Office.
- **Pre-bill:** the *Despesas* tab, its actions and footer (§3.7).
- **Billing Arrangement:** fields `separateExpenses` (exists in `BA` §1, built here), `itemizeExpenses`, `taxableExpenseGrossUpPercent`, `taxableExpenseAdminFeePercent`; Client defaults for the last three and `issueNfseForReimbursements`. Each with field help and in the arrangement list's fields (filter, sort, export).
- **Matter:** card "Despesas não faturadas" with count and Σ per currency, "não coberta por regra" badge.

### 3.15 Audit

Every expense change, approval act, review action and Expense Type change writes a history row (who, when, before, after), as Time Entries (`StatusChange`) and Pre-bill events.

## 4. Volumes and performance

**Expected volumes per Tenant** (assumption: expenses run at 3–10% of Time Entry rows in SISJURI firms, where most costs are court fees and travel; to be confirmed by the Readiness Scan's row counts of `RCR.DESPESA` and `SSJR.TS_DESPESA`):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `expense` (migrated history + new) | 50,000 | 1,000,000 | 2,500,000 (≈ 300,000 a year) |
| `expense_type` | 100 | 1,000 | 2,000 |
| `expense_type_office` | 200 | 5,000 | 10,000 |
| `expense_history` | 150,000 | 3,000,000 | 8,000,000 |
| `prebill_line` (kind expense) | 2,000 a month | 25,000 a month | 1,500,000 in total |
| legacy `RCR.DESPESA` / `FIN_DESPESACLIENTE` read by the Pre-load | 50,000 | 1,000,000 | — |
| legacy `SSJR.DESPESA_FATURA` | 60,000 | 1,500,000 (Payors × expenses, with invalid versions) | — |
| legacy `SSJR.TS_DESPESA` / `APT_SOLICITACAODESPESA` | 60,000 | 1,200,000 | — |

The largest single Pre-bill: 20,000 expense lines (a mass-litigation Client with court fees per lawsuit), on top of `PR`'s 1,000,000 time lines target.

**Queries and indexes** (new indexes in both migrations):

- List, default order (`spent_on DESC, created_at DESC, id`): index `(spent_on, created_at)`; one Professional: `(professional_id, spent_on)`; one Matter: `(matter_id, spent_on)`. Approval queue: `(approval, professional_id, spent_on)`. Same seek pattern as `TE` "List and totals".
- Emission (Item Stage fill, one arrangement's covered Matters and months): `(matter_id, billing_status, approval, spent_on)` filtered by `billable` and `on_prebill`, read per 500 Matters with `IN` lists; never a scan of the table.
- Legacy key: unique `(legacy_key)`.
- Expense type by name in the picker: Localized Names' own index (ADR-0056).
- Billing: `prebill_line (source_kind, source_id)` exists; `issuance_amount` adds `expense_class` to its existing key.
- Parity reconciliation: one grouped query per side per run (office × year-month × currency × class).
- **Counts and totals** (status tabs and Σ per currency, `GET /api/expenses/summary`): one grouped query per request over the same filter, served by the covering index `(spent_on, approval, currency, amount, professional_id)` (both migrations) for the date-bounded default view; the web sends a date range by default (the current month), so it reads at most ≈ 30,000 index entries at the largest volume (< 150 ms). Without a date range, counts are capped at 10,000 per tab ("10.000+") and the totals ask for a narrower filter; a 2 s statement timeout returns "totais indisponíveis para este filtro" instead of failing the page. Budget key `expenses.summary`, beside `expenses.list`.
- **Whole-set reads:** only the Pre-load (streamed, ordered by legacy key) and the CSV export (worker, keyset). Both are acceptable because they run in the worker.

**Pagination:** keyset everywhere (ADR-0048): list 50 (max 200); approval bulk "all of the filter" walks the filter by keyset in pages of 500, one transaction per page; Pre-bill *Despesas* tab keyset by `(matter_position, day, id)` as time lines; *Incluir despesas* search keyset 50. No OFFSET.

**Memory per request:** server: one page (≤ 200 rows) for lists; bulk approval ≤ 500 ids held; Item Stage fill is set-based in the database (no rows in memory); review bulk actions as `PR` §3.8 (ids in the stage, not in memory); export streams to `IFileStore` part by part (≤ 16 MB in memory). Browser: one page of rows plus the first page's totals; the export downloads by signed link, never through fetch + Blob. Expense Types for the picker: searched, 20 at a time, never the whole list.

**Time and timeouts:** list page < 300 ms p95 at 2,500,000 rows; save < 200 ms; bulk approval of 500 < 2 s (in the request), "all of the filter" in the worker with progress. Emission adds ≤ 1 s per 20,000 expense lines to a unit. Issue: expense lines are marked billed by the existing after-commit consumer (5,000 per batch). Pre-load: 1,000,000 expenses in batches of 1,000 (`TimeEntriesPreload` pattern) ≤ 20 min; `DESPESA_FATURA` 1,500,000 rows ≤ 15 min; ≤ 64 MB. Oracle long reads within `UNDO_RETENTION` (each streamed query ordered by key, resumable by last key).

**Load on others:** saves lock only the expense row (and, for approval, nothing else); no Professional-row lock (expenses have no daily cap). Emission and review keep `PR` §3.8.8's lock order; expense lines are rows of the same sections, so no new level. One connection per request; bulk jobs `JobLimits(PerTenant: 2)`.

**How it is tested:** unit tests for `ExpenseClasses.For`, gross-up/admin-fee and the class split in `PrebillMath` (conformance file `tests/conformance/expense-amounts.json`, run by the .NET suite; generated from `FAT_FN_VALORGROSS_UP`'s branches); integration tests on PostgreSQL and Oracle for the list, approval, emission with `separateExpenses`, review actions, issue and cancel; `[QueryBudget("expenses.list")]`, `("expenses.summary")`, `("expenses.save")`, `("expenses.approve")` in `tests/budgets.json`; `[ScopeParity("expenses")]`; the performance suite (weekly) seeds 2,500,000 expenses and a 20,000-expense Pre-bill and asserts the list p95 and the emission time; `Migration.Tests` for the Pre-load against the synthetic legacy schema (rows in `scripts/oracle-shard-timings.tsv`).

## 5. Acceptance Examples

Synthetic data: Client "Construtora Fictícia" (C1), Matters 0001 and 0002, office SP (São Paulo) and RJ, Functional Currency BRL.

1. **Record and approve.** Bruno records an expense on 0001, 2027-01-05, type "Custas judiciais", BRL 1.250,00, "Custas de distribuição". It is *Pendente*. Carla (approver) approves it; Bruno can no longer edit it ("Aprovada").
2. **Rejected and resent.** Carla rejects an expense with "Falta comprovante". Bruno edits it, confirms the resend, and it is *Pendente* again.
3. **Same Pre-bill.** 0001's arrangement (office SP, `separateExpenses` no) has 10 h of fees (BRL 5.000,00) and the expense of example 1. Emission makes one Pre-bill with both; the *Despesas* tab shows the expense as *Reembolsável*; totals: fees 5.000,00, reimbursable 1.250,00, total 6.250,00.
4. **Separate.** With `separateExpenses` on, the same unit makes two Pre-bills: "0001 – …" with 5.000,00 and "0001 – … — Despesas" with 1.250,00. Issued, the second takes office SP's `expenses-only` series (next 900001) and the first `standard`.
5. **Class per office.** Type "Cópias" has rows SP *reembolsável* and RJ *tributável*. A BRL 100,00 copy on a Matter billed from RJ is taxable; billed from SP it is reimbursable.
5a. **No class for the office.** A migrated type "Correios" has a row for SP only. An approved, billable expense of that type on a Matter billed from RJ is left off RJ's Pre-bill, as SISJURI does; the unit raises Billing Issue `expense-class-missing` (Correios, RJ) and the Matter's unbilled list says why. Adding the RJ row resolves the issue, and the next emission bills the expense.
6. **Gross-up and admin fee.** Arrangement with gross-up 10% and admin fee 5% on taxable expenses; taxable base BRL 900,00: gross-up = 900 / 0,9 − 900 = 100,00; admin fee = 45,00; taxable total 1.045,00.
7. **Currency.** An expense of USD 200,00 dated 2027-01-10, Billing Currency BRL, `billing.expenseRateDate = expense-date`, rate on 2027-01-10 = 5,1234: line BRL 1.024,68.
8. **Review.** The reviewer marks the copy *Não cobrar*: it stays on the Pre-bill, out of the totals; after issue it is non-billable and not Billed.
9. **Transfer.** An expense on 0001 transferred to 0002 (same arrangement): history shows "Transferida de 0001 para 0002 por Diego em …".
10. **Cancel and release.** Cancelling the Invoice of example 3 with *Cancelar e liberar* makes the expense Unbilled and off the Pre-bill.
11. **Not covered.** 0002's expenses are covered by nothing: its expense is saved and shows "não coberta por regra de faturamento"; no Pre-bill takes it.
12. **Pre-load.** Legacy `RCR.DESPESA` 501 (`SITUACAO = 'F'`, `COBRAR = 'S'`, linked by `DESPESA_FATURA` to invoice 18000 of office SP) becomes an expense *Aprovada*, Billed, invoice ref of migrated invoice 18000, legacy key `rcr.despesa:501`.
13. **Parity.** For legacy invoice 18000 with `VALOR_FAT_D = 1.250,00` and `VALOR_FAT_D_TRIB = 0`, the replay computes reimbursable 1.250,00 and taxable 0: `equal`.
14. **Tax hand-off (pending sign-off).** For example 3, M6 receives service value 5.000,00 and reimbursements 1.250,00; with the Client flag `issueNfseForReimbursements` on, M6 also receives the reimbursements for the NFS-e.

## 6. Pre-load

### 6.1 Sources and the tables taken over (ADR-0030)

Step `time-expense.expenses` (order 310, after `TimeEntriesPreload`), and for billing links and parity, additions to `billing.arrangements` (order 250) and `billing.invoices` (`INV` §6). Every row and column of these tables goes to the Legacy Archive; the mapped columns are listed below and declared in `MappedColumns`.

- **SISJURI** (when `RCR.DESPESA` is readable): `RCR.DESPESA`, `SSJR.DESPESA_FATURA`, `RCR.TIPODESP`, `SSJR.CAD_IDIOMA_TIPODESP`, `SSJR.CAD_TPDESC_ESCRITORIO`, `SSJR.CAD_TIPODESP_HIST`, `SSJR.TS_DESPESA`, `SSJR.TS_DOCDESPESA`, `SSJR.FIN_DESPESA_DOCUMENTOGED`, `RCR.TOTDESPWO`.
- **LegalDesk 12** (always; the source for Protheus Tenants, where SISJURI is absent): `CAD_TIPODESPESA`, `CAD_IDIOMA_DESPESA`, `APT_SOLICITACAODESPESA`, `FIN_DESPESACLIENTE`, `FAT_DESPESA_PAGADOR`, `FAT_PREFATURA_DESPESA`, `CAD_CLIENTE_TIPODESPESA`, `CAD_CASO_TIPODESPESA`, `CAD_CONTRATO_TIPODESPESA`, `CAD_REGRA_FAT_TIPODESPESA`, `CAD_PARTICULARIDADE_DESPESA`, `CAD_PARTICULARIDADE_DESP_DET`, `FAT_ADIANTAMENTO_DESPESA`, `FAT_RESUMODESPESAWO`, `CAD_CLASSIFICACAODESPESA`.

Legacy key: `rcr.despesa:<CODIGO>` where SISJURI is the source; `ldesk.fin_despesacliente:<ID_DESPESA>` for Protheus Tenants; `ssjr.ts_despesa:<ID_TSDESPESA>` / `ldesk.apt_solicitacaodespesa:<ID>` for approval requests that never reached the ledger. LegalDesk 12's `FIN_DESPESACLIENTE.CODIGO` equals `RCR.DESPESA.CODIGO` (`SYNC:6382-6426`), so a Tenant is never migrated twice.

### 6.2 Mapping

**Expense Types** (`RCR.TIPODESP`, `BC/DMs/TiposDespesaDM.dfm:19-80`; LegalDesk 12 `CAD_TIPODESPESA`, `LDO1:4093-4148`):

| New | SISJURI | LegalDesk 12 | Rule |
|---|---|---|---|
| name (pt-BR) | `DESCRICAO` | `DESCRICAO` | other languages from `CAD_IDIOMA_TIPODESP` / `CAD_IDIOMA_DESPESA` |
| code | `TIPO` | `CODIGO` | |
| defaultClass | `TIPO_COBRANCA` R → reimbursable, H → taxable | — (no column) | Null or other → reimbursable |
| officeClasses | `SSJR.CAD_TPDESC_ESCRITORIO` (`ORGNCODIG` → Office by `CAD_ESCRITORIO.CODIGO`, as `InvoiceSeriesPreload`), `TIPO_COBRANCA` R/H | — | **Only the legacy rows; missing rows are not invented** (that would bill what SISJURI never billed). Each (type, Office) pair without a row that has migrated Unbilled billable expenses billed from that Office raises Data Issue `expense-class-missing` on the type, with the count; the Tenant Admin adds the row before the first Pre-bill or leaves those expenses unbilled, as today. LegalDesk 12-only Tenants have no office rows at all: one row per type and Office is created with *reimbursable*, each type with Data Issue `expense-class-inferred` (question D10) |
| billable | `COBRAR` | `COBRAVEL` | |
| defaultNarrative | `TEXTOPADRAO` | `DESCRICAO_PADRAO` | |
| active | `STATUS` | `ATIVO`, `DATA_INATIVO` | |

**Expenses** (SISJURI `RCR.DESPESA`, `DDM:120-250`; columns used elsewhere `ATU:8200-8207`):

| New | `RCR.DESPESA` | Rule |
|---|---|---|
| matter_id | `COD_CLIENTE`, `PASTA_REAL` (the Caso it was recorded on; `PASTA` is the billing mother, `ATU:11563-11780`) | by Legal's legacy key; `PASTA_REAL` null → `PASTA` with Data Issue `matter-inferred` |
| professional_id | `COD_ADVG` | by legacy key; null → the Matter's Responsible Partner with Data Issue `professional-inferred` (question D11) |
| expense_type_id | `TIPO` | by legacy key; missing → blocking problem `expense-type-not-migrated` |
| spent_on | `DATA` | |
| currency, amount | `MOEDA`, `VALOR` | ≤ 0 → kept, Data Issue `amount-not-positive` |
| quantity | `QUANTIDADE` | null or ≤ 0 → 1, Data Issue |
| narrative | `DESCRICAO` | blank → empty, Data Issue `narrative-missing` |
| note | `OBSERVACAO` | |
| billable, non-billable reason | `COBRAR`, `OBSNAOCOBRAR` (`USERNAOCOBRAR` archived) | |
| billing_status | `SITUACAO` N → Unbilled, F → Billed, W → WrittenOff | other → Billed (locked), Data Issue `unknown-billing-status` |
| invoice ref, write-off ref | `SSJR.DESPESA_FATURA` (`VALIDA = 'S'`, by `COD_DESPESA`), `WONCODIGO` | resolved by `billing.invoices` after invoices are migrated |
| on_prebill | `NUMEROPREFAT` | **ignored**: open legacy Pre-bills are not migrated (ADR-0055 §6), so expenses on them arrive Unbilled and free, as Time Entries (`PE` §6) |
| approval | `SSJR.TS_DESPESA.SITUACAO` when matched (below); else *Aprovada* (in the ledger means approved) | |
| reviewer, approved by/at, rejection | `TS_DESPESA.RESP_APROVACAO`, `DATA_APROVACAO`, `MOTIVO_REPROVACAO` | |

Archived only (named so the Migration Report shows them as such): `CPGCNUMEROPAGAR`, `DESNITEM`, `DESNITEMPAGO`, `LANNCODIGSA` (Finance links, for Payables), `ANO_MES`, `ORIGEMUPD`, `INDICE`, `DESMEMBRADA`, `COD_USUARIO`, `RATEIO_INTEGRACAO`, `GRUPO_INTEGRACAO`, `FILIAL_INTEGRACAO`, `ORGNCODIG`, `FATURA` (taken from `DESPESA_FATURA`).

**Approval requests** (`SSJR.TS_DESPESA`, `LANC` dataset; LegalDesk 12 `APT_SOLICITACAODESPESA`): a request is matched to its ledger row by (`CPGCNUMEROPAGAR`, `DESNITEM`), the Finance document both carry (question to confirm on the synthetic legacy schema, engineering only). A **client** request (`TIPO = 'C'`) with no ledger row and `SITUACAO` P or C becomes an expense *Pendente* or *Recusada*, Unbilled; one with A and no ledger row becomes *Aprovada* with Data Issue `approved-not-in-ledger` (it was approved but not yet paid through Finance). **Firm** requests (`TIPO = 'E'`, LegalDesk 12 `DESPESA` E/I) are archived only (§1 "Out").

**Arrangements and Clients** (additions to `billing.arrangements`, `BA` §8): `separateExpenses` from the billing mother Caso's `PASTA.SEPARA_DESP_PRE` (`BC/Frames/CasoCadastroFA.dfm:1770-1781`, the column at :1776) or LegalDesk 12 `CAD_REGRA_FATURAMENTO.SEPARAR_HONOR_DESP`, Data Issue `arrangement-member-differs` where Casos of one group differ; `taxableExpenseGrossUpPercent` / `AdminFeePercent` from `NVL(PASTA, CLIENTE)` `GROSSUP_DESP_TRIB` / `TXADM_DESP_TRIB` (`BC/DMs/CasoDM.dfm:840-849`, `BC/DMs/ClienteDM.dfm:369-378`); `itemizeExpenses` from `IMP_DESP_AGRUPA_DISCRIMINA = 'D'` / `IMPRIMIR_DESPESAS_DISCRIM`; non-billable types from `CAD_REGRA_FAT_TIPODESPESA`, `CAD_CLIENTE_TIPODESPESA`, `CAD_CASO_TIPODESPESA`; Client `issueNfseForReimbursements` from `CLIENTE.CLICNFDESPESA`.

**Tenant Settings** (`TimeExpenseSettingsPreload`, `BillingSettingsPreload`): `DTCONVDESP` → `billing.expenseRateDate`; `SUBTOTALMOEDA` → `billing.expenseSubtotalByCurrency`; `ARREDIMP` → `billing.truncateTaxableExpenseExtras`; `OBSNCOBRARDESPESA` → `timeExpense.expenseNonBillableReasonRequired`; `DIFNUMFATDESP` / `NUMINIFATDESP` → the `expenses-only` series (already `INV` §6.3).

**Readiness Scan** (before the Pre-load): count of Unbilled, `COBRAR = 'S'` expenses whose type has no `CAD_TPDESC_ESCRITORIO` row for the billing office of their Caso (`PASTA.ORGNCODIG` of the billing mother), per type and office, with their Σ `VALOR` per currency; the Migration Report shows it under "Despesas sem classe na unidade faturadora" (codes and counts only, ADR-0025).

**Data Issues** (entity `expense`): `matter-inferred`, `professional-inferred`, `amount-not-positive`, `quantity-defaulted`, `narrative-missing`, `narrative-too-long`, `unknown-billing-status`, `approved-not-in-ledger`; entity `expense-type`: `expense-class-inferred`, `expense-class-missing`; entity `billing-arrangement`: `payor-expense-share-differs`. Blocking problems: `matter-not-migrated`, `expense-type-not-migrated`, `missing-date`. Divergences declared in `IPreloadStep.Divergences` and explained in `features/migration-report/messages.ts`.

**Reruns and Delta:** as `TE` (legacy authoritative until the Cutover; rerun overwrites migrated expenses edited here; expenses created here are never touched). Streamed, ordered by legacy key, batches of 1,000.

### 6.3 Expense parity (extends `INV` §6.5)

**Reconciliation, every run, all years:** per office × year-month × currency × invoice state, count and Σ of `RCR.FATURA.VALOR_FAT_D`, `VALOR_FAT_D_TRIB`, `GROSSUP_DESP_TRIB`, `TXADM_DESP_TRIB` against the migrated Invoices' reimbursable, taxable, gross-up and admin-fee amounts; Σ `FATPASTA.VALOR_D`, `VALOR_D_TRIB` against Σ `issuance_amount` by class; and Σ `RCR.DESPESA.VALOR` per currency × `SITUACAO` × `COBRAR` against the migrated expenses. Any difference is the Problem `expense-history-mismatch` (blocks the Cutover). One grouped query per side.

**Replay (Parity Run, last 12 closed months):** for each replayed invoice, bill the expenses that `DESPESA_FATURA` links to it with the migrated classes for its office, its conversion settings and its arrangement's gross-up and admin fee, and compare per Payor: reimbursable vs `VALOR_FAT_D`, taxable base vs `VALOR_FAT_D_TRIB`, gross-up vs `GROSSUP_DESP_TRIB`, admin fee vs `TXADM_DESP_TRIB`, each to the cent. Outcomes: `equal`, `expenses-differ`, explained `legacy-value-typed` when the operator typed the expense value (`FATURA.VLFIXOD = 'S'`, `PE` §7), explained `class-changed` when the office class in force today differs from the one the legacy used (SISJURI reads the class at issue, not frozen; `ATU:11126-11185`), explained `expense-company-share` when the invoice's billing companies have different fee and expense percentages (`ATU:17413-17416`, §3.6 step 6).

**What `VALOR_FAT_D_TRIB` holds** (traced in the package; no double count): `RCR.FATURA.VALOR_FAT_D_TRIB` is inserted from `g.valor_d_trib` (`ATU:17348, 18150`), which is `y.valor_d_trib * percentual_pag_d` of `fat_rateiofatura_tmp` (`ATU:17415`): the **raw taxable base**, without extras. The later updates (`ATU:17963-18035`) write only `GROSSUP_DESP_TRIB` and `TXADM_DESP_TRIB`, never `VALOR_FAT_D_TRIB`. The mode-`'A'` value (base + both, `ATU:17725`) only feeds the tax computation (`ATU:17983-17984, 18016-18017`). So the taxable-net formula at `ATU:6426` adds the extras once, and the replay compares taxable base with `VALOR_FAT_D_TRIB`, gross-up with `GROSSUP_DESP_TRIB` and admin fee with `TXADM_DESP_TRIB`, each on its own. A `Migration.Tests` case on the synthetic legacy schema pins this (an invoice with a taxable expense, gross-up and admin fee); it is a test, not a blocker for step 9.

## 7. Decisions and open questions

### 7.1 For the Domain Expert

The product owner answered "all recommended" on 2026-12-04. Non-tax rows (D2–D12) are **decided**. The tax rows (D1, D1b, D1c, D1d) carry the owner's acceptance of the recommended default, but **still need Domain Expert sign-off with primary-law citations before M6 ships them**; no tax rule ships before that sign-off. Each row has its legacy source.

| # | Question | Recommended default | Legacy source and why it is not enough |
|---|---|---|---|
| D1 | **Tax:** are Reimbursable Expenses kept out of the ISS base and the NFS-e, and Taxable Expenses (with gross-up and admin fee) put in the service value? | Owner accepted the recommended default on 2026-12-04; still needs Domain Expert sign-off with primary-law citations before M6 ships it. Default: Yes, as SISJURI; the Client flag `issueNfseForReimbursements` includes reimbursements (§3.10). **Needs sign-off; ships with M6** | SISJURI `UF:1571-1611`, `ATU:6426`, `CLICNFDESPESA`. The law is municipal and sources conflict (§3.10 items 1, 2, 7) |
| D1b | **Withholdings** (IRRF 1.5%, CSRF/CSLL): on fees and taxable expenses only, or on the whole invoice? | Owner accepted the recommended default on 2026-12-04; still needs Domain Expert sign-off with primary-law citations before M6 ships it. Default: Fees (with their gross-up) + taxable expenses with gross-up and admin fee, net of discount, as SISJURI | `ATU:21140, 21310`, `ATU:17983-17984, 18016-18017`; Lei 10.833 art. 31 says "montante a ser pago"; COSIT 144/2023 treats reimbursements as revenue **[S]**. **Second branch, for the expert to see both:** when the fees gross-up type is `VL` (`ATU:21145`), the tax calculation gets fees plus gross-up only, without taxable expenses (`ATU:21258`); taxes run only for official-currency invoices to legal-entity payors (`ATU:21140`); `ATU:21310` is the other branch |
| D1c | **IBS/CBS:** exclude a reimbursement only when its third-party document is in the Client's name? Store that flag and the document per expense? | Owner accepted the recommended default on 2026-12-04; still needs Domain Expert sign-off with primary-law citations before M6 ships it. Default: Yes, with M6: an optional flag and document reference on the Expense | LC 214 art. 12 §2 IV **[P]**; no legacy equivalent (the reform is new) |
| D1d | **Expense-only invoice of reimbursements:** an ordinary Invoice (no NFS-e, no *nota de débito* document)? | Owner accepted the recommended default on 2026-12-04; still needs Domain Expert sign-off with primary-law citations before M6 ships it. Default: Yes, as SISJURI | `UF:1224-1230`, `UF:1598-1603`. São Paulo SC 21/2025 items 11 and 13.5 conflict on whether an NFS-e is still required |
| D2 | May a reviewer **lower an expense's value** on the Pre-bill? | Decided 2026-12-04 by the owner: recommended default. Default: No (remove, non-billable, write-off, defer, transfer only) | BackOffice: no value edit (`BKO/12-decisoes.md:94`); SISJURI allows lowering (`REVR:620-657, 1639-1680`) |
| D3 | How does an **expense discount** split between reimbursable and taxable? | Decided 2026-12-04 by the owner: recommended default. Default: In proportion to their amounts, remainder to the larger | SISJURI applies `DESCONTO` to the fees base (`ATU:17721-17727`, `ATU:6426`); no expense-discount split found |
| D4 | Keep **gross-up and admin fee on taxable expenses**, with SISJURI's formulas and `ARREDIMP` truncation? | Decided 2026-12-04 by the owner: recommended default. Default: Yes | `ATU:9532-9567`, `ATU:17721-17727`. LegalDesk 12 BackOffice has the totals columns but no rule yet (`BODDL:8366-8587`) |
| D5 | Do gross-up and admin fee also apply to **reimbursable** expenses? | Decided 2026-12-04 by the owner: recommended default. Default: No (SISJURI computes them on `VALOR_D_TRIB` only) | `ATU:17721-17727` |
| D6 | **Non-billable expense types** at emission: left off the Pre-bill (SISJURI) or put on it marked and out of the totals (BackOffice's configurable paths)? | Decided 2026-12-04 by the owner: recommended default. Default: Left off, listed on the Matter's unbilled list with the reason | `ATU:1132` (`cobrar = 'S'`); `BKO/12-decisoes.md:27`, `BKO/10-estados-e-regras.md:70` |
| D7 | The **class is resolved by the Pre-bill's billing office** and frozen on the line at generation (refreshed on regenerate), not re-read at issue? | Decided 2026-12-04 by the owner: recommended default. Default: Yes | SISJURI reads the class through the billing view at issue (`ATU:1033-1034`, `ATU:11126-11185`), so a class change between pré-fatura and invoice changes the invoice; the snapshot (ADR-0055) makes the Pre-bill a true preview |
| D8 | **Approval required** before billing, by default? | Decided 2026-12-04 by the owner: recommended default. Default: On (Tenant Setting) | SISJURI and LegalDesk 12 approve (`LANC:416-471`; `SDC:431-500`); SISJURI bills only the Finance-fed ledger (`DespesaDM.pas:139-152`), which also waits for payment, a step the platform does not have until Payables. Workflow Templates (ADR-0059, owner 2026-12-04) do not set it: it keeps this default whatever template a Tenant applies, and Pre-bills with expenses follow the same review, skip-review, forward and issue path as fee Pre-bills in every template (`docs/specs/workflow-templates.md` §7 O2) |
| D9 | Expense **corrections by index** (`TIPODESP.PERC_CORRECAO`, `CAD_TIPODESP_HIST`): used by any firm? | Decided 2026-12-04 by the owner: recommended default. Default: Not built; archived | `BC/DMs/TiposDespesaDM.dfm:19-80, 116-120`; no use found in the billing views read |
| D10 | LegalDesk 12-only Tenants have **no class** on expense types: create a row per type and Office as reimbursable, with a Data Issue on each type? | Decided 2026-12-04 by the owner: recommended default. Default: Yes | `LDO1:4093-4148` has no class; `BKO/12-decisoes.md:93` makes it required |
| D12 | An expense whose type has **no class row for the billing office**: keep SISJURI's outcome (never billed until the row exists), now visible as a Billing Issue and a Readiness Scan count, or fall back to the type's default class? | Decided 2026-12-04 by the owner: recommended default. Default: Keep SISJURI's outcome, made visible; new types and Offices always get rows, so it arises only from migrated data | `ATU:1049, 1087, 1133-1134` (inner join), `ATU:11126-11185` (0 on no row); `RCR.TIPODESP.TIPO_COBRANCA` is never read in billing. A fallback would put on the first Pre-bill after the Cutover expenses the legacy never billed |
| D11 | A migrated expense with **no Professional** (`COD_ADVG` null): Matter's Responsible Partner with a Data Issue, or a blocking problem? | Decided 2026-12-04 by the owner: recommended default. Default: Responsible Partner with Data Issue `professional-inferred` | `COD_ADVG` is nullable (`DDM:170-173`); Time Entries treat a missing Professional as blocking (`TE` Pre-load), but expenses are often recorded by billing staff |

### 7.2 For the product owner

| # | Question | Recommended default |
|---|---|---|
| O1 | Firm expenses, Caixinha, budget control and payment requests stay out of 5b (archived only)? | Decided 2026-12-04 by the owner: Yes; with Payables |
| O2 | Receipt attachments in 5b (step 9) or later? | Decided 2026-12-04 by the owner: Last step of 5b if time allows, else first of Payables |
| O3 | Mileage (locality × km × unit value) later? | Decided 2026-12-04 by the owner: Later; typed amounts only |
| O4 | Gross-up and admin fee as LEDES invoice-level lines? | Decided 2026-12-04 by the owner: Yes (`IE`), until a vendor refuses |
| O5 | Built-in Permission grants of §3.13 | Decided 2026-12-04 by the owner: As listed |

## 8. Delivery plan (PR-sized)

Each step ships both migrations where it touches the schema, its Feature Guide sections (pt-BR, en, es) and tours, field help, empty states, disabled-action reasons, its query budgets and its list fields. About 1.5–2 weeks with two builders in parallel after step 3.

1. **This Spec, the glossary entries and the plan** *(internal)*.
2. **Expense Types** *(feature)*: `expense_type` (Localized Names) and `expense_type_office`, `ExpenseClasses.For` with tests, Administração › Tipos de despesa, `expense-types.manage`, E-billing Mapping hook; Pre-load of types and office classes. Example 5 (class part).
3. **Expenses: record, list, approve** *(feature)*: `expense` and history, API, rules of §3.2–§3.4, Tenant Settings `timeExpense.expenseApprovalRequired` and `expenseNonBillableReasonRequired`, Permissions, Tempo › Despesas and Aprovação de despesas, list fields, CSV export, advanced filter, Dataset and Widgets, `[QueryBudget]` and `[ScopeParity]` tests. Examples 1, 2, 11.
4. **Pre-load of expenses and approval requests** *(feature)*: step `time-expense.expenses`, Data Issues, divergences, synthetic legacy tables in `infra/legacy-oracle/init`, `Migration.Tests` rows in `scripts/oracle-shard-timings.tsv`. Example 12. (Parallel with 5.)
5. **Arrangement and Client expense settings** *(feature)*: `separateExpenses` built, `itemizeExpenses`, gross-up and admin-fee percentages, Client defaults and `issueNfseForReimbursements`, Tenant Settings `billing.expenseRateDate`, `expenseSubtotalByCurrency`, `truncateTaxableExpenseExtras`; their list fields and Pre-load (§6.2 arrangements and settings).
6. **Emission with expenses** *(feature)*: Item Stage for expenses, `prebill_line` expense columns, section and totals class columns, conversion, gross-up and admin fee in `PrebillMath` with `tests/conformance/expense-amounts.json`, two Pre-bills with `separateExpenses` and `prebill.content`, `ExpenseChanged` revaluation. Examples 3, 4 (Pre-bill part), 6, 7.
7. **Review of expense lines** *(feature)*: *Despesas* tab, actions of §3.7 with Permissions, bulk, kind checks, Guided Tour steps for each action. Examples 8, 9.
8. **Issue with expenses** *(feature)*: remove `expenses-not-supported`, `issuance_amount.expense_class`, numbering cases, mark billed/released for expenses (property test), cancel paths, template expense block, LEDES expense lines. Examples 4 (issue part), 10, 14 (hand-off data only).
9. **Expense parity** *(feature)*: reconciliation and replay of §6.3, after the `VALOR_FAT_D_TRIB` check. Example 13.
10. **Receipts** *(feature, if O2 says 5b)*: attachments in `IFileStore`, Pre-load of `FIN_DESPESA_DOCUMENTOGED` links.
11. **Rule Note "Despesas reembolsáveis e tributáveis"** *(internal, after Domain Expert sign-off of D1)*: Help Reference with citations, golden Help Assistant cases.

Steps 2 and 3 first; then 4 and 5 in parallel; 6 needs 2, 3, 5 and the billing office set on the Pre-bill at generation from `PASTA.ORGNCODIG` (in-flight work on branch `billing/prebill-billing-office`; not PR #298, which is issuance); 8 also needs PR #298; 7 and 8 need 6; 9 needs 4 and 8.

### Feature Guide outline (pt-BR, en, es; written with each step, from this Spec, in user words)

- **Despesas — o que são e quando lançar**: custas, deslocamentos, cópias pagos por um cliente; cobrável; quem lança para quem.
- **Aprovação de despesas**: por que uma despesa precisa ser aprovada antes de ser faturada; recusar com motivo; corrigir e reenviar.
- **Tipos de despesa e classe (reembolsável ou tributável)**: o que a classe decide, por que depende da unidade do escritório, com a Rule Note citada (após aprovação).
- **Despesas na pré-fatura**: mesma pré-fatura e fatura por padrão; quando saem separadas (regra de faturamento com "Separar honorários e despesas", ou despesas cobertas por outra regra); as ações da aba Despesas e por que o valor não se edita.
- **Despesas na fatura**: blocos honorários / despesas tributáveis / reembolsáveis; gross-up e taxa administrativa; numeração da fatura só de despesas.
- **Perguntas frequentes**: "Por que esta despesa não entrou na pré-fatura?" (pendente de aprovação, não cobrável, tipo não cobrável na regra, não coberta, cobrança encerrada, acumulada); "Por que a fatura de despesas tem outro número?".
- Guided Tours: Despesas list (tabs, *Lançar despesa*, filters, bulk approve), the form (type, class hint, billable), Aprovação de despesas, Tipos de despesa (class per Office), the Pre-bill *Despesas* tab (each action).
