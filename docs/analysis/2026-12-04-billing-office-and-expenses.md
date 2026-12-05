# SISJURI / LD12: billing office and expenses from Pré-fatura to Minuta/Fatura (for PR #298)

Read-only research for the product owner, 2026-12-04, moved here from a working note on 2026-12-05. No code changed. No real data read.

> **What happened next:** the billing office became a field of the Billing Arrangement, frozen on the Pre-bill (PR #304; Payor offices in #309 and #310), and expenses got their own milestone (5b) and Spec, `docs/specs/expenses.md`. Line references to the PR #298 branch are as of 2026-12-04.

Abbreviations:
- `S11` = `/mnt/e/Projetos/sisjuriv11`
- `ATU` = `S11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql`
- `OBJ` = `S11/BCSFaturamento/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql`
- `DDL` = the legacy schema's DDL (column comments, keys, constraints), printed from the dictionary views with `make legacy-structure`; structure only, never rows. The print stays on the owner's machine, so its line numbers are not cited here.
- `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`; `LDO1` = `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`; `S05` = `LD/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql`; `BO` = `LD/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql`; `BKO` = `LD/.ia/BackOffice`
- `WT` = the branch of PR #298 (`billing/m5-issuance`) as of 2026-12-04

---

## Q1. Billing office

### SISJURI v11

**Where it lives**
- `RCR.PRE_FATURA.ORGNCODIG NUMBER -- Código do Escritório` (DDL). The column is **nullable**, with FK `PREFATURA_ORG_FK → RCR.ESCRITORIO` (DDL). It is not in the NOT NULL/CHECK list (DDL).
- `RCR.FATURA.ORGNCODIG NUMBER NOT NULL` (DDL). It is **part of the invoice key**: `FATURA_NUMERO_ORG_PK PRIMARY KEY (NUMERO, ORGNCODIG)` (DDL). `RCR.FATURAMINUTA.ORGNCODIG NUMBER NOT NULL` (DDL), key (NUMERO, ORGNCODIG, CONFERENCIA).
- The source is **`RCR.PASTA.ORGNCODIG`**: "Código do Escritório que será faturado" (DDL). This is a different column from `RCR.PASTA.ESCRITORIO`, "Escritório do Caso" (DDL). `RCR.CLIENTE.ORGNCODIG` is "Escritório para faturamento, padrão na abertura de novos casos" (DDL), so it is only a default for new Casos.
- **Mandatory on a definitive Caso**: `CASO_CADASTRO_CK CHECK (PASCSITUACAOCADASTRO = 'P' OR (PASCSITUACAOCADASTRO = 'D' AND … AND nvl(ORGNCODIG,0)<>0) …)` (DDL). Only provisional Casos ('P') may lack it.
- Caso screen: the "Escritório a faturar" combo (`dblcbEscritorioFaturar`, `S11/BCSCadastro/Frames/CasoCadastroFA.dfm:395-405`, `DataField = 'ORGNCODIG'`) is filled from the Client's `ORGNCODIG` when the Client is picked (`S11/BCSCadastro/Frames/CasoCadastroFA.pas:754`).

**How it reaches the pré-fatura at generation**
1. The emission screen's SQL reads `OrgnCodig` from the Caso views (`S11/BCSFaturamento/Frames/EmissaoPreFaturaFA.pas:226-282`). `RCR.VW_PASTASHD`/`VW_PASTASDESPESA` take `b.OrgnCodig` from `RCR.PASTA` (ATU:5088, 4952). The "Escritório" field on that screen (`dblcbEscritorio`, EmissaoPreFaturaFA.pas:67, 531-532 → `VPIESCRITORIO`, ATU:7747) is only a **filter**. It does not choose the office.
2. `SSJR.FAT_PD_AGRUPACASOSPREFATURA` (ATU:7739) starts a **new pré-fatura whenever the office changes**: `(vliorgncodig <> reg.orgncodig) OR` (ATU:7967 for hourly, ATU:7997 for other fee types), then "--Nova Pré-Fatura … rcr.num_prefat_sq.nextval" (ATU:8025). So each pré-fatura has exactly one office. The office is stored on `SSJR.FAT_AGRUPACASOSPREFAT.orgncodig` (ATU:8058-8063).
3. `pdInserePastaTMP` copies it as `a.orgncodig` from `rcr.vw_pastas_prefat_fat` (OBJ:8644, 8693). That view takes `c.orgncodig` of the **billing (mother) Caso** of a grouping (ATU:4161, 4184).
4. `pdGeraPreFatura` writes `insert into rcr.pre_fatura(… moeda, orgncodig, …) select … a.moedafatu, a.orgncodig, …` and groups by `a.orgncodig` (OBJ:9372-9401, specifically 9384 and 9401).

So the office comes from the **Caso** (its billing office, `PASTA.ORGNCODIG`, defaulted from the Client). It is never chosen by the user at generation.

**Can it change in review?** No. On the pré-fatura operation screen the office combo is `Enabled = False` (`S11/BCSFaturamento/Frames/OperacaoPreFaturaFA.dfm:608-616`, `DataField = 'ORGNCODIG'`). Searching for `UPDATE RCR.PRE_FATURA` in the Delphi code finds no update of ORGNCODIG. The `dblcbEscritorio` in `OperacaoPreFaturaAltPreFaturaFA.pas:150-211` only picks an old invoice to copy its wording from.

**From pré-fatura to fatura/minuta**: the issue queue view `RCR.VW_FILA_IMPRESSAO_FAT_PREFAT` takes `A.ORGNCODIG` from `RCR.PRE_FATURA A` (ATU:3720, FROM at ATU:3769). Numbering then runs `SSJR.FAT_FN_NUMERACAOFATURA(tipo, vpiOrgncodig, …)` per office (ATU:10539-10841). Before issuing, the queue checks `fnEmiteFaturaEscritorio(orgncodig)` (`S11/BCSFaturamento/Frames/EmissaoFaturaSelecaoFA.pas:248`).

**Edge cases**
- With the preference `FATUCASOPROV = 'S'`, provisional Casos can be billed (`EmissaoPreFaturaFA.pas:1160-1161`: the `pascsituacaocadastro = 'D'` filter is only added when `FATUCASOPROV = 'N'`). Their `ORGNCODIG` can be null, so a null `PRE_FATURA.ORGNCODIG` is possible. Issuing the invoice would then fail on `FATURA.ORGNCODIG NOT NULL`. This is the only way the "may be null" case arises.
- Per-Payor office: `CAD_MULTIPAYER_PASTA.orgncodig` and `FATURA.ORGNCODIG_MULTIPAYER` (DDL).
- Invoices split across offices (rateio): `FATURA.ORGNCODIG_PRINC` (DDL) and `SSJR.FAT_PERCENTUAL_RATEIO_FATURA.ESCRITORIO`.

### LegalDesk 12
- `LDESK.FAT_PREFATURA.id_escritorio … constraint fat_PREFAT_escritorio_NN not null` (LDO1:11479). This is the mirror of SISJURI: `(select x.id_escritorio from ldesk.cad_escritorio x where x.codigo = to_char(a.orgncodig)) id_escritorio` from `RCR.PRE_FATURA` (S05:21445).
- The BackOffice Billing Rule has its own `CAD_REGRA_FATURAMENTO.ID_ESCRITORIO VARCHAR2(50)` (nullable, BO:4124).
- **Important for us:** `LDESK.CAD_CASO.ID_ESCRITORIO` is synced from **`RCR.PASTA.ESCRITORIO`** (the Caso's office, by its abbreviation): `… rcr.escritorio y where x.codigo = y.orgncodig and y.sigla = a.escritorio` (S05:5156). It does **not** come from `PASTA.ORGNCODIG`.

### Our code (PR #298 branch)
- `Prebill.BillingOfficeId` is `Guid?` (WT `src/Modules/Billing/Domain/Prebill.cs:117`). `PrebillDraft` has `BillingOfficeId = null` as an optional argument (WT `Domain/PrebillDraft.cs:39`).
- **It is never set at generation.** `EmissionGenerator` builds `new PrebillDraft(…)` without `BillingOfficeId` or `BillingAttorneyId` (WT `src/Modules/Billing/Application/Prebills/EmissionGenerator.cs:690-700`). `PrebillUnitRunner.cs:217` passes `draft.BillingOfficeId`, which is null. So on every generated Pre-bill, the first step of the fallback chain is null today.
- Fallback at issue: `IssueTerms.LoadAsync` (WT `Application/Invoices/IssueTerms.cs:52-58`) tries `prebill.BillingOfficeId`, then `ClientPaymentTermsService.BillingOfficeAsync` (the office of the Matter billed for fees in the FeesTo month, `Application/ClientPaymentTermsService.cs:52-62`), then `FirstSectionOfficeAsync`, else `no-billing-office`. In practice every issue therefore uses **`Matter.OfficeId`**.
- `Matter.OfficeId` is migrated from LD12 `CAD_CASO.ID_ESCRITORIO` (`src/Modules/Legal/Preload/ClientsAndMattersPreload.cs:572-629`), which is SISJURI's `PASTA.ESCRITORIO` (Caso office), **not** `PASTA.ORGNCODIG` (billing office). For a migrated firm where those differ, the fallback numbers the invoice in the wrong office's series, and the Parity Run would not catch it.
- The Billing Arrangement has **no billing office field yet**. `billing-arrangements.md` §1 lists `billingOffice | Escritório faturador | … | yes | Copied from the Client` (WT `docs/specs/billing-arrangements.md:20`), but `BillingArrangement.cs` has no office. The per-Payor override (`CAD_MULTIPAYER_PASTA.orgncodig`) is listed as "Not yet" (same spec, the SISJURI "as built" paragraph and :304).
- Pre-load: legacy Pre-bills are not migrated (ADR-0055 §6), so there is nothing to set there. `BillingArrangementsPreload.Sisjuri` does not read `PASTA.ORGNCODIG` (no `orgncodig` in `src/Modules/Billing/Preload/*` except the invoice-series and parity steps). Only `InvoiceSeriesPreload` maps ORGNCODIG to an office (`CAD_ESCRITORIO.CODIGO = ORGNCODIG`, `InvoiceSeriesPreload.cs:15-18`).
- The spec text that justifies the fallback (`docs/specs/invoices.md:281` §3.4.2 and :319) says "as LegalDesk 12 (`CAD_CASO.ID_ESCRITORIO`) and SISJURI (`PASTA.ORGNCODIG`) take the Caso's office". It treats those two as the same field. They are not (S05:5156).

### Recommendation Q1
The owner is right. In SISJURI the pré-fatura always carries one billing office. It comes from the billing Caso's `PASTA.ORGNCODIG` (required on every definitive Caso), is fixed at generation, splits pré-faturas by office, cannot be edited in review, and is what the fatura/minuta and its number use. Replace the fallback chain with **"the Pre-bill's billing office, required at generation"**:
1. Add `billingOffice` to the Billing Arrangement as BA §1 already specifies (required, copied from the Client). Freeze it into the Pre-bill at generation (`PrebillDraft.BillingOfficeId` / the snapshot). The Payor override (`CAD_MULTIPAYER_PASTA.orgncodig`) can follow.
2. Without it, the arrangement is incomplete: a Billing Issue or emission refusal at generation (as `fixed-fee-incomplete` does), not a refusal at issue. At issue, `no-billing-office` stays only as a defensive guard.
3. Pre-load: map `RCR.PASTA.ORGNCODIG` of the group's billing (mother) Caso to the arrangement's billing office via `CAD_ESCRITORIO.CODIGO = ORGNCODIG`, the same lookup `InvoiceSeriesPreload` uses. Where Casos in one group differ, raise a Data Issue in the style of `arrangement-member-differs`. Do **not** derive it from `Matter.OfficeId` (= `PASTA.ESCRITORIO`).
4. Smallest change inside PR #298 if the arrangement field must wait: set `BillingOfficeId` at generation from the current rule, so it is frozen and visible on the Pre-bill. State in the spec that `Matter.OfficeId` is the Caso office, not SISJURI's billing office, and fix the wording at invoices.md:281/319. Treat it as a known parity gap until the arrangement field and its Pre-load land.

---

## Q2. Expenses (despesas)

### SISJURI v11
**Same pré-fatura and same document by default.**
- `RCR.PRE_FATURA` carries both kinds: `VALOR_FAT_H`, `VALOR_FAT_D` ("Valor a ser Faturado de despesas"), `VALOR_FAT_D_TRIB` ("despesas tributáveis"), `HDA` ("H - Honorários / D - Despesas / A - Ambos"), `TEMHONORARIOS`/`TEMDESPESAS`, `DATAINI_D`/`DATAFIM_D`, `SEPARA_DESPESA` (DDL).
- `RCR.FATURA` likewise: `VALOR_FAT_H` and `VALOR_FAT_D NOT NULL` ("Valor de Despesas da Fatura"), `VALOR_FAT_D_TRIB`, `GROSSUP_DESP_TRIB`, `TXADM_DESP_TRIB` (DDL). `RCR.FATPASTA.VALOR_D`, `VALORD_FATURADO`, `VALOR_D_TRIB` (DDL). `RCR.FATURAMINUTA.VALOR_FAT_D` (DDL). Expenses link to the invoice and minuta through `SSJR.DESPESA_FATURA` (FATURA/ORGNCODIG and MINUTA/ORGNCODIG_MINUTA, DDL).
- So one minuta/fatura shows fees and expenses together. There is **no separate document type**: no nota de débito and no separate "fatura de despesas" table. The "recibo" is an optional extra print of the **same** invoice number (`pdGeraRecibo(… FieldByName('numero') …, FieldByName('orgncodig') …)`, `S11/BCSFaturamento/Units/uFaturamento.pas:1224-1230`).

**Separation by configuration**
- Caso flag `RCR.PASTA.SEPARA_DESP_PRE` ("indica se irá separa a despesa de honorários na emissão das pré-faturas", DDL). The views tag time rows `decode(a.separa_desp_pre,'S','AH','A')` (ATU:4535) and expense rows `decode(b.separa_desp_pre,'S','D','A')` (ATU:4965). The grouping starts a new pré-fatura when one is `AH` and the other `D` (ATU:7973-7976, 8003, 8014). The result is two pré-faturas (`PRE_FATURA.SEPARA_DESPESA = 'S'`, `TEMHONORARIOS = 'N'` on the expense one, OBJ:9389, 8643), and therefore two faturas/minutas.
- Expense grouping on another Caso: `PASTA.PASTADESPESA` (the "caso mãe" for expenses) means a different pré-fatura (ATU:8012-8013). We already map this as coverage on another arrangement.
- `PASTA.DESPESAS` 1 Mensal / 2 Acumular / 3 Não cobrar (DDL). `ENC_DESP` stops expense billing.

**Numbering**
- Same office series by default. Optional separate band per office by preference: `DIFNUMFATDESP` / `NUMINIFATDESP` for invoices that bill **only** expenses (`If (vpcDespesas = 'S') and (vpcHonorarios = 'N') Then --Faturas de Despesas`, ATU:10616, also ATU:10729, 10760). All three bands switched on is refused (ATU:10805).
- Minutas have **one series per office**, with no expense band (ATU:10809-10820).
- We already model this as the `expenses-only` Series Kind (invoices.md:217-218).

**Tax**
- "Taxable" expenses are those whose expense type is listed for the office as billed like fees: `SSJR.CAD_TPDESC_ESCRITORIO … A.ORGNCODIG = vpcOrgncodig AND A.TIPO_COBRANCA = vpcTpCobranca` with `'H'` (`SSJR.FAT_FN_VALORD_TRIB_REEM`, ATU:11126-11180, called with `'H'` at OBJ:279, ATU:1034). They go to `VALOR_FAT_D_TRIB`, can carry gross-up and admin fee, and sit in the taxable net: `(A.VALOR_FAT_H + A.VALOR_FAT_D_TRIB + A.GROSSUP_DESP_TRIB + A.TXADM_DESP_TRIB) - A.DESCONTO - B.IRRF - B.ISS …` (ATU:6426).
- NFS-e: issued when `VALOR_FAT_H + VALOR_FAT_D_TRIB > 0`. Reimbursed expenses alone trigger it only when the Client has `CLICNFDESPESA = 'S'` (`uFaturamento.pas:1571-1611`, at 1598-1603; `RCR.CLIENTE.CLICNFDESPESA` "Permite a emissão de notas fiscais para Despesa"). So reimbursed expenses stay outside the NFS-e and the ISS base by default.
- The legal basis for excluding reimbursements from the ISS base was not checked here. Per the project rule, cite primary legislation (LC 116/2003) and get Domain Expert sign-off in the expenses Spec.

### LegalDesk 12
- `FAT_PREFATURA.valor_despesas NOT NULL`, `PERMITE_DESP` "Indica se a pré-fatura pode possuir despesas", `DATA_REF_INI_DESP`/`FINAL_DESP` (LDO1:11469, 11490, 11495-11496). Expense lines are in `FAT_PREFATURA_DESPESA` (LDO1:12270). The invoice mirror `FAT_FATURA` carries `VALOR_DESPESAS` (invoices.md:663).
- BackOffice rule: `CAD_REGRA_FATURAMENTO.SEPARAR_HONOR_DESP … DEFAULT 'N'` (BO:4140), `COBRAR_DESPESA` (BO:4135).
- LD12 BackOffice's own new pré-fatura engine **also refuses expenses for now**: "Despesa, tabelado e honorário fixo ainda não são emitidos (recusa `TIPO_NAO_SUPORTADO`)" (BKO/10-estados-e-regras.md:70; BKO/12-decisoes.md:7). Its plan for the next slice: expense type class "(reembolsável ou tributável) é obrigatória"; "a pré de despesa separada respeita a flag da Regra" (BKO/12-decisoes.md:93).

### What our repo has
- Concepts: Item Kind `Expenses` in Billing Coverage, `BillingStop.Expenses`, `AppliesToExpenses` on discounts, `prebill_matter.expenses` / `prebill_totals.expenses` columns (WT `Domain/Prebill.cs:257`, `Domain/PrebillDraft.cs:82`, `Infrastructure/PrebillModel.cs:31,75,103`). The Pre-load maps SISJURI `PASTADESPESA`/`DESPESAS=3` to expense coverage (`BillingArrangementsPreload.Sisjuri.cs:685`).
- No expense entity exists (`src/Modules/TimeExpense/Domain` has no Expense). `EmissionGenerator` never fills `PrebillDraftSection.Expenses` (default `0m`). So the `expenses-not-supported` guard (WT `Application/Invoices/DraftInvoiceIssuer.cs:286-289`, `DraftInvoiceService.cs:315-318`) **cannot trigger today**. It is a defensive guard.
- `separateExpenses` is specified (`docs/specs/billing-arrangements.md:34`, "Bill expenses on a separate invoice", default no) but not built.
- Spec references: invoices.md:49 (expenses "with their Spec … `separateExpenses` splits fees and expenses into separate Invoices"), :107, :217-218 (expenses-only series), :285 (guard "until the expenses slice"), :348; prebill-review.md:74, 292, 341, §3.12 at :760-770; ebilling.md:102, 478; ADR-0037:64. GLOSSARY.md:528, 532, 536, 608, 644.
- **Plan:** `docs/PLAN.en.md` names expenses only as part of the Time & expense module (line 66, and :93 "Time & expense | Timesheet, expenses, advances") and under MVP billing in general (:94). No "expenses slice" is scheduled anywhere: not in PLAN.en.md, and not in the owner's billing baseline of 2026-11-30 (steps 1-7: rates, pre-bills, types, batches, minuta→invoice, NFS-e, boleto). No `docs/specs/expenses*.md` exists.

### Recommendation Q2
- **Keep the guard in PR #298.** It is correct and costs nothing, because no Pre-bill can carry expenses until expenses exist. Nothing to change in the PR beyond wording.
- When expenses arrive, follow SISJURI: expenses ride the **same** Pre-bill and the **same** Draft Invoice/Invoice by default. They are split into a separate Pre-bill (hence a separate document) only when `separateExpenses` is on (SISJURI `PASTA.SEPARA_DESP_PRE`, LD12 `SEPARAR_HONOR_DESP`) or when the expense coverage sits on another arrangement (SISJURI `PASTADESPESA`). There is no separate document type. An expense-only Invoice takes the `expenses-only` series where the office has one; Draft Invoices keep one series per office. The current spec design (invoices.md:49, 107, 217-218) already matches this.
- Tax: model a per-office expense type class "reimbursable / taxable" (SISJURI `CAD_TPDESC_ESCRITORIO.TIPO_COBRANCA='H'`; LD12 BackOffice makes the class required). Taxable expenses join the fees in the NFS-e and ISS base. Reimbursed expenses stay out unless the Client opts in (`CLICNFDESPESA`). This needs the expenses Spec with primary-legislation citations and Domain Expert approval.
- **Plan gap to raise with the owner:** the expenses slice (expense entry in Time & Expense, Pre-load of `RCR.DESPESA`/`DESPESA_FATURA`, Pre-bill lines, review actions, taxable/reimbursable) is not in the PLAN or the billing baseline. Every SISJURI invoice has `VALOR_FAT_D`, and the Parity Run and a Juritis Cutover will need it. It should be scheduled, probably right after M5 and before or with M6 (NFS-e), since it changes the NFS-e base.
