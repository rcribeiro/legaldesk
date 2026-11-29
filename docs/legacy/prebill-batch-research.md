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

## 1. Summary

- **Two SISJURI screens make one workflow.** The batch is started in **Pré-Faturamento › Emissão** ("Emissão de Pré-Fatura", PRI:165-168, EPFF, EPF). The resulting Pre-bills are then worked in **Pré-Faturamento › Operação** ("Operação em Pré-Fatura", PRI:169-172, OPF:7), which lists existing Pre-bills by status (0-10), Client, Caso, reviewed flag and reviewer (OPF:419-614) and offers review, changes, new entries, history and draft emission. Billing operators call the whole workflow "operações em pré-fatura"; the batch itself is the Emissão screen.
- **SISJURI runs the batch inside the operator's desktop session**, one Pre-bill at a time, ordered by billing partner then Client (EPF:396-818). The screen is blocked until it ends. Progress is shown **per Client only** ("Pré-Fatura n de m" resets for every Client, EPF:452-454, 568-571, 597-601); there is no total and no time estimate.
- **Any error stops the batch and waits for a person.** An Oracle error on one Pre-bill opens a modal dialog with the Client and the message, then asks "Deseja continuar gerando o relatório?" (EPF:705-731). Until someone answers, nothing else is generated. Answering "No" ends the run and optionally stores a resume point (§4).
- **Each Pre-bill is its own transaction.** The frame opens no transaction (no `StartTransaction` or `Commit` in EPF) and `SSJR.FAT_FATURAMENTO` has no `COMMIT` (OBJ:6810-9700), so each `FAT_PD_EXECUTAPREFAT` call (EPF:629-695, OBJ:4205-4251) is committed by dbExpress's auto-commit. Pre-bills generated before an error stay.
- **LegalDesk 12 BackOffice already moved to batches per Regra, idempotent, queued and with a problem list** (R01, BER:68-75), but its engine runs behind an HTTPS service whose code is not in `_trunk` (`WebAPI/MotorFaturamento/TransporteMotorFaturamentoHttps.cs`), its queued mode is off by default (BDE:32), and its screen is an echo that emits nothing (R01:110-117).

## 2. SISJURI v11: the filters of "Emissão de Pré-Fatura"

All from EPFD (control and caption lines), EPF (how each becomes SQL) and EPFF (defaults). The selection reads `rcr.vw_pastashd`, one row per Caso and kind (H = fees, D = expenses) with pending items (EPF:230-282).

| Group | Control (EPFD) | Caption | What it does (EPF) |
|---|---|---|---|
| Item kinds | `chbHonorario` :208, `gpHonorarios` :193 | Honorários (Time Sheet e Lanc. Tabelado) | Includes fees: time entries **and** flat-fee services (`HD = 'H'`, `LANCTAB`), EPF:1144-1214. Default on (EPFF) |
| | `chbDespesas` :183, `gbDespesa` :136 | Despesas | Includes expenses (`HD = 'D'`), EPF:1216-1275. Default on. At least one of the two is required (EPF:160-164) |
| Periods | `dtpDataInicialHonorario` / `dtpDataFinalHonorario` :217, :238 | Data Inicial / Data Final (fees) | `Data between` start and end, **or** the Caso has a remaining cap balance (`saldolimite = 'S'`), EPF:1155-1157. Defaults: 01/07/1900 to today (EPFF), so "everything pending up to today" |
| | `dtpDataInicialDespesa` / `dtpDataFinalDespesa` :159, :171 | Data Inicial / Data Final (expenses) | Own range for expenses, EPF:1225-1226 |
| Billing method | `chkHora` :101, `chkFixo` :111, `chkNaoCobrar` :119 in `gbSomenteConferencia` :94 | Tipo de Cobrança de Honorários: Hora / Fixo / Não Cobrar | Combines the Caso's `tpcobhora`, `tpcobfixo`, `tpcobncobrar` flags (EPF:1170-1185, 1232-1245). None ticked = hourly. "Não Cobrar" counts only in "Somente Conferência" |
| Who | `dblcbRespFatu` :310 | Sócio Responsável | `SOCIO_RESPONSAVEL = :socio` (EPF:846-847). Also the outer loop: one pass per partner (EPF:404-411) |
| | `edpsqExcetoSocios` :542 | Exceto Sócios | `SOCIO_RESPONSAVEL NOT IN (...)` (EPF:900-919); lookup limited to reviewers and partners (EPFF) |
| | `rdgSituacaoSocio` :563 | Situação dos Sócios: Todos / Ativos / Inativos | Partner with no / with a leaving date (`DATA_SAIDA`, EPF:921-927) |
| Client | `dblcbCliente` :402 | Cliente | `COD_CLIENTE = :cliente` (EPF:849-850) |
| | `edpsqExcetoClientes` :470 | Exceto Clientes | `COD_CLIENTE NOT IN (...)` (EPF:894-895) |
| | `dblcbGrupoEmpresa` :629 | Grupo de Empresa | Client's company group, `GRENCODIGO` (EPF:891-892) |
| | `dblcbTipoFechamento` :577 | Tipo de Fechamento | Client's billing cycle, `SSJR.CAD_FN_TIPOFECHAMENTO(COD_CLIENTE)` (EPF:1193-1194, 1254-1255) |
| Caso | `edpsqCaso` :454 | Caso (one, or a comma list) | Selects the Casos **and their billing groups**: the contract mother (`nvl(contrato, pasta)`), the expense group (`PASTADESPESA`) and the flat-fee group (`PASTAAGRUPATABELADO`) (EPF:865-889). A single Caso without a Client asks for the Client when it belongs to a group (EPF:142-158) |
| Terms | `dblcbMoeda` :349 | Moeda | Caso's billing currency (EPF:859-860). The only way to split Brazilian-real from foreign-currency billing |
| | `dblcbTipoHonorario` :265 | Tipo de Honorário | Caso's fee type (EPF:862-863) |
| | `dblcbEscritorio` :482 | Escritório | Billing office, `ORGNCODIG` (EPF:897-898) |
| | `chkLitisconsorcio` :533 | Litisconsórcio | Only Casos whose fees are split among several payors (`LITISCONSORCIO = 'S'`, EPF:900-901) |
| | `edtPesqTipoDespesa` :518 | Tipo de Despesa | Expense types, through a per-user temporary table (EPF:221-223, 1250-1251, 1607-1656) |
| Shortcut | `chbTudoPendente` :340 | Emitir Tudo Pendente | Clears and disables every Client, partner, currency, fee type, office, cycle and group filter (EPF:1103-1128) |

