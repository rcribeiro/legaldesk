# Batch Pre-bill generation in the legacy solution

Research for ADR-0047 and `docs/specs/prebill-batches.md`. It answers: how SISJURI v11 and LegalDesk 12 generate many Pre-bills at once, which filters the operator has, how an error stops the run, and what makes it slow or hard to follow. Done 2026-11-29 from code, DDL and docs only. No database was opened and no customer data was read.

**Source keys:**

| Key | Path |
|---|---|
| EPF | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Frames/EmissaoPreFaturaFA.pas` (the emission frame; line numbers of the file read as UTF-8) |
| EPFD | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Frames/EmissaoPreFaturaFA.dfm` (its form) |
| EPFF | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Forms/EmissaoPreFaturaF.pas` (the window that hosts the frame) |
| PRI | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Forms/PrincipalF.dfm` (main menu) |
| OPF | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Forms/OperacaoPreFaturaF.dfm` ("Operação em Pré-Fatura") |
| UFAT | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Units/uFaturamento.pas` |
| OBJ | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql` |
| ATU | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql` |
| CLI | `/mnt/e/Projetos/sisjuriv11/BCSCadastro/Frames/ClienteFA.dfm` |
| R01 | `/mnt/e/Projetos/_trunk/LegalDesk/.ia/BackOffice/receitas/01-emitir-pre.md` |
| BER | `/mnt/e/Projetos/_trunk/LegalDesk/.ia/BackOffice/10-estados-e-regras.md` |
| BDE | `/mnt/e/Projetos/_trunk/LegalDesk/.ia/BackOffice/12-decisoes.md` |
| BPE | `/mnt/e/Projetos/_trunk/LegalDesk/.ia/BackOffice/03-permissoes.md` |
| BO | `/mnt/e/Projetos/_trunk/LegalDesk/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql` |
| CTR | `/mnt/e/Projetos/_trunk/LegalDesk/WebAPI/MotorFaturamento/ContratoPreFaturaV1.cs` |
| CON | `/mnt/e/Projetos/_trunk/LegalDesk/WebAPI/Controllers/EmissaoPreFaturaBkoController.cs` |
| FIL | `/mnt/e/Projetos/_trunk/LegalDesk/ServiceFatFin/Filas.cs` |
| OPFP | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Forms/OperacaoPreFaturaF.pas` |
| VW | `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql` lines 4520-5127 (`RCR.VW_PASTASTIMESHEET`, `VW_PASTASLANCTABELADO`, `VW_PASTASDESPESA`, `VW_PASTASHD`), cited as ATU:line |
| GRP | the same file, `SSJR.FAT_PD_AGRUPACASOSPREFATURA`, ATU:7739-8100 |
| COR | the same file, `SSJR.FAT_CORRECAOCASOMISTO`, ATU:11066-11118 |
| CVC | `/mnt/e/Projetos/sisjuriv11/BCSCadastro/Frames/CasoCondicoesTipoFatFA.dfm:150-270` (fixed-fee terms: periodicities, "Atualizar por") and `CasoVencCondCobFA.pas:545-600` (corrected instalment value) |

## 1. Summary

- **Two SISJURI screens make one workflow.** The batch is started in **Pré-Faturamento › Emissão** ("Emissão de Pré-Fatura", PRI:165-168, EPFF, EPF). The resulting Pre-bills are then worked in **Pré-Faturamento › Operação** ("Operação em Pré-Fatura", PRI:169-172, OPF:7), which lists existing Pre-bills by status (0-10), Client, Caso, reviewed flag and reviewer (OPF:419-614) and offers review, changes, new entries, history and draft emission. Billing operators call the whole workflow "operações em pré-fatura"; the batch itself is the Emissão screen.
- **SISJURI runs the batch inside the operator's desktop session**, one Pre-bill at a time, ordered by billing partner then Client (EPF:396-818). The screen is blocked until it ends. Progress is shown **per Client only** ("Pré-Fatura n de m" resets for every Client, EPF:452-454, 568-571, 597-601); there is no total and no time estimate.
- **Any error stops the batch and waits for a person.** An Oracle error on one Pre-bill opens a modal dialog with the Client and the message, then asks "Deseja continuar gerando o relatório?" (EPF:705-731). Until someone answers, nothing else is generated. Answering "No" ends the run and optionally stores a resume point (§4).
- **Each Pre-bill is its own transaction.** The frame opens no transaction (no `StartTransaction` or `Commit` in EPF) and `SSJR.FAT_FATURAMENTO` has no `COMMIT` (OBJ:6810-9700), so each `FAT_PD_EXECUTAPREFAT` call (EPF:629-695, OBJ:4205-4251) is committed by dbExpress's auto-commit. Pre-bills generated before an error stay.
- **LegalDesk 12 BackOffice already moved to batches per Regra, idempotent, queued and with a problem list** (R01, BER:68-75), but its engine runs behind an HTTPS service whose code is not in `_trunk` (`WebAPI/MotorFaturamento/TransporteMotorFaturamentoHttps.cs`), its queued mode is off by default (BDE:32), and its screen is an echo that emits nothing (R01:110-117).

## 2. SISJURI v11: every filter of "Emissão de Pré-Fatura" (re-verified 2026-11-29)

Re-read in full on 2026-11-29 because the product owner asked whether every filter was captured: the form (EPFD, 831 lines), the frame (EPF, 1,670 lines), the window (EPFF), its data module (`DMs/EmissaoPreFaturaDM.pas/.dfm`: a placeholder query ending in `AND 1=2`, never used for the selection), the views the selection reads (VW), the grouping procedure (GRP), the emission procedures (OBJ) and "Operação em Pré-Fatura" (OPF, OPFP). `Frames/EmissaoPreFatFA.pas/.dfm` and `Frames/EmissaoPreFat.dfm` are **not in the project** (`BCSFaturamento.dpr:216-286` lists only `EmissaoPreFaturaFA`): dead code, ignored. No control is created or hidden at run time, except the extra initial status "7 - Em Revisão" (EPFF:79-80). The "Platform" column points to `docs/specs/prebill-batches.md` ("Spec").

**How a control becomes SQL.** Three queries read the controls:

1. the **partner list**: `RCR.PASTA` joined to the Client, plus `fnMontaFiltroPreFaturaCaso('ST')` (EPF:399-411);
2. the **Client list** of each partner: the same, plus Tipo de Fechamento (EPF:425-440);
3. the **selection**: `rcr.vw_pastashd` (one row per pending item and Caso) with `fnMontaFiltroPreFaturaH` (fees), `fnMontaFiltroPreFaturaD` (expenses) and `fnMontaFiltroPreFaturaCaso('SA')` (shared), a `UNION ALL` of the two kinds (EPF:226-285). Its text goes to `FAT_PD_AGRUPACASOSPREFATURA`, which opens it with that partner's and Client's bind values (GRP:7789-7887) and groups the rows into Pre-bills.

Kind-specific filters (period, billing method, expense types, Tipo de Fechamento, "not on a Pre-bill", provisional Casos) live in the H and D functions; the others in the shared Caso function. Lists 1 and 2 read every Caso, not only pending items, so the loop also visits partners and Clients with nothing to bill.

### 2.1 Controls

| # | Control (EPFD line) | Label the user sees | Meaning | SQL effect | Platform |
|---|---|---|---|---|---|
| 1 | `chbHonorario` :208, in group `gpHonorarios` :193 | Honorários (group "Honorários (Time Sheet e Lanc. Tabelado)") | Bill fees: time entries **and** flat-fee services | Adds the fees branch, `HD = 'H'` (EPF:231-258, 1155-1159). Default on (EPFF:72). Fees or expenses required (EPF:160-164) | Item Kinds *Fees* and *Flat-fee services* (Spec §3.1) |
| 2 | `dtpDataInicialHonorario` :217, `dtpDataFinalHonorario` :238 | Data Inicial. / Data Final | Fees period | `(Data between :ini and :fim or saldolimite = 'S')` (EPF:1157-1158): rows of an invoice cap with a balance ignore the period. Defaults 01/07/1900 to today (EPFF:74-75), i.e. everything pending. The end date also bounds the missing-rate check (EPF:1397, 1440) and the base-value correction (OBJ:8560) | Period per Item Kind, "up to" required, relative in a Batch Filter; Flat-fee services use the fees period unless set (Spec §3.1) |
| 3 | `chbDespesas` :183 | Despesas | Bill expenses | Adds the expenses branch, `HD = 'D'` (EPF:263-279, 1228-1229). **Default on** (EPFF:73) | Item Kind *Expenses*, default on (**the design had it off; corrected**) |
| 4 | `dtpDataInicialDespesa` :159, `dtpDataFinalDespesa` :171 | Data Inicial / Data Final (Despesas) | Expenses period | `Data between` (EPF:1228), no cap exception. Same defaults (EPFF:76-77) | Period per Item Kind |
| 5 | `chkHora` :101 (checked, :107), in `gbSomenteConferencia` :94 "Tipo de Cobrança de Honorários" | Hora | Casos billed by the hour | Fees: `tpcobhora = 'S' OR LANCTAB IS NOT NULL` (EPF:1186-1188), so **flat-fee services always come along**; expenses: `tpcobhora = 'S'` (EPF:1245-1246). Combinations with Fixo and Não Cobrar: EPF:1174-1185, 1233-1244 | Billing method criterion, over the arrangement's Fee Type method; flat-fee services are an Item Kind, never a method (Spec §3.2) |
| 6 | `chkFixo` :111 | Fixo | Casos with a fixed fee (fixed, Misto, Valor mínimo) | `tpcobfixo = 'S'` (EPF:1184-1185, 1243-1244); with Hora or Não Cobrar also `OR LANCTAB IS NOT NULL` | Billing method: fixed instalments, mixed, minimum value |
| 7 | `chkNaoCobrar` :119 | Não Cobrar | Casos marked not to bill | Fees: compares `tpcobncobrar` with `'S'` only in a check run, otherwise with `'X'`, which matches nothing (EPF:1163-1171): alone, it selects no fees in a real run. Expenses: always `tpcobncobrar = 'S'` (EPF:1241-1242) (**Suspect S1**). Nothing ticked: fees default to hourly (EPF:1186-1188), expenses are not filtered by method | Billing method *No charge*, offered only with Check only (Spec §3.2) |
| 8 | `chbConferencia` :128 | Somente Conferência | Check run: groups and prints, creates nothing | `TIPO = 1` (EPF:636-639); `CONFERENCIA = 'S'` to the grouping, which keeps child Casos with their mother (EPF:479-482, GRP:7986-7988); lifts the provisional-Caso, overall-cap and "not on a Pre-bill" filters (EPF:255, 1160, 1190, 1230, 1248); with `RELCONFIGUALPREFAT = 'N'` it reports per child Caso (`Pasta_filha`, EPF:241-244, 268-271) | *Check only* (Spec §8), now also with a per-Matter breakdown (**added**) |
| 9 | `dblcbRespFatu` :310 (lookup: lawyers with `REVISOR = 'S'` or `SOCIO = 'S'`, :324-328) | Sócio Responsável | The Caso's billing partner | `SOCIO_RESPONSAVEL = :SOCIO_RESPONSAVEL` in lists 1-2 (EPF:848-849); each pass binds the partner in the selection (EPF:856, 503) | *Billing attorney*, multi |
| 10 | `edpsqExcetoSocios` :542 (lookup EPFF:66-70) | Exceto Sócios | Leave these partners out | `SOCIO_RESPONSAVEL NOT IN ('a','b')` (EPF:897-916) | *Except billing attorneys* |
| 11 | `rdgSituacaoSocio` :563 (Todos, :570) | Situação dos Sócios: Todos / Ativos / Inativos | Partner still at the firm, or gone | `SOCIO_RESPONSAVEL IN (SELECT COD_ADVG FROM RCR.ADVOGADO WHERE DATA_SAIDA IS [NOT] NULL)` (EPF:918-924) | *Billing attorney status*: active or inactive Professional |
| 12 | `dblcbCliente` :402 | Cliente | One Client | `COD_CLIENTE = :COD_CLIENTE` (EPF:851-852); also scopes the Caso lookup (EPF:1361-1370) and the missing-rate check (EPF:1405-1409) | *Client*, multi |
| 13 | `edpsqExcetoClientes` :470 (lookup EPFF:60-64) | Exceto Clientes | Leave these Clients out | `COD_CLIENTE NOT IN (...)` (EPF:888-889); digits and commas only (EPF:1277-1283) | *Except Clients* |
| 14 | `dblcbGrupoEmpresa` :629 | Grupo de Empresa | The Client's company group | `GRENCODIGO = n` (EPF:885-886), the Client's column (VW, ATU:4541) | *Corporate group* |
| 15 | `dblcbTipoFechamento` :577 | Tipo de Fechamento | The Client's billing cycle | `SSJR.CAD_FN_TIPOFECHAMENTO(COD_CLIENTE) = n` in both selection branches (EPF:1193-1194, 1254-1255) and the Client list (EPF:434-435), not in the partner list | *Billing cycle* (the arrangement's `closingType`; SISJURI keeps it per Client) |
| 16 | `edpsqCaso` :454 (lookup EPFF:54-58) | Caso (one, or a comma list; typing needs a Client first, EPF:341-354) | Casos **and the billing groups they belong to** | One: `nvl(contrato,pasta) = :VPICASO or PASTADESPESA = :VPICASODESP or PASTAAGRUPATABELADO = :VPICASOTAB`, by the kinds ticked (EPF:875-883); a list: the same with `IN` (EPF:866-874). Group Casos come from `fnRetornaPastaAgrupamento` (EPF:960-1037), which fails without a Client when the number is ambiguous (EPF:142-158). With a Caso, there is no resume prompt (EPF:380) and any error ends the run (EPF:712, 729-737) | *Matter*: "Regras que contêm o caso" |
| 17 | `dblcbMoeda` :349 (currencies with `SISTEMA IN ('A','F')`, :363-366) | Moeda | The Caso's billing currency | `MOEDA = :VPCMOEDA` (EPF:860-861) | *Billing Currency*, multi, with "Real (R$)" / "Outras moedas" |
| 18 | `dblcbTipoHonorario` :265 | Tipo de Honorário | The Caso's fee type | `ID_TIPOHONORARIO = :VPITIPOHONORARIO` (EPF:863-864) | *Fee Type*, multi |
| 19 | `dblcbEscritorio` :482 | Escritorio | Billing office | `ORGNCODIG = :VPIESCRITORIO` (EPF:891-892) | *Billing office* |
| 20 | `chkLitisconsorcio` :533 | Litisconsórcio | Casos whose fees are split among co-party payors | `LITISCONSORCIO = 'S'` (EPF:894-895) | *Multiple Payors* |
| 21 | `edtPesqTipoDespesa` :518 (active types, :526) | Tipo de Despesa | Bill only these expense types | `TIPODESP IN (...)` in the expenses selection (EPF:1251-1252) **and** per item through `SSJR.FAT_TEMP_TIPO_DESPESA`, keyed by user (EPF:221-223, 311-313, 1607-1657; OBJ:7170-7215, 8266) | *Expense types* |
| 22 | `chbTudoPendente` :340 | Emitir Tudo Pendente | "Everything pending" | Not a filter: clears **and disables** partner, Client, currency, fee type, office, cycle and group; clears (still enabled) except-Clients, except-partners, partner status and Litisconsórcio; **keeps** Caso, expense types, kinds, periods and billing methods (EPF:1103-1128) (**Suspect S2**) | *All pending*: clears every criterion, Matter and expense types included, and confirms with the count |
| 23 | `chbApagarPreFat` :658 (**checked by default**, :664) | Apagar / Substituir Pré-Faturas existentes neste (s) caso (s) | Cancel the Casos' open Pre-bills and bill their items again | `VPCAPAGAPREFATANT` (EPF:665-668). Lifts `NUMEROPREFAT IS NULL` (EPF:1190, 1248). Cancels (status 6) Pre-bills of the same kinds and grouping whose period overlaps, in statuses **1 Análise, 3 Alterada, 8 Revisada, 9 Revisada com restrições**, and **4** only with preference `APAGAPREDEFINITIVA` and no live draft; **never 7 Em Revisão** (OBJ:7704-7745, 7818-7866) | **Not offered** (decided 2026-11-29, Spec §3.3) |
| 24 | `chbApagarMinuta` :692 | Apagar / Substituir Minutas existentes neste (s) caso (s) | Cancel the Casos' drafts and their Pre-bills | `VPCAPAGAMINUTAANT` (EPF:669-672). Cancels drafts `P` (and `A` with `APAGAPREDEFINITIVA`) and sets their Pre-bills in 2 or 5 (and 4) to 0 (OBJ:7747-7810, 7868-7930) | **Not offered** (decided) |
| 25 | `cbSituacao` :668 (1 Análise, :677) | Situação da Pré-Fatura: 1 - Análise / 2 - Marcado p/ Emitir Minuta / 4 - Marcado p/ Emitir Fatura (+ 7 - Em Revisão with `INTEGRACAOLEGALDESK`, EPFF:79-80) | Status the new Pre-bills start in | `VPISITUACAOPREFAT` (EPF:675-694) | *Initial status*: Em revisão / Encaminhada para minuta / Encaminhada para faturar; the last two need `prebill-batches.skip-review` (decided, Spec §3.3) |
| 26 | `chbAtualizaValorBase` :700 | Corrigir Valor Base do (s) Caso (s) Misto (s) \ Mínimo (s) | Re-correct the fixed amount of Casos with **both** hourly and fixed flags (Misto, Valor mínimo) | `VPCCORRIGEVALORBASE` (EPF:698-701). Before the Pre-bill, for each such Caso with a correction index or conversion table, `fat_correcaocasomisto` (COR) corrects `VALORBASE` from `DATA_BASE` to the last open instalment's end (or the reference period end, the fees end date, or today) by index with the **correction periodicity in months** `PERCORRECAO` ("Periodicidade (meses) – Correção", CVC), or by conversion table, and writes it to `PASTA.VALORATUALIZADO` (OBJ:8546-8582); the next fixed instalment bills that value (OBJ:11669-11696) | **Automatic, never an option** (decided, Spec §3.6) |
| 27 | `dblcbTipoRelatorio` :55 | Tipo de Relatório | Override every Pre-bill's report template | To the grouping (EPF:475-478): with an override, Casos with different templates may share a Pre-bill (GRP:7961, 7991); used for each report (EPF:617-620, 673) | *Invoice template* option (one arrangement = one Pre-bill, so grouping is unaffected) |
| 28 | `cbResultado` :26 | Resultado: Impressora, Tela, Exportar - PDF / Word / Excel / RTF, Nenhum, Processamento Lote | Print or export each Pre-bill as it is generated | File dialog for exports (EPF:288-293); "Processamento Lote" asks for a folder and writes one sub-folder per partner (EPF:166-186, 757-758, 1372-1378); canceled or zero Pre-bills are not printed (EPF:742-747) | *PDF package* after the batch (ZIP per billing attorney); printer, screen, Word, Excel and RTF not supported: the web shows and downloads each Pre-bill |
| 29 | `chkObservacao` :18 | Não Imprimir Observação dos Casos no Relatório | Report option | Passed to the report (EPF:764) | *PDF package* option "Omitir observações dos casos" (**added**) |
| 30 | `spdCancelar` :740 | Cancelar | Stop the run | Flag read before the next Pre-bill (EPF:603, 785-793, 1096-1101) | *Cancel* (Spec §5) |

### 2.2 Selection rules that are not controls

Built into the views (VW) or applied by the frame whatever the operator chooses. They decide **what is billable**, not **which arrangements an operator takes**, so they belong to the Pre-bill emission Spec and the billing-method Specs, not to a Batch Filter.

| Rule | Where | Platform |
|---|---|---|
| Fees or expenses closed on the Caso are left out (`ENC_HONOR = 'N'`, `ENC_DESP = 'N'`) | ATU:4545, 4593-4594, 4974, 5019-5020 | Matter state from `IMatterDirectory` (closed, time entries blocked); emission Spec |
| Only billable, unbilled items (`cobrar = 'S'`, `situacao = 'N'`) | ATU:4548-4549, 4973-4976 | Item status (time entries, expenses) |
| An activity marked not billable for the Caso (`SSJR.CAD_PASTA_TIPOATIV`) is left out, unless preference `VINCTSATIVNCPREFAT` attaches it to the Pre-bill | ATU:4551-4561 | Emission Spec (LegalDesk 12's `timesheet.naoCobraveis`, R01) |
| Expense types blocked for the Caso or the Client (`CAD_PASTA_TIPODESP`, `CAD_CLI_TIPODESP`) are left out | ATU:4978-4991 | Emission Spec |
| The Caso bills expenses (`DESPESAS = 1`) or flat-fee services (`COBRARTABELADO = 1`); a flat-fee service must be concluded (`CONCLUIDO = 'S'`) | ATU:4972, 4881-4884 | Billing Coverage (`billing-arrangements.md` §8: not covered when `DESPESAS = 3` / `COBRARTABELADO = 2`) |
| Valor mínimo: the contract offers itself when its reference period ends in the fees period, and only entries inside that period count | ATU:4665-4691, 4721, 4774 | `billing-arrangements.md` §4.2 |
| Invoice cap with a balance (`saldolimite = 'S'`) is offered whatever the period | ATU:4797-4854; EPF:1157-1158 | `hourlyInvoiceCap`, emission Spec |
| Items already on a Pre-bill are left out (`NUMEROPREFAT IS NULL`), unless "Apagar/Substituir" or a check run | EPF:1190-1191, 1248-1249 | Always: an item on an open Pre-bill is never selected (decision 1) |
| Provisional Casos are left out (`pascsituacaocadastro = 'D'`) unless preference `FATUCASOPROV` or a check run | EPF:1160-1161, 1230-1231 | No provisional Matter state in the platform (`client-matter-mapping.md` Q2): not supported |
| A Caso whose overall cap is used up is left out, unless preference `EMIPREFATLIMTOTALEXCEDIDO` or a check run | EPF:255-257 | `hourlyOverallCap`, emission Spec |
| Missing-rate pre-check (dialog "Existem categorias não cadastradas…", report on "No") when Hora and Honorários are ticked | EPF:295-301, 1380-1455 | Check only and Billing Issue `missing-rate` |

### 2.3 Preferences read by the emission

| Preference | Effect | Where |
|---|---|---|
| `FATUCASOPROV` | Bill provisional Casos | EPF:1160, 1230 |
| `EMIPREFATLIMTOTALEXCEDIDO` | Bill Casos whose overall cap is used up | EPF:255; OBJ:7628 |
| `RELCONFIGUALPREFAT` | Check run per child Caso or per Pre-bill | EPF:241, 268; OBJ:7628 |
| `VINCTSATIVNCPREFAT` | Attach non-billable activities to the Pre-bill | ATU:4540, 4560 |
| `APAGAPREDEFINITIVA` | "Apagar/Substituir" also cancels Pre-bills in 4 and approved drafts | OBJ:7628-7629, 7724, 7756 |
| `INTEGRACAOLEGALDESK` | Offers initial status 7 Em Revisão | EPFF:79-80; EPF:685-689 |
| `INTEGRACAOPROTHEUS`, `INT_DESPESAS_PROTHEUS` | Send expenses to Protheus; cancel the Pre-bill if that fails | EPF:750-771 |
| `DIRPADPRELOTE` | Default folder of "Processamento Lote" | EPF:169 |
| `DTCONVTABELADO`, `CALCVLTSPREFAT`, `VINCTSFATFIXO` | Amount rules (flat-fee conversion date, time value, time on fixed fees) | ATU:4867; OBJ:7628 |

### 2.4 Suspects found while re-reading

- **S1.** "Não Cobrar" in a real run selects no fees but does select the expenses of "não cobrar" Casos (EPF:1163-1171 vs 1241-1242). The platform offers "No charge" only with Check only.
- **S2.** "Emitir Tudo Pendente" keeps the Caso and expense-type filters and leaves except-lists enabled (EPF:1103-1128), so "everything" can silently be one Caso. The platform clears every criterion.
- **S3.** The missing-rate pre-check filters by partner, Client, group and Caso only (EPF:1395-1438), not by currency, fee type, office, cycle or except-lists, so it warns about Casos the run will not bill. The platform's Check only uses the batch's own filter.
- **S4.** "Apagar / Substituir Pré-Faturas" is **on by default** (EPFD:664; LegalDesk 12's screen also starts both replace options on, R01) and cancels Pre-bills already **reviewed** (8, 9), losing the review. Decision 1 removes the option.
- **S5.** "Hora" also means "and every flat-fee service" (EPF:1188); "Fixo" alone does not. The platform keeps Item Kinds and billing methods separate.

### 2.5 "Operação em Pré-Fatura" and the other screens

"Operação em Pré-Fatura" (OPF, OPFP) **does not generate**: it lists existing Pre-bills and acts on the ones selected.

| Control (OPF line) | Label | SQL (OPFP) |
|---|---|---|
| `grbSituacao` :419, eleven check boxes :427-524 | Situação: 0 Minuta Cancelada, 1 Análise (default), 2 Marcado p/ Emitir Minuta, 3 Pré-Fatura Alterada, 4 Marcado p/ Emitir Fatura, 5 Minuta Emitida, 6 Pré-Fatura Substituída, 7 Em Revisão, 8 Revisada, 9 Revisada com Restrições, 10 Revisão Canc. pelo Fat. (7-10 only with `INTEGRACAOLEGALDESK`, OPFP:234-269) | `A.SITUACAO IN (...)` (OPFP:322) |
| `edpsqCliente` :536 | Cliente (list) | `A.COD_CLIENTE IN (...)` (OPFP:325-326) |
| `edpsqCaso` :559 | Caso (list) | Pre-bills with one of these Casos (OPFP:323-324) |
| `rgCasoRevisado` :581 | Caso Revisado: Sim / Não / Todos | Pre-bills with a Caso reviewed or not (OPFP:328-331) |
| `edpsqRevisor` :595 | Revisor | Pre-bills with a Caso of these reviewers (OPFP:332-333) |

Actions on the selected Pre-bills (`pdAlteraSitPreFatura`, UFAT:3673-3700): **Executar** marks 1, 5, 8, 9 for invoice (4), or queues a status-2 Pre-bill for draft printing (OPFP:630-656); **Incluir** marks 1, 5, 8, 9 for draft (2) (OPFP:660-686); **Excluir** cancels (0), asking to cancel live drafts first (OPFP:577-628); **Desfazer** returns 2 or 4 to 1; **Retornar para Análise** returns 8, 9 to 1 (OPFP:1706-1711); **Retirar Caso** regenerates one Pre-bill without a Caso (`fnRefazPreFat`, `BCSFaturamento/Units/uFuncoesOperacaoPreFatura.pas:489`).

What reaches the batch: the statuses set here decide what "Apagar/Substituir" cancels (row 23-24), and the draft and invoice emissions (menus Minutas › Emissão, Faturamento › Emissão, PRI:184-202) take Pre-bills in 2 and 4. Re-emission is one Pre-bill at a time. In the platform these are the Pre-bill list's bulk actions (Pre-bill review Spec), not Batch Filters; a batch never changes an existing Pre-bill (decision 1).

Other screens: **Pré-Faturamento › Impressão Lote** (PRI:173-176, `Frames/PreProcessamentoLoteFA.pas:33-63`) prints every PDF in the folder tree a "Processamento Lote" run wrote; it has no filter. Platform: the PDF package.

### 2.6 What a "minuta" is

A **minuta** (`RCR.FATURAMINUTA`) is SISJURI's **draft invoice**: the invoice already laid out with its number, due date, taxes withheld (IRRF, PIS, Cofins, CSLL, ISS) and net amount (columns of `Forms/OperacaoMinutaF.dfm:31-170`), sent to the Client for approval **before** the real invoice is issued. A Pre-bill marked "2 - Marcado p/ Emitir Minuta" goes to **Minutas › Emissão** (PRI:184-195); the draft is then **P** pending, **A** approved for billing ("Minuta(s) Aprovada(s) para Faturamento", `OperacaoMinutaF.pas:751-775`), **F** billed or **C** canceled (`OperacaoMinutaF.pas:919-933`); the Pre-bill shows "5 - Minuta Emitida". A Pre-bill marked "4 - Marcado p/ Emitir Fatura" skips the draft and goes straight to invoice emission. LegalDesk 12 BackOffice calls the same steps `EM` (encaminhada para emitir minuta) and `ME` (minutas emitidas) (BER:13-14) and lets an arrangement require it (`MINUTA_OBRIGATORIA`, `PRAZO_APROVACAO_MINUTA`). Glossary: **Draft Invoice** (pt-BR *Minuta*), proposed with this research.

## 3. SISJURI v11: the emission loop

1. **Checks before start** (EPF:131-326): fees or expenses ticked; the export folder; and a **pre-check of missing rates**: `SSJR.FAT_VW_CATEG_NAOCAD_TAB_HONOR` lists Categories with no rate in the Caso's rate table (EPF:1380-1455). If any, a dialog asks "Existem categorias não cadastradas na Tabela de Honorários. Deseja continuar assim mesmo?" (EPF:295-301); "No" opens a report of them.
2. **Resume prompt** (EPF:377-394): if `RCR.PRE_FATURA_ERRO` holds a row whose `SQL` column equals the **text of the selection SQL**, it offers "Deseja continuar a gerar pré-faturas a partir do cliente X caso Y?". The resume point is keyed by the SQL string, so any change of filter or date loses it (EPF:1285-1356).
3. **Loop per billing partner** (EPF:398-818), then **per Client** of that partner (EPF:424-805).
4. **Grouping per Client** (EPF:460-541): `SSJR.FAT_PD_AGRUPACASOSPREFATURA` (ATU:7739) reads the selection and writes `ssjr.fat_agrupacasosprefat`, keyed by **user**, Client and partner: Casos with the same report, languages, currency, partner, fee flags, office, payment method, account, payors, multipayer, gross-up, expense separation, contract and grouping share one Pre-bill number (`AGRUPAR`; `docs/legacy/billing-arrangements-research.md` §4.3). The ORDER BY of the selection lists those keys (EPF:281-285).
5. **Generation per Pre-bill** (EPF:575-797): for each Pre-bill number, `SSJR.FAT_PD_EXECUTAPREFAT` (OBJ:4205-4251) fills temporary tables (`InsereTabelaTemp`) and builds the Pre-bill (`pdGeraPreFatura`, OBJ:9191), then the frame prints or exports it (`pdGeraRelatorioPreFat`, UFAT:3122) and clears the temporary rows (`pdApagaTabTempPreFat`, UFAT:2718).
6. **Cancel** (EPF:1096-1101): a button sets a flag that is read before the next Pre-bill (EPF:603); temporary rows are cleared and the run ends.
7. **End**: "O processamento foi realizado com sucesso!" (EPF:828), even when Pre-bills were left out.

**How an error aborts the batch.** Blocking conditions raise Oracle errors inside the procedures (two rate-table currencies, OBJ:8255; discount above fees, trigger `TBI_MINUTA_VALIDA_VALORES`; see `billing-arrangements-research.md` §4.8). The frame catches it per Pre-bill and stops on a modal dialog (EPF:705-731). With a Caso filter it ends at once; otherwise the operator chooses to continue, or to stop and save a resume point. Casos above their cap are silently left out (OBJ:9624-9625; EPF:255-257).

**Concurrency and locks.** The working tables are keyed by user (`COD_USUARIO`, EPF:552-557, 584-590), so two operators can run batches at the same time, but the **same user in two windows** would clear each other's rows. Nothing stops two operators from selecting the same Casos: the second run finds the items already on a Pre-bill (`NUMEROPREFAT IS NULL`) or, with "Apagar/Substituir", cancels the first operator's Pre-bills.

**Performance tricks.** Set-based PL/SQL per Client (one grouping call, one generation call per Pre-bill); a view that pre-joins the Casos with pending items (`rcr.vw_pastashd`); temporary tables per user instead of client-side loops. **Limits:** strictly sequential; a dialog on any error; report rendering inside the loop; the desktop client must stay open and connected for the whole run.

**Logging.** No run log. The only trace is the Pre-bills themselves and, if the operator asked, the single resume row in `RCR.PRE_FATURA_ERRO`.

## 4. LegalDesk 12

### 4.1 LegalDesk 12 with SISJURI

The classic LegalDesk 12 does not generate Pre-bills: it reviews those SISJURI generated and calls the same procedure to redo one (`FAT_PD_EXECUTAPREFAT` parameter `vpcConclusaoRevisaoLD`, OBJ:4215).

### 4.2 LegalDesk 12 BackOffice ("Pré-fatura nova")

- **Where.** BackOffice "Resumo de pendências", button "Novo", a modal in steps (types and periods, filters, status), then "Emitir" (R01:5-6).
- **Batch per Regra.** The request selects **Regras de Faturamento**, not Casos: a Caso filter selects every Regra that contains it and emits all of that Regra's Casos ("Regras que contêm o caso"); each Regra gives one Pre-bill (BER:68; BDE:26; R01:49).
- **Filters** (R01:37-55; CTR:1353-1362, 1415): Client (one, or a list with "emitir tudo pendente"), fee period (required), expense and flat-fee periods (carried but not yet used), Caso, Regra, partner of the Regra (`socioRegraId`), office, billing cycle (`tipoFechamentoId`), currency, fee type, company group, except Clients, except partners. Expense type is not in the body yet. Lists of Clients, Casos, Regras, partners, offices and cycles only with "emitir tudo pendente".
- **Options** (R01:43-57): item kinds (only billable time works today; flat fees, fixed fees and expenses are refused, `TIPO_NAO_SUPORTADO`), initial status (`P` in review; `EF`/`EM` only with a capability switch), replace Pre-bills or drafts (refused, `SUBSTITUICAO_NAO_SUPORTADA`), and the confirmation of missing rates by group (table + Category or Professional + month), which emits those entries at zero, pending revaluation.
- **Idempotent intent.** Each emission carries an `idIntencao`; the same id and body returns the same result, another body with the same id is refused, another user's id is refused (R01:39, 93-95; BER:68). Parameters are stored with a hash (`FAT_PREFAT_LOTE_PARAM_BKO`, BO:10526; `FAT_EMIS_PARAM_BKO`, BO:10605).
- **Synchronous or queued.** `POST lotes` runs the whole batch in the request; `POST lotes/aceite` records an acceptance and starts a Hangfire job, answering 202 "accepted, not emitted" (R01:11-15; CON:39-66; acceptance table `FAT_PREFAT_LOTE_ACEITE_BKO`, BO:10548, with state, job id and terminal summary). The worker uses a dedicated queue `prefatura` (FIL:13-14). The queued mode is optional and off by default (BDE:32).
- **Outcome.** `OK`, `FALHA` (the batch **stopped** at one Regra), `CANCELADO`, or `PARCIAL` (only with the emission-problems switch on: business problems recorded, the batch went on) (R01:70-76; BER:71). An ambiguous error must be resolved by reading the same intent, never by emitting again blindly (R01:78).
- **Problem list.** `FAT_EMIS_PROBLEMA_BKO` (BO:10631-10672): one row per (licence, parameters hash, Regra), reopened, never duplicated; type `TARIFA_AUSENTE`, `COTACAO_AUSENTE`, `ADMISSAO_RECUSADA`, `FALHA_TECNICA`, `NAO_INICIADA`; states `ABERTO`, `EM_RETENTATIVA`, `INCERTO`, `RESOLVIDO`, `SEM_ITENS`, `DESCARTADO`; detail per record to fix (`FAT_EMIS_PROBLEMA_AJUSTE_BKO`, BO:10680) and per attempt (`FAT_EMIS_PROBLEMA_TENT_BKO`, BO:10723). "Retentar" re-emits the Regras with open problems in a **successor batch** with the stored parameters (BER:72).
- **Pre-check.** A read-only forecast per Regra, available only when the problem list is on (BER:73).
- **Permission.** One grant, `EMITIR` (screen action `GerarPreFatura`), covers emit, queue, status, list batches and retry; the queued job does not check it again (BPE:33, 56, 82; R01:102-104).
- **What it does not have:** saved filters, schedules, a progress bar or estimate (the status call returns the result, not progress), notifications, and any statement about parallelism or throughput (the engine is external).

## 5. Client "nacional / internacional"

SISJURI has a Client question "O cliente é internacional (Estrangeiro ou Subsidiaria Local)?" (CLI:1516-1526, field `OBRIGAREGIAO`) and separate national and international accounting accounts (CLI:788-811), but **the emission screen has no such filter**: firms split by **currency** (`dblcbMoeda`). A local subsidiary of a foreign group is "international" by that question while being a Brazilian entity, so the platform's Person kind (Brazilian or Foreign) is not the same thing. **Decided 2026-11-30 (product owner):** no special handling; the Billing Currency filter is enough.

## 6. What the platform takes from this

| Legacy | Platform (ADR-0047) |
|---|---|
| Batch blocked by a dialog on any error (EPF:705-731); LegalDesk 12 `FALHA` stops the batch | Each Billing Arrangement is an independent unit; a Billing Issue or a technical failure ends that unit only |
| Run inside the operator's session; per-Client progress only | Runs in the worker; progress, counts and estimate for the whole batch, visible from any browser |
| Resume keyed by the SQL text (EPF:1285-1356) | Units are rows; a restarted worker continues where it was; generation is idempotent per unit |
| Working tables per user; two runs can overlap the same Casos | An arrangement is in at most one running batch; a second batch lists it as "in another batch" |
| Pre-check dialog for missing rates (EPF:295-301); LegalDesk 12 pre-check | "Check only" batches compute and report would-be Billing Issues without creating Pre-bills |
| `PRE_FATURA_ERRO`, `FAT_EMIS_PROBLEMA_BKO` | Billing Issues (ADR-0045 §11), linked to the batch |
| LegalDesk 12 successor batch for retries | "Re-run failed" creates a successor batch with the same parameters |
| Filters typed every time | Saved Batch Filters per operator, schedules |
| Every filter of §2 | Kept, mapped to arrangement fields (Spec §3), except those listed below |

**Product owner's decisions of 2026-11-29** (after this research): a batch **never replaces** a Pre-bill already in review (rows 23-24 are not offered); a batch **may skip review** and create Pre-bills already forwarded for draft invoice or invoice, behind Permission `prebill-batches.skip-review` (row 25); **"Corrigir valor base" is automatic** from the arrangement's correction terms, never an operator's choice (row 26). Spec §3.3-3.6.

**Not carried over as batch options** (each goes to the Spec that owns the rule): printing during the run (the Pre-bill report is produced on demand or as the optional PDF package after the batch), Protheus integration (not in scope), the selection rules and preferences of §2.2-2.3 (Pre-bill emission Spec and the billing-method Specs: which Matters, items and arrangements are billable).