Options that are not filters:

| Control (EPFD) | Caption | Effect |
|---|---|---|
| `chbConferencia` :128 | Somente Conferência | Check run: groups and prints without creating Pre-bills (`TIPO = 1`, EPF:633-636); includes provisional Casos and capped Casos (EPF:255, 1160) |
| `cbSituacao` :668 | Situação da Pré-Fatura: 1 Análise / 2 Marcado p/ Emitir Minuta / 4 Marcado p/ Emitir Fatura (+ 7 Em Revisão with LegalDesk integration, EPFF) | Status the new Pre-bills start in (EPF:663-684) |
| `chbApagarPreFat` :658, `chbApagarMinuta` :692 | Apagar / Substituir Pré-Faturas (Minutas) existentes neste(s) caso(s) | Cancels open Pre-bills or drafts of the Casos and bills their items again (OBJ:7704-7835, in `InsereTabelaTemp`); without them, items already on a Pre-bill are left out (`NUMEROPREFAT IS NULL`, EPF:1190-1191, 1248-1249) |
| `chbAtualizaValorBase` :700 | Corrigir Valor Base do(s) Caso(s) Misto(s) / Mínimo(s) | Before grouping, re-indexes the base amount of Misto Casos by their index and percentage up to the fees end date (`fat_correcaocasomisto`, OBJ:8545-8580) |
| `dblcbTipoRelatorio` :55 | Tipo de Relatório | Overrides each Caso's report template (EPF:607-610) |
| `cbResultado` :26 | Resultado: Impressora, Tela, PDF, Word, Excel, RTF, Nenhum, Processamento Lote | Prints or exports each Pre-bill as it is generated; "Processamento Lote" writes one folder per partner (EPF:166-186, 757-765, 1372-1378) |
| `chkObservacao` :18 | Não imprimir observação dos Casos | Report option |

Preferences that change the selection: `FATUCASOPROV` (bill provisional Casos, EPF:1160, 1230), `EMIPREFATLIMTOTALEXCEDIDO` (leave out Casos whose overall cap is used up, EPF:255-257), `RELCONFIGUALPREFAT` (check run per child Caso, EPF:244), `INTEGRACAOPROTHEUS` / `INT_DESPESAS_PROTHEUS` (send expenses to Protheus and cancel the Pre-bill if that fails, EPF:750-771).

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

SISJURI has a Client question "O cliente é internacional (Estrangeiro ou Subsidiaria Local)?" (CLI:1516-1526, field `OBRIGAREGIAO`) and separate national and international accounting accounts (CLI:788-811), but **the emission screen has no such filter**: firms split by **currency** (`dblcbMoeda`). A local subsidiary of a foreign group is "international" by that question while being a Brazilian entity, so the platform's Person kind (Brazilian or Foreign) is not the same thing.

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

**Not carried over as batch options** (each goes to the Spec that owns the rule): "Corrigir valor base" (fixed-fee readjustment, the fixed-fee method Spec), printing during the run (the Pre-bill report is produced on demand or as an optional ZIP after the batch), Protheus integration (not in scope), the preferences `FATUCASOPROV` and `EMIPREFATLIMTOTALEXCEDIDO` (Pre-bill emission Spec: which Matters and arrangements are billable).
