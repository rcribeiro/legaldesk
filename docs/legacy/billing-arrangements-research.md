# Billing Arrangements in the Legacy Solution (Regra de Faturamento, Contrato)

Research for ADR-0045 and `docs/specs/billing-arrangements.md`. It answers: what LegalDesk 12's **Regra de Faturamento** and SISJURI v11's billing contract hold, how they relate to Clients, Matters, Payors, invoice contacts, rate tables, e-billing, Pre-bills and Invoices, and how they are synchronised. Done 2026-11-29 from code, DDL and docs only. No database was opened and no customer data was read.

**Source keys** (paths are absolute unless noted):

| Key | Path |
|---|---|
| IA | `/mnt/e/Projetos/_trunk/LegalDesk/.ia/` (LegalDesk 12 docs) |
| BO | `/mnt/e/Projetos/_trunk/LegalDesk/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql` |
| ABO | `.../Oracle/Atualização BackOffice LegalDesk 01 - Estrutura Dados.sql` |
| BO2 | `.../Oracle/BackOffice LegalDesk 02 - Objetos.sql` |
| BO4 | `.../Oracle/BackOffice LegalDesk 04 - Dados Oficiais.sql` |
| I01 | `.../Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql` |
| S05 | `.../Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql` |
| LD | `/mnt/e/Projetos/_trunk/LegalDesk/` (code) |
| SJ | `/mnt/e/Projetos/sisjuriv11/` (SISJURI v11; `BCSCadastro/...` paths are relative to it) |
| RTF | `SJ/BCSCadastro/Docs/Documents/BCSCadastro.rtf` (SISJURI help) |
| OBJ | `SJ/BCSFaturamento/Scripts/.../02 - Objetos BCSFaturamento Versao Atual.sql` |
| ATU | `SJ/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql` |

## 1. Summary

- **Three legacy shapes of the same idea.** Each tells the system *how a group of a Client's Matters is billed*: fee type, currency, language, office, who pays and in what share, where the invoice goes, discounts, caps and fixed fees.
  1. **SISJURI v11: the Caso is the contract.** There is no contract table. Every billing condition is a column of `RCR.PASTA` ("O cadastro de caso é utilizado para informar as condições do contrato", RTF:2636). Casos are grouped for billing by pointers on `PASTA`: `CONTRATO` (a "contract mother" Caso), `PASTAMAEFILHO` (mother/child, only the mother's conditions are used), `PASTABELADO`, `PASTADESPESA`.
  2. **LegalDesk 12, integrated with SISJURI: `CAD_CONTRATO`.** A read-only copy of the SISJURI grouping, filled by the sync (S05:35020-35104), with `CAD_CASO_CONTRATO` linking Matters. No maintenance screen (IA `manual-cadastros/index.html:1224`).
  3. **LegalDesk 12 BackOffice (`LD_BACKOFFICE = L`): `CAD_REGRA_FATURAMENTO`, "Regras de Faturamento".** A real entity with a screen, built "para substituir a tabela de Contrato" (BO:4105). One Client, many Matters, one fee type, payors with shares and contacts, fixed fees and instalments, caps. It is the unit the new Pre-bill engine emits (BO:7646, 7657). Its shape follows TOTVS Protheus SIGAPFS's contract: the fee types were loaded from Protheus `NRA010`/`NTH010` (BO4:1742).
- **The platform has none of them.** ADR-0024 put Payors on the Matter and ADR-0035 put Invoice Contacts on the Matter's Payors. Both legacy products bill a *group* of Matters with one set of Payors, so that has to change (§9).
- **Rates and success fees stay on the Matter** in both products. **E-billing** is switched on per Client in both.

## 2. LegalDesk 12 BackOffice: `CAD_REGRA_FATURAMENTO`

### 2.1 Header fields (BO:4117-4185; model `LD/Model/Models/BackOfficeRegraFaturamento.cs`)

| Group | Columns | Notes |
|---|---|---|
| Identity | `ID_REGRA_FATURAMENTO`, `NOME` NN, `CODIGO`, `ID_CLIENTE` NN, `DATA_CRIACAO` | One Client per rule (FK BO:4247-4252) |
| People and office | `ID_PROFISSIONAL_RESP` (billing partner), `ID_ESCRITORIO` (billing office) | |
| Fee type | `ID_TIPOHONORARIO` NN | One per rule (BO:4129). Whether it bills hours, fixed or nothing comes from `CAD_TIPOHONORARIOS.HORA/FIXO/NCOBRAR` (BO:3679-3690) |
| Invoice presentation | `ID_MOEDA`, `ID_IDIOMA`, `ID_TIPOCARTACOB`, `ID_TIPORELATORIO` | Currency and language became nullable: "vazios herdam do cliente" (ABO:151-163) |
| Collection | `ID_FORMA_PAGAMENTO`, `ID_CONTACORRENTE`, `ID_TIPO_FECHAMENTO` (ABO:169-196) | Payment method, bank account, closing type |
| What is billed | `COBRAR_DESPESA`, `COBRAR_TABELADO`; `SEPARAR_HONOR_DESP`; `IMPRIMIR_DESPESAS_DISCRIM` | S/N. No timesheet flag: hours follow the fee type |
| Billing stopped | `ENCERRAMENTO_COBRANCA_HON`, `_DESP`, `_TAB` | S/N per kind |
| Approval | `MINUTA_OBRIGATORIA`, `PRAZO_APROVACAO_MINUTA`, `REQUER_APROVACAO_PARCELAS`, `REVISADO` | |
| Schedule | `DIA_MAXIMO_EMISSAO` (CHECK 1-31, BO:4161) | Last day of the month to emit |
| Tax | `ISS` N/D/R | |
| Text | `DESCRITIVO` (2000), `OBSERVACAO` (4000), `REDACAO` CLOB | Invoice narrative |
| Discount | `PERC_DESC_PADRAO` NUMBER(17,7) | |
| Cap ("Limite") | `ID_MOEDA_LIMITE`, `VALOR_LIMITE_GERAL`, `SALDO_INICIAL_LIMITE`, `VALOR_DISPONIVEL_LIMITE`, `VALOR_LIMITE_FATURA` | Overall cap with opening balance, and a per-invoice cap |
| Fixed fee (`_FX`) | `ID_MOEDA_FIXO`, `DATA_BASE_FIXO`, `VALOR_BASE_FIXO`, `PERIODIC_COB_FIXO`, `PERIODIC_COB_EXCEDENTE_FX`, `TIPO_COB_EXCEDENTE_FIXO` H/V, `LIMITE_HORAS_EXCEDENTE_FX`, `PERC_DESC_EXCEDENTE_FX`, `PARCELAS_FIXAS_FX`, `FINAL_DE_CASO_FX`, `FIXO_EXCEDENTE_FX`, `DATA_REF_INICIAL_FX`, `DATA_REF_FINAL_FX`, `DATA_VENCIMENTO_FX`, `TIPO_CORRECAO_FX`, `PERIODIC_CORRECAO_FX`, `ID_INDICE_CORR_FX`, `PARCELAR_FX`, `QUANTIDADE_PARCELAS_FX`, `ID_DESCRICAO_PARC_FX` | `ID_INDICE_CORR_FX` is missing from the EF model |
| Grouping | `ID_CASO_PRINCIPAL` | Main Matter; used to group expenses (IA `BackOffice/12-decisoes.md:93`) |
| Status | `SITUACAO` P/D (default D), `ATIVO`, `CONFIDENCIAL` | |
| Audit | `DATA_INCLUSAO`, `USUARIO_INCLUSAO`, `DATA_ALTERACAO`, `USUARIO_ALTERACAO` | Column log trigger `CAD_TAEIUD_REGRA_FAT_LOG` → `SIS_LOG` (BO2:588-630) |

**Not on the rule:** rate table, Matter tariff and rate exceptions (on the Matter: IA `BackOffice/12-decisoes.md:47-48`, `BackOffice/11-calculos.md:101-111`); success fees (`CAD_CASO_CONDICAOEXITO`, BO:389-410); e-billing (Client `UtilizaEBilling`, IA `rules.md:2499-2505`); periodicity of hourly billing; validity dates.

### 2.2 Child tables

| Table | Columns | Meaning |
|---|---|---|
| `CAD_REGRA_FATURAMENTO_CASO` (BO:4789-4805) | `ID_REGRA_FATURAMENTO`, `ID_CLIENTE`, `ID_CASO`, `PERC_DESC_PADRAO` | Matters of the rule, each with its own discount. Unique only on (rule, Matter) (BO:4927); `ID_CASO` alone has a plain index (BO:4911) |
| `CAD_REGRA_FATURAMENTO_PAGADOR` (BO:5482-5495) | `ID_PAGADOR` NN (FK `CAD_CLIENTE`, "cliente com flag SOMENTE_PAGADOR = S", BO:5504), `PERC_DIVISAO` NN `CHECK > 0` (BO:5488), `ENVIA_FATURA_EMAIL` | Payors and shares |
| ... added at BO:5586-5659 | `DESCONTO_PADRAO`, `ID_GROSSUP`, `PERCENTUAL_GROSS_UP`, `ID_CONTATO` ("Contato do pagador (dentre os contatos cadastrados no cliente)", BO:5619), `ID_FORMA_PAGAMENTO`, `EMAIL_ENVIO` ("E-mail de envio das faturas do pagador", BO:5635), `PO_NUMBER` (BO:5638), `ID_TIPORELATORIO`, `ID_IDIOMARELATORIO` | Per-payor invoice settings |
| ... added at BO:5790-5871 | `ID_MOEDA`, `ID_IDIOMACARTA`, `ID_SERVICO`, `REQUER_APROVACAO_PARCELAS`, `ID_TIPO_FECHAMENTO`, `ID_ESCRITORIO`, `ID_CONTACORRENTE`, `ID_PROFISSIONAL_COBRANCA`, `MINUTA_OBRIGATORIA`, `ISS` | More per-payor overrides; empty ones inherit from the Client (`DefaultBackOfficeRegraFaturamentoPagadorView.cs:49-64`; IA `vue/vue-forms.md:161-181`) |
| `CAD_REGRA_FATURAMENTO_PARCELA` (BO:4945-4972) | `NUMERO_PARCELA`, `ID_TIPO_FATURA`, `ID_TIPOHONORARIO`, `ID_MOEDA_FIXO`, `ID_MOEDA_FATURA`, `VALOR_BASE`, `VALOR_ATUALIZADO`, `VALOR_COTACAO`, `DATA_ATUALIZACAO`, `DATA_VENCIMENTO`, `DATA_REF_INICIAL/FINAL`, `DESCRICAO`, `INSTRUCAO_REVISAO`, `REVISADO`, `DIA_MAXIMO_EMISSAO`, `ID_PREFATURA` (FK BO:5053), `SITUACAO` P/C (BO:4966) | Pending fixed-fee instalments |
| `CAD_REGRA_FATURAMENTO_FIXO` (BO:5239-5266) | `ID_PREFATURA`, `ID_FATURA`, `ID_WO`, `ID_ESCRITORIO`, `CANCELADA`, values and dates, `SITUACAO` C/F/W (BO:5251, 5275) | Instalments in review, billed or written off |
| `CAD_REGRA_FAT_ORIGEM_LIMITE` (BO:5111-5125) | `ID_MOEDA_LIMITE`, `MARCO`, `ORIGEM` = 'NATIVA' | Proof of where the cap started; unique per rule (BO:5162) |
| `CAD_REGRA_FAT_TIPODESPESA` (BO:4637, unique BO:4676), `CAD_REGRA_FAT_TIPOATIVIDADE` (BO:4712, unique BO:4751) | type ids | Non-billable expense and activity types of the rule, copied from the Client on create (`BackOfficeRegraFaturamentoViewsController.cs:314-350`) |
| `CAD_TIPOHONORARIOS_REGRA_FAT` (BO:3724-3740, `VALOR_PADRAO` BO:3757-3775) | `CAMPO_REGRA_FATURAMENTO`, `VISIVEL`, `OBRIGATORIO`, `ORDEM`, `VALOR_PADRAO` | Per fee type: which rule fields show and are required. Seeded for types 001-031 from Protheus; range types 018-020 and 032-036 were not imported (BO4:1741-1846) |
| `CAD_TIPOHONORARIOS_CONDICOES` (BO:3812-3830) | `PARCELAR`, `PARCELAS_FIXAS`, `PARCELAS_AUTOMATICAS` | Instalment behaviour per fee type |

**Seeded fee types** (BO4:1777-1846, examples): 001 Hora; 002 Hora - Limite Geral; 003 Fixo - Partido; 004 Hora - Limite por Fatura; 005 Fixo - Parc. Pré-Definido; 006 Fixo - Parc. Ocorrência; 007 Fixo e Hora - Misto; … 009 Não Cobrar.

### 2.3 Relations and cardinality

- **Client:** N rules per Client, shown in a "Regras de Faturamento" tab of the Client (IA `manual-cadastros/index.html:228`, `:245`, `:409`).
- **Matters:** N per rule. A Matter *can* be in several rules: nothing in the DDL or code forbids it (`LD/Web/Areas/BackOffice/Scripts/Vue/RegraFaturamento/Edit.vue:64-71` only blocks a duplicate inside one rule), the Matter screen lists "Regra de Faturamento por Caso" in the plural (IA `manual-cadastros/index.html:466`), and emission "informar um caso emite todos os casos das Regras que o contêm" (IA `BackOffice/10-estados-e-regras.md:68`). Since a rule has one fee type, hourly + fixed on one Matter would need two rules, or fee type 007 "Misto". **Whether firms do this is not documented** (Domain Expert question 1).
- **Matters of other Clients:** dropped when the Client changes (Edit.vue:72-80).
- **Payors:** each a `CAD_CLIENTE` (BO:5578-5580), not the Client's own payor list `CAD_CLIENTEPAGADOR` (IA `rules.md:2524-2560`).
- **Pre-bill:** one BKO Pre-bill per rule: `FAT_PREFATURA_BKO.ID_REGRA_FATURAMENTO` NN with FK (BO:7646, 7657). Each revision stores a snapshot of the rule with a hash (`FAT_PREFAT_REG_BKO`, BO:7736-7751) and of its payors with their share (`FAT_PREFAT_PAG_BKO`, BO:7792-7805); every item belongs to one of those payors (BO:7839). Emission problems, missing-rate confirmations and the "Resumo de Pendências" are per rule (IA `BackOffice/10-estados-e-regras.md:72-74`; `vue/vue-grids.md:1370`). The engine takes the Matters from the rule (`REGRA_EXPANDE_TODOS_OS_CASOS`, `LD/WebAPI/MotorFaturamento/ContratoPreFaturaV1.cs:116`), skips Matters of a non-Definitive rule (`:646`), and reads the discount from the rule (`FONTE_VALOR 'DESCONTO_REGRA'`, BO:7979). V1 only bills hourly time (`ContratoPreFaturaV1.cs:1666-1671`).
- **Invoice:** fixed instalments link to the Pre-bill and the Invoice (`_FIXO` FKs, BO:5367-5388).
- **Rates:** on the Matter (`CAD_CASO.ID_TABELAHONORARIO`, `ID_TABELASERVICO`; I01:6706, 6740). The engine resolves rates by table, Category and month (`ContratoPreFaturaV1.cs:552, 1377`).

### 2.4 Rules, lifecycle and history

| Rule | Behaviour | Evidence |
|---|---|---|
| Provisional / Definitive (RN-054 `ValidaCadastroDefinitivoRegraFaturamento`) | D only with ≥1 Matter, ≥1 payor and every field the fee type marks required; otherwise P. Runs on rule insert and payor insert/update/delete. **Bug:** the Matter trigger is commented out, and a plain update of the rule returns early, so adding a Matter or filling a field doesn't recompute it | `LD/Rule/BackOffice/ValidaCadastroDefinitivoRegraFaturamento.cs:18-20, 80-131`; IA `rules.md:1010-1023`; `tests/BackOffice/Faturamento/RegraFaturamento/RegraFaturamento.md:38` |
| Payor share (RN-169 `PercentualSomaPagador`) | Marked "placeholder": each payor must be exactly 100%, and a second payor is refused, so one payor only. The DB only checks `> 0` and has no unique (rule, payor) | `LD/Rule/Faturamento/PercentualSomaPagador.cs:21-43`; BO:5488 |
| Defaults on create | The Client becomes payor at 100%; the main Matter is added; non-billable types copied from the Client; fee-type defaults from `VALOR_PADRAO` | `BackOfficeRegraFaturamentoViewsController.cs:178-233, 285-383` |
| Changing the fee type | The controller nulls the old type's fields (`:233-245, 352-365`); the rule that would also delete pending instalments (`AtualizaCondFatRegraFaturamento`) is commented out | `LD/Rule/BackOffice/AtualizaCondFatRegraFaturamento.cs:15, 79-130` |
| Instalments | "Parcelar" refuses with required fields missing or pending instalments present; only `FIXO_PARTIDO` and `FIXO_PREDEFINIDO` generate; only P instalments are deleted | Controller `:411-470, 570-608, 623-648` |
| Cap origin | Once a NATIVA origin exists, the rule can't be deleted, the cap zeroed or its currency changed | `LD/Rule/BackOffice/GuardaOrigemLimiteRegraFaturamento.cs:43-58` |
| Inheritance | Empty rule and payor fields inherit from the Client (`[InheritConfig]`) | `DefaultBackOfficeRegraFaturamentoView.cs:92-104` |
| Delete | No cascade; fails with ORA-02292 when Matters or payors exist | `RegraFaturamento.md:40` |
| Edit while a Pre-bill exists | **No block found**; the Pre-bill keeps its own snapshot | BO:7736-7751 |
| Validity dates | None on the rule | BO:4117-4185 |
| Transfer of time | Moving an entry to another Matter needs an "eligible" rule there | IA `BackOffice/receitas/07-transferir.md:58` |

## 3. LegalDesk 12 integrated: `CAD_CONTRATO` (synced from SISJURI v11)

- **Columns** (I01:8122-8158, ALTERs I01:8249-8648): `ID_CASO_MAE`, `ALOCACAO_UNIFICADA`, `ID_TIPO_COBRANCA`, `COBRAR_HONORARIOS/TABELADO/DESPESA`, `NOME`, `ATIVO`, `CODIGO` (unique I01:8189), `CONFIDENCIAL`, `ID_CLIENTE`, `VIGENCIA_INI_CONT`, `VIGENCIA_FINAL_CONT`, `SITUACAO` ("APENAS V11"), `ENCERRAMENTO_COBRANCA_*`, `MOEDA_LIMITE`, `VALOR_LIMITE`, `VALOR_DISPONIVEL`, `TIPO_COB_EXCEDENTE`, `VALOR_LIMITE_FATURA`, `MOEDA_FIXO`, `VALOR_BASE`, `LIMITE_HORAS`, `PERC_DESCONTO_MISTO`, `PERC_DESC_PADRAO`, `TIPOCOB`, `HORA`, `FIXO`, `NAOCOBRAR`, `COBRAR`, `SUGERE_LD`, `CODIGO2`.
- **Children:** `CAD_CASO_CONTRATO` (Matter ↔ contract, unique (Matter, contract), I01:8656-8691), `CAD_CONTRATO_PARCELA` (I01:8004-8098), `CAD_CONTRATO_TIPODESPESA` / `_TIPOATIVIDADE` (I01:9040, 9100).
- **Links from billing:** `FAT_PREFATURA_CONTRATO.ID_CONTRATO` (I01:11699-11701), `FAT_FATURA_CASO.ID_CONTRATO` (I01:11234-11240), `FAT_FATURA_PROF.ID_CONTRATO` (I01:12908-12914).
- **Matter side** (I01:6656-6713): `ID_CLIENTEPAGADOR` NN (one payor), `ID_MOEDA`, `ID_IDIOMARELATORIO`, `ID_IDIOMACARTA`, `id_tipocobranca`, `cobrar_despesas`, `cobrar_tabelado`, `PERCENTUAL_DESCONTO`, `ID_TABELAHONORARIO`, `ID_TABELASERVICO`, and the flags `CONTRATO`, `TIPO_CONTRATO` (C/A/P/M), `ID_CONTRATO` (a self-FK to another *Matter*, not to `CAD_CONTRATO`, I01:6772; IA `manual-cadastros/index.html:1338`). Fixed instalments per Matter: `CAD_CASO_PARCELAS` (I01:7913).
- **Without SISJURI:** `AssuntoNovoCaso` creates a provisional one-Matter contract per new Matter when `INTEGRACAO_PROTHEUS = N` (`LD/Rule/Helpers/ResumoHelpers/AssuntoNovoCasoHelper.cs:578-598`). With Protheus, contracts, instalments and billable type lists come read-only from Protheus (IA `manual-cadastros/index.html:1251`; `plans/plan_sync_protheus_parcelas.md:7-9`).

## 4. SISJURI v11: the Caso as contract

### 4.1 Billing fields of `RCR.PASTA` (query `BCSCadastro/DMs/CasoDM.dfm:29-189`; screen `BCSCadastro/Frames/CasoCadastroFA.dfm`)

| Group | Columns | Evidence |
|---|---|---|
| Fee type | `ID_TIPOHONORARIO` → `SSJR.CAD_TIPOHONORARIO` (flags copied to the Caso); `TPCOBHORA`, `TPCOBFIXO`, `TPCOBNCOBRAR` (independent, so Hora + Fixo = "Misto") | CasoCadastroFA.dfm:348-382; CasoCadastroFA.pas:795-822; RTF:2747-2751 |
| Currency, languages | `MOEDA`; `IDIOMA` (report), `IDIOMA_CARTA_COB` (cover letter) | dfm:769, 1184, 1217 |
| Billing office | `ORGNCODIG` "Faturar (Escritório)"; `ESCRITORIO` is management only | dfm:395, 439; RTF:2673-2680 |
| Main payor address | `COD_ENDERECO` | dfm:806; RTF:2685-2686 |
| Collection, report | `FORMA_PGTO`, `CTANCODIG`, `COD_REL` | dfm:1506, 570, 523 |
| People | `SOCIO_RESPONSAVEL` (billing partner), `REVISOR` | dfm:1538 |
| Rates | `TABELA`, `TPVALORHORA` F/L, `VALOR_HORA` | dfm:1118, 1587-1606 |
| What is billed | `DESPESAS` 1 monthly / 3 don't bill; `COBRARTABELADO` 1 / 2 + `TABCCODIGO`; `ENC_HONOR`, `ENC_DESP` (billing stopped) | dfm:299-339, 1085, 1354-1368; RTF:2793-2795 |
| Presentation | `AGRUPAR` (default S), `SEPARA_DESP_PRE`, `IMP_DESP_AGRUPA_DISCRIMINA` | dfm:925, 1749, 1770 |
| Discount | `DESCPADRAO` (default 0), prorated over fees | CasoCadastroFA.pas:317; OBJ:13107-13160 |
| Caps | `MOEDALIMITEHORA`, `VALORLIMITEHORA`, `SALDOINICIALHORA`, `VALORLIMITEFAT` (all or none) | dfm:976-1051; CasoCadastroFA.pas:461-481 |
| Fixed fee ("Cond. Fat.") | `DATA_BASE`, `MOEDACOND`, `VALORBASE`, `TIPOCORRECAO` T/I/N, `TABELACONV`, `INDICECONV`, `PERCOBFIXO`, `PERCOBEXCEDENTE`, `PERCORRECAO`, `TIPOCOBEXCE`, `LIMHORADESC`, `DATA_VENC`, `DATAREFINI`, `DATAREFFIM`, `PARCELAFIXA`, `FINALCASO`, `EXCEDENTEFIXO`, `DESCRICAORELAT`, `DESCRICAOCARTA` | `BCSCadastro/Frames/CasoCondicoesTipoFatFA.dfm:99-450`; RTF:2819-2924 |
| Success fee | `EXITO`, `PASNCONDICAOEXITO` | dfm:913; CasoDM.dfm:49 |
| Grouping | `CONTRATO`, `PASTAMAEFILHO`, `PASTAMAEFILHO_AGRUPADOR`, `PASTABELADO`, `PASTADESPESA`, `PESO_CONTRATO`, `CONTRATO_FCC` ("Contrato?") | CasoDM.dfm:37, 66-67, 117; CasoCadastroFA.dfm:889-911, 1809 |
| Status | `SITUACAO`, `PASCSITUACAOCADASTRO` P/D, `REVISADO`, `ACORDO`, `APROVAR_PARCELAS` | dfm:1371-1389, 2363 |

**Per-Caso children** (CasoDM.pas:866-930): `SSJR.FAT_CONDVENCIMENTOS` (fixed instalments), `FAT_EXCHONCATEG` / `FAT_EXCHONPROF` (+ `_HIST`, rate exceptions), `RCR.COPIAFATURA` (invoice copies), `RCR.CONDICAOEXITO` / `DETALHECONDEXITO` (success fee), `SSJR.CAD_PASTA_HIST` (monthly history), `CAD_PASTA_PARCELAMENTO` (splitting an invoice into instalments), `CAD_TABELAHORA` (bands), `CAD_MULTIPAYER_PASTA` and the hidden `CAD_PAGADORES_RATEIO_CASO` (payors), `CAD_PASTA_TIPODESP` / `_TIPOATIV` (billable types).

**Client defaults copied to a new Caso** (CasoCadastroFA.pas:745-764): rate table, address (payor), billing partner, report, billing office, originator, report language, payment method, bank account, expense presentation, currency. E-billing is only on the Client (`UTILEBILLING`, `ID_EMPRESA`, ClienteDM.dfm:49, 68, 252).

**History:** `SSJR.CAD_PASTA_HIST` keeps a monthly snapshot (`ANO_MES`) of the Caso's billing fields, including `CONTRATO_FCC`, fee flags, tables and tariff (CasoDM.dfm:3107-3135); "o faturamento é baseado no histórico" (RTF:3309-3313).

### 4.2 Groupings

| Grouping | How | Rules | Evidence |
|---|---|---|---|
| **Contract** (`CONTRATO`) | Children point at the mother Caso; the mother points at itself | Only Misto Casos (`TPCOBFIXO = TPCOBHORA = 'S'`), same Client, same `EXCEDENTEFIXO`, not already grouped. Joining **wipes the child's fixed conditions** (sets `PARCELAFIXA`/`FINALCASO` N). The mother can't leave; when the last child leaves, the mother is reset | `CasoAgrupContratoFA.pas:54-60, 79-87, 106-141`; CasoDM.dfm:3010-3029, 3073-3080; RTF:3161-3164 |
| **Mother/child** (`PASTAMAEFILHO`, -1 = none) | "Several Casos under one contract and one charge"; only the mother's conditions are used | Candidates must not be in a contract; optional sub-grouping (`SUBGRUPOMAEFILHO`) | RTF:3094-3113; CasoDM.dfm:1936-1940; `CasoF.pas:320-335` |
| **Tabelado / Despesa** (`PASTABELADO`, `PASTADESPESA`) | One combined invoice for flat-fee services, or for expenses, of several Casos; the engine routes them through `pastaagrupamento` (OBJ:8605, 8642) | "Não será possível emitir uma única fatura com honorários e despesas juntos": the expenses (or services) of those Casos are billed apart from their fees | RTF:3115-3157 |
| **Pre-bill grouping** (`AGRUPAR`) | At emission, Casos whose report, languages, currency, partner, fee flags, office, payment, account, payors, multipayer, gross-up, expense separation, **contract** and grouping are equal share one pre-bill | Fixed Casos only with preference `AGRUPACASOSFIXOPREFAT` | ATU:7955-8023 |

**A Caso is in at most one contract** (scalar column). Hourly + fixed on one Caso is the "Misto" fee type, not two contracts.

### 4.3 Payors and invoice routing

- **`SSJR.CAD_MULTIPAYER_PASTA`** (tab "Múltiplos Pagadores"): `cod_endereco` (an `RCR.ENDERECO` of the **same Client**), `percentual`, `orgncodig` (billing office per payor), `rad`, `dest_adquirente`, `cod_endereco_dest`, `exportacao` (CasoDM.dfm:5789-5819; tax fields added in `01 - Estrutura BCSCadastro Versao Atual.sql:737-796`, checked in `CasoMultipayerFA.pas:82-97, 554-629`).
- **Shares add up to 100, or there are none** (`CasoMultipayerFA.pas:117-141`; checked only when leaving the tab or closing the form, `CasoF.pas:461-471, 608-618`). With one payor at 100%, `PASTA.COD_ENDERECO` follows it (`CasoMultipayerFA.pas:260-288`).
- **The engine uses the mother Caso's payors** when the Caso is in a contract (OBJ:14702, 14754-14762), splits fees and expenses by `percentual/100` (OBJ:14673-14681), and allows a per-pre-bill override (`SSJR.FAT_PREFATURA_PAGADORES`, OBJ:14708-14746).
- **Invoice copies ("encaminhamento"):** `RCR.COPIAFATURA` (`CFANCODCLIENTE`, `CFANCODPASTA`, `CFANCODENDERECO`, `CFACDESCRICAO`), per Caso, picking addresses of the Client (CasoDM.dfm:2515-2591; RTF:3253-3263), read by `rcr.fn_copiafatura` (ATU:3107). Per-invoice contacts: `SSJR.FAT_FATURA_CONTATO` ↔ `SSJR.CAD_CONTATO` (`BCSFaturamento/DMs/OperacaoFaturaDM.dfm:2325-2336`).

### 4.4 Rules that touch existing Pre-bills

`uFuncoesRegrasFaturamento.fnApagaPreFat` (`BCSCadastro/Units/uFuncoesRegrasFaturamento.pas:278-600`): changing the fee flags, caps, rate table, service table, billing stop, discount, tariff, partner, currency, billing office, account, payment method, payor address, report or languages **cancels the Caso's open pre-bills or aborts the save** (`:295-332, 570-598`), and is **refused while a valid draft invoice (minuta) exists** (`:349-426`). Fixed conditions can't change while a pre-bill is in review (`CasoCondicoesTipoFatFA.pas:337-368`). Any grouping change requires cancelling pre-bills (`CasoBaseAgrupamentoFA.pas:228-295`). An invoiced instalment can't be edited or deleted (`CasoVencCondCobFA.pas:161-185, 481-519`). With `OBRIGACONDFAT`, a Fixo Caso without conditions falls back to hourly (`CasoF.pas:473-480, 735-753`).

### 4.5 Fixed fees, caps, success fees

- **Instalments** (`SSJR.FAT_CONDVENCIMENTOS`, CasoDM.dfm:989-1021): "Parcelar" generates them from `DATA_VENC` to `DATAREFFIM` every `PERCOBFIXO` months and needs periodicity, currency, base value, both reference dates and the due date (`CasoCondicoesTipoFatFA.pas:171-225`). Open-ended "Parcelas Fixas" create the next one automatically (`CasoCadastroFA.pas:1672-1729`). On invoicing the instalment is marked F and linked (OBJ:11662-11698). **`PESO_CONTRATO` weighs a contract's fixed fee across its Casos** (OBJ:11886-11888).
- **Caps:** available = `RCR.LIMITE(already invoiced + SALDOINICIALHORA, VALORLIMITEHORA)` (CasoDM.dfm:4821-4828); exhausted Casos are skipped unless `EMIPREFATLIMTOTALEXCEDIDO` (`EmissaoPreFaturaFA.pas:255-257`); the per-invoice cap carries the excess forward (`SSJR.FAT_SALDOLIMITE`, OBJ:8649, 9841, 10801).
- **Success fees** stay per Caso (`RCR.DETALHECONDEXITO`, `RCR.CONDICAOEXITO`, CasoDM.dfm:2679-2803; only with `EXITO = 'S'`, `CasoCondExitoFA.pas:141, 198`).

### 4.6 Discounts: how SISJURI v11 combines them

Engine `SSJR.FAT_FATURAMENTO`, procedures `pdCalculaValor` and `pdCalculaValorDesconto` (OBJ:12940-13260). Four kinds of discount reach an invoice, and only **fees** are discounted (time plus flat-fee services, `VALORTS + VALORTAB`; never expenses):

| Kind | Where it is set | How it is computed | Evidence |
|---|---|---|---|
| **Standard discount** (`DESCPADRAO`, "desconto incondicional") | On **each Caso**, also inside a contract or mother/child group: the engine reads each Caso's own `descpadrao` row by row, while fixed-fee terms and caps come from the group's mother | `descontoincond = descpadrao / 100 × valorh_faturado` (the Caso's billed fee value, after any split of a shared fee) | OBJ:8737-8812 (per-Caso `descpadrao` from `rcr.vw_pastas_prefat_fat d` joined on the Caso), OBJ:12982, 13066 |
| **Invoice discount** typed at emission (`RCR.FILA_IMPRESSAO.DESCONTOH`, an amount, or `PORCDESCONTOH`, a % of the invoice's fees; screens `EmissaoFaturaDM.dfm:98, 311`, `EmissaoMinutaDM.dfm:258, 306`) | On the invoice being emitted (and on the draft invoice, "minuta") | **Replaces** the Casos' standard discounts on that invoice: it is spread over the Casos in proportion to each one's fee value (`valorh_faturado / total`). If the typed amount equals the pre-bill's own discount (`RCR.PRE_FATURA.DESCONTO`), it is treated as not typed, and the standard discounts apply | OBJ:13192-13216, 13128-13137 |
| **Cap excess** (`descontoexcedido`) | From the overall cap (`VALORLIMITEHORA`) and the per-invoice cap (`VALORLIMITEFAT`) | The part of the fees above what is left of the cap becomes a discount; a Caso whose fees are entirely above the cap is dropped from the pre-bill. The per-invoice excess is carried forward (`SSJR.FAT_SALDOLIMITE`) | OBJ:9624-9625, 9828, 11848, 13025; RTF:2783-2791 |
| **Discount on the minimum** (`TIPOCOBEXCE = 'V'` + `LIMHORADESC` as "% Desc.") | Fixed-fee terms of a "Valor Mínimo" Caso (hours and fixed billed together, `EXCEDENTEFIXO = 'S'`) | The % reduces the **fixed minimum** added to the excess, not the excess: `excedido + indice × (VALORBASE − VALORBASE × LIMHORADESC / 100)`. With `TIPOCOBEXCE = 'H'`, `LIMHORADESC` is instead the hours included in the fixed fee (§4.7) | OBJ:12776-12782; RTF:2850-2858; sync S05:35028-35087 (`perc_desconto_misto`) |

- **On the invoice:** the discount is a separate amount (`RCR.FATURA.DESCONTO`), printed in the cover letter through the `{DESCONTO}` placeholder (OBJ:2457-2531), and the fees are shown before it.
- **On the NFS-e:** the service value sent is fees minus the discount, and the "desconto incondicionado" field is sent as zero (OBJ:1284-1287, 1669-1670). Tax bases (ISS, PIS, COFINS, IBS/CBS) are computed on fees minus discount (OBJ:1337-1338, 1755-1760, 1809). How the platform reports it is a tax rule for the Regulation Reference, not settled here.
- **Rate exceptions** (`FAT_EXCHON*`, ADR-0039 in PR #49) change the hourly rate itself; they are not discounts and are not shown as such.
- **Suspect:** the rounding remainder of a spread invoice discount should go to the Caso with the largest fees (`order by p.valorh_faturado`, OBJ:13161, and `:13246-13252`), but the running total `vliTotDescRateado` is never initialised (declared at OBJ:13124, summed at :13238), so it stays NULL and the correction never runs. The spread discounts can therefore add up to a cent more or less than the typed amount.

### 4.7 Misto and Valor Mínimo: how SISJURI v11 computes them

Revised 2026-11-29 after a second, deeper read (the first read missed the Caso's reference period and the help text of the excess frequency). Both arrangements are consistent and period-based; the first read's Suspect 8 is narrowed (§8).

**Names.** The LegalDesk 12 sync names the SISJURI combinations (S05:35062-35073): **Misto** = hours and fixed (`TPCOBHORA = TPCOBFIXO = 'S'`) with an excess type (`TIPOCOBEXCE`) and `EXCEDENTEFIXO = 'N'`, or any Caso in a contract; **Valor Mínimo** = the same with `EXCEDENTEFIXO = 'S'`; **Hora e Fixo** = hours and fixed with no excess type. `EXCEDENTEFIXO` is the Caso field "Cobrar Excedente e Fixo Juntos?" (RTF:2875-2876): Valor Mínimo is the Misto whose fixed part and excess go on the same invoice. A Caso with `LIMHORADESC` filled is its own contract (`CONTRATO = PASTA`, `CasoAgrupContratoFA.pas:85`), so child Casos' hours count against the mother's terms (RTF:3162).

**The fields** (Caso screen, RTF:2839-2876; `CasoCondicoesTipoFatFA.dfm:99-450`):

| Field | Help text | Used by |
|---|---|---|
| `VALORBASE` (corrected: `VALORATUALIZADO`) | base value of the fixed fee | instalment amount; Misto value allowance; the minimum |
| `PERCOBFIXO` "Periodicidade (Meses)" | "periodicidade de cobrança da parcela fixa" (RTF:2841) | Misto: instalments every N months; Valor Mínimo: length of the minimum period |
| `PERCOBEXCEDENTE` "Cob Excedente" | "a periodicidade do excedente, ou seja, de quantos em quantos meses será gerada a pré-fatura para verificar as horas excedentes" (RTF:2844) | how often the operator emits the excess pre-bill; required for a Misto Caso (OBJ:11777-11779) but not read by the arithmetic |
| `TIPOCOBEXCE` H/V "Cobrança Excedente" | excess by hours or by value (RTF:2853) | both |
| `LIMHORADESC` | with H, "a quantidade de horas estabelecida no contrato"; with V, "o % de desconto, caso haja" (RTF:2858) | H: hour allowance; V: % discount on the minimum (Valor Mínimo only). Must be filled (0 is fine): the excess is computed only when it is not null (OBJ:12720, 9932) |
| `DATAREFINI` / `DATAREFFIM` "1ª Data Ref. Inicial/Final" | reference period (RTF:2850, 2863) | Misto: "Parcelar" generates instalments with due dates up to `DATAREFFIM` (`CasoCondicoesTipoFatFA.pas:202`); Valor Mínimo: the current minimum period, moved forward on each invoice |

**Misto** (`EXCEDENTEFIXO = 'N'`): two independent streams.

1. **Fixed instalments.** `SSJR.FAT_CONDVENCIMENTOS` rows, each with its own reference period (`DATAINICIAL`/`DATAFINAL`) and due date, generated every `PERCOBFIXO` months ("Parcelar", `CasoCondicoesTipoFatFA.pas:172-224`) or one after another while open-ended (OBJ:11740-11779). Each is billed on its own invoice when due (`VW_FILA_IMPRESSAO_FAT_FIXO`, OBJ:340-460, period of the instalment as `DATAINI_H`/`DATAFIM_H`). No hours go on it: time entries are attached to a fixed invoice only when the Caso has no excess type and no hours billing (`CTimeSheet4`, OBJ:7019, 7047-7053).
2. **Excess pre-bill.** The operator emits an hours pre-bill for an hours period; the help says that period is the excess frequency (RTF:2844). The Caso's time entries in that period are **not** limited by the reference period (`VW_PASTASTIMESHEET`, ATU:4520-4566, `EXCEDENTEFIXO = 'N'` branches; selected by date in `CTimeSheet2`, OBJ:6944-6947). `pdCalculaValor` (OBJ:12716-12784) **sums the hours of every Caso of the contract over the whole period** (`vliValorHonorTotal`, OBJ:12718-12733), then:
   - `TIPOCOBEXCE = 'V'`: `excess = hours value − VALORBASE` (converted to the invoice currency), never below zero (OBJ:12759, 12763-12765);
   - `TIPOCOBEXCE = 'H'`: `excess = (hours − LIMHORADESC) × average hourly value of those hours`, hours counted in UTs of 6 per hour (OBJ:12743-12756).
   The excess is the fees billed (`valorcontrato`, OBJ:12965); the hours are listed.

So the excess is computed **over the whole excess period at once**: a month above the allowance and a month below it offset each other. The allowance subtracted is **one** amount: with H it is the hours the firm types as the contract's allowance (for the excess period: 30 hours a quarter is typed as 30); with V it is `VALORBASE`, the same field as one fixed instalment. When the two frequencies are equal (the usual monthly Misto, "cobrança fixa mensal para determinado limite máximo de valor ou quantidade de horas, e excedente para valores adicionais", SISJURI's fee-type list in the allocation concepts workbook, summarised in `docs/legacy/analytics-allocation-summary.md`) this is exact. Only **V with an excess frequency longer than the fixed frequency** subtracts one instalment instead of the period's instalments (§8, Suspect 8).

**Valor Mínimo** (`EXCEDENTEFIXO = 'S'`): one stream, one minimum per period.

- **The period.** The Caso's `DATAREFINI`/`DATAREFFIM` is the minimum period now open. No instalments are pre-generated (the generation requires `EXCEDENTEFIXO = 'N'`, OBJ:11772).
- **When it is billed.** The contract Caso appears among the pre-bill candidates when `DATAREFFIM` falls in the operator's hours period, even with no hours (`VW_PASTASTIMESHEET` branch "Casos Mãe de Contrato de Valor Mínimo", ATU:4665-4692, `data = datareffim`); a zero pre-bill of a minimum Caso is kept (`fnVerificaPreFaturaZerada`, `BCSFaturamento/Units/uFaturamento.pas:3936-3946`).
- **Which hours.** Only time entries dated **inside the reference period**, of the contract Caso and its children (ATU:4721, 4774), whatever the operator's period.
- **The amount** (OBJ:12759-12782): `excess` as above, then the minimum is added back on the same invoice. With V: `max(hours − VALORBASE, 0) + VALORBASE × (1 − LIMHORADESC/100)`, i.e. `max(hours, minimum)` with no %. With H: `VALORBASE + (hours − LIMHORADESC) × average hourly value`, i.e. a fixed fee that includes an hour allowance, with the excess billed on the same invoice.
- **Closing the period.** After the invoice, a billed row for the period is written to `FAT_CONDVENCIMENTOS` (OBJ:11599-11700) and the Caso's `DATAREFINI`, `DATAREFFIM` and `DATA_VENC` move forward by `PERCOBFIXO` months (OBJ:11702-11707). Cancelling that invoice deletes the row and moves the period back (`SJ/BCSCadastro/Scripts/Atualizacao/02 - Objetos BCSCadastro Versao Atual.sql:891-904`).
- **No carry-over.** Nothing is carried between periods: each period is compared with its own minimum.

**Fixed fee shared by several Casos** (`PESO_CONTRATO`): with the preference `DIVISAOCASOSMISTO = 'S'`, a Misto contract's fixed instalment is printed per Caso in proportion to each Caso's share of the hours' value in the instalment's period (`CPesoContratoMisto`, OBJ:12591-12621, applied at OBJ:12790-12797; `CValorFixo` multiplies by the weight, OBJ:12623-12625), and Casos with no hours are dropped from the invoice unless they are the contract Caso (OBJ:12799-12808). This only presents the invoice; reporting revenue per Matter is the Analytics allocation (`docs/legacy/analytics-allocation-summary.md`, ADR-0045 §8).

**LegalDesk 12.** The BackOffice rule stores the same terms (`PERIODIC_COB_FIXO`, `PERIODIC_COB_EXCEDENTE_FX`, `TIPO_COB_EXCEDENTE_FIXO`, `LIMITE_HORAS_EXCEDENTE_FX`, `PERC_DESC_EXCEDENTE_FX`, `FIXO_EXCEDENTE_FX`, `DATA_REF_INICIAL_FX`/`_FINAL_FX`; `LD/Model/Models/BackOfficeRegraFaturamento.cs:331-380`), but nothing computes them: its Pre-bill engine bills hours only and lists fixed fees as the next slice (IA `BackOffice/07-o-que-nao-esta-pronto.md:29`). There is no LegalDesk 12 port to follow; SISJURI is the reference.

### 4.8 What stops a pre-bill

- **SISJURI v11 stops the whole run.** Blocking conditions raise an Oracle error that aborts the emission: two currencies in the rate tables of a Caso's hours ("Verificar as moedas da tabela de honorarios do Caso", OBJ:8255); a draft or invoice whose discount is negative or above the fees, or whose net value is zero or negative (trigger `SSJR.TBI_MINUTA_VALIDA_VALORES`, ATU:11189-11250: "O desconto na fatura não pode ser menor que zero ou maior do que o valor de honorários"). Casos wholly above their cap are silently left out (OBJ:9624-9625). No list of what failed is kept.
- **LegalDesk 12 BackOffice keeps a list: "problemas de emissão".** Table `FAT_EMIS_PROBLEMA_BKO` (BO:10621-10672, comments BO:10814-10833): "uma Regra que não emitiu sob um conjunto de parâmetros. Uma linha por (licença, parâmetros, Regra), reaberta, nunca duplicada" (unique BO:10658). It records the batch, the user who emitted, the attempt number, the type (`TARIFA_AUSENTE`, `COTACAO_AUSENTE`, `ADMISSAO_RECUSADA`, `FALHA_TECNICA`, `NAO_INICIADA`, BO:10662), a coded reason, the step, the number of records to adjust (`QTD_AJUSTES`, with detail in `FAT_EMIS_PROBLEMA_AJUSTE_BKO`) and its state (`ABERTO`, `EM_RETENTATIVA`, `INCERTO`, `RESOLVIDO`, `SEM_ITENS`, `DESCARTADO`; resolved only with the Pre-bill that resolved it, dismissed only with who and when, BO:10664-10665). A rule that will not emit (missing rate table or exchange rate) goes straight to the list; **"Retentar"** re-emits the rules with open problems in a successor batch with the stored parameters, and the user may dismiss a row (IA `BackOffice/10-estados-e-regras.md:72`; `BackOffice/12-decisoes.md:30`). The rest of the batch proceeds (status `PARCIAL`, IA `BackOffice/receitas/01-emitir-pre.md:76`).
- LegalDesk 12 also lets the user **confirm a missing rate** so the entries enter the Pre-bill at zero, flagged pending, and are revalued later (IA `BackOffice/12-decisoes.md:28`; `10-estados-e-regras.md:74`).

## 5. "Junção" is not a billing grouping

**Junção de Alocação** (`CAD_CASOJUNCAOALOCACAO` + `_CASO`, in both products) groups Matters, across Clients, by a month range with an allocation percentage, to share *received revenue* in management reports (IA `manual-gerencial/index.html:183, 191`; I01:24602-24690, comment "agrupamento da receita/trabalho de vários casos na alocação, independente do cliente"; SJ `BCSCadastro/DMs/JuncaoAlocacaoDM.dfm:10-18, 84-94`). Overlapping periods are refused (`LD/Rule/Gerencial/ValidaCasoEmJuncaoPeriodo.cs:14-17, 63`; SJ `JuncaoAlocacaoF.pas:70-87`). **No SISJURI billing code reads it** (no hit in `BCSFaturamento`). The sync comments it "Junção de Contratos" (S05:5657-5683), which is misleading. It belongs to management reporting, not to Billing Arrangements; `docs/legacy/client-matter-mapping.md` §3.2 lists `ValidaCasoEmJuncao` under "Billing module", which should read "management reporting".

## 6. Sync SISJURI v11 → LegalDesk 12

Only `CAD_CONTRATO` is synced; the sync never touches `CAD_REGRA_*` (no hit for `regra_fat` in S05).

- **Trigger** `ssjr.cad_taeiud_caso_contrato` on `rcr.pasta` (S05:26497-26501) → `ldesk.sis_pd_atualiza_contrato` (S05:35020).
- **`RCR.PASTA` → `CAD_CONTRATO`** (cursor `CContratos_SSJR`, S05:35028-35087): `titulo` → `nome`; `decode(situacao,'E','N','S')` → `ativo`; `cod_cliente||'/'||pasta` → `codigo`; `enc_honor`/`enc_desp` → `encerramento_cobranca_hon/desp` (**`_tab` comes from `enc_desp` here but from `enc_honor` in `CContratos_LDESK`**, a Suspect); `moedalimitehora`, `valorlimitehora`, `tipocobexce`, `valorlimitefat`, `moedacond`, `valorbase`, `descpadrao`; `limhoradesc` → `limite_horas` (H) or `perc_desconto_misto` (V); `valor_disponivel = rcr.Limite(fn_retornavalfaturado + saldoinicialhora, valorlimitehora)`; `tipocob` is a CASE over the fee flags: Misto, Hora, Valor Limite, Valor Mínimo, Hora e Fixo, Partido Fixo, Parcelamento, Não Cobrar; `pascsituacaocadastro` → `situacao`.
- **Which contract a Caso belongs to** (`CCasos_SSJR`, S05:35089-35104; view `SSJR.LDESK_VW_CASOS_FAT`, S05:848-910): `decode(pastamaefilho, -1, decode(contrato, -1, pasta, contrato), pastamaefilho)`. So **every Caso has exactly one contract**: its mother/child mother, else its contract mother, else itself.
- **Matter fields** (S05:5150-5195): `id_clientepagador = cod_cliente||'/'||cod_endereco`; `tabccodigo` → `id_tabelaservico`; currency and languages; `id_tipohonorario` → `id_tipocobranca`; `despesas=3` → `cobrar_despesas='N'`; `cobrartabelado=2` → 'N'; `contrato='S'` when `pastamaefilho = pasta`. `TIPO_CONTRATO` 'A' (agrupamento) vs 'C' (caso mãe padrão) (I01:6916; S05:7483-7600).
- **Payors:** `rcr.endereco` → `CAD_CLIENTEPAGADOR`, one per Client address (S05:5060-5131). Multi-payor shares travel per entry (`ssjr.Time_Sheet_Fatura.percentual` → `fat_timesheet_pagador`, S05:5534-5561, 7107-7120), not as a payor list.
- **Instalments:** `ssjr.fat_condvencimentos` → `CAD_CASO_PARCELAS` (S05:6273-6334). **Suspect:** the insert passes `data_final, data_inicial` into `(data_inicial, data_final)` (S05:6328-6333).

## 7. What is per Matter, per grouping, per Client

| Setting | SISJURI v11 | LD12 integrated | LD12 BackOffice rule |
|---|---|---|---|
| Fee type, fixed fee terms, instalments, caps | Caso (mother's when grouped) | Contract (copy) + Matter instalments | **Rule** |
| Payors and shares | Caso (mother's when in contract) | Matter (one payor) | **Rule** |
| Invoice contacts / copies | Caso (`COPIAFATURA`) | Payor address contact (ADR-0035) | **Rule payor** (`ID_CONTATO`, `EMAIL_ENVIO`) |
| PO number | — | — | **Rule payor** |
| Currency, languages, billing office, partner, payment, account, report | Caso | Matter (currency, languages) | **Rule** (+ payor overrides) |
| Discount | Caso | Matter | **Rule** + per Matter in rule + per payor |
| Bill expenses / services; billing stopped | Caso | Matter + contract | **Rule** |
| Non-billable activity / expense types | Caso and Client | Contract | **Rule** (copied from Client) |
| Rate table, tariff, rate exceptions | **Caso** | **Matter** | **Matter** |
| Service table | **Caso** | **Matter** | **Matter** |
| Success fee | **Caso** | **Matter** | **Matter** |
| Time / expense blocks | **Caso** | **Matter** | **Matter** |
| E-billing | **Client** | **Client** | **Client** |
| Defaults for new records | Client | Client | Client (inherit when empty) |

## 8. Suspects found

1. LD12 `PercentualSomaPagador` allows a single payor at 100% (placeholder), contradicting the DDL that allows many (`PercentualSomaPagador.cs:21-43`; BO:5482-5495).
2. LD12 Provisional/Definitive status isn't recomputed when a Matter is added or a field filled (`ValidaCadastroDefinitivoRegraFaturamento.cs:19, 82-83`).
3. LD12 fee-type change leaves pending instalments of the old type (`AtualizaCondFatRegraFaturamento.cs:15`).
4. Sync maps `encerramento_cobranca_tab` from different SISJURI columns in two cursors (S05:35028-35087).
5. Sync swaps instalment reference dates (S05:6328-6333).
6. SISJURI accepts a Caso with no payor rows (total empty) and checks the total only when the tab is left (`CasoMultipayerFA.pas:117-141`; `CasoF.pas:461-471`).
7. SISJURI never applies the rounding remainder of a spread invoice discount (uninitialised `vliTotDescRateado`, OBJ:13124, 13238, 13246; §4.6).
8. *(Revised 2026-11-29; the first read was incomplete, §4.7.)* SISJURI computes the Misto excess over the whole hours period emitted, which the help says is the excess frequency (RTF:2844), against one allowance. With an hour allowance (H) the firm types the allowance for that period, so it is right. With a value allowance (V) the allowance is `VALORBASE`, one fixed instalment: when the excess frequency is longer than the fixed frequency (monthly fixed, quarterly excess), billing a quarter subtracts one month's fixed fee, not three (OBJ:12759). `PERCOBEXCEDENTE` is never read by the arithmetic, only required (OBJ:11777-11779). Whether firms rely on this combination was the Spec's question 3; *decided 2026-11-29*: migrated arrangements keep the single-instalment allowance with Data Issue `misto-allowance-one-instalment` (Spec §4.3, §8).
9. SISJURI's Valor Mínimo picks only time entries dated inside the Caso's current reference period (ATU:4721, 4774). An entry recorded late, dated in a period whose minimum was already billed, is never offered again by pre-bill emission on that Caso (only a manual inclusion in a pre-bill, `OperacaoPreFatIncluirTimeFA`, could bill it; not checked). *Decided 2026-11-29:* the platform recomputes the billed period and bills only the difference, an Intentional Divergence (Spec §4.2).

## 9. Implications (decided in ADR-0045)

- A Billing Arrangement entity in Billing, one Client, one or more of its Matters, with the settings LD12 put on the rule; Payors and Invoice Contacts move to it from the Matter.
- Rates, success fees conditions, service table and blocks stay on the Matter, as in every legacy shape.
- A Matter may be in several arrangements, one per kind of billable item (the product owner, 2026-11-29): SISJURI's expense and flat-fee groupings (§4.2) and LegalDesk 12's several rules per Matter (§2.3) are both cases of it.
- SISJURI's discounts (§4.6) are kept and every discount is shown on the invoice.
- Junção de Alocação is left to management reporting, and so is splitting a shared fixed fee among Matters for reports: both belong to Analytics, built later on SISJURI's "Alocação de Receita, Custos e Despesas" (summarised in `docs/legacy/analytics-allocation-summary.md`).

## Not found (searched)

Update 2026-11-30: the owner printed part of SISJURI's database code (`make legacy-structure`); `RCR.FNLIMITE`, `SSJR.FAT_SALDOLIMITE`, the correction and conversion functions, `CAD_PADRAOCLIENTE` and `PDATUALIZACASOS` are settled in `billing-open-points-research.md` (§a, §b, §f, §h). `RCR.LIMITE` is still not printed.

- The LD12 billing engine's code (only its HTTPS contract, `LD/WebAPI/MotorFaturamento`).
- Base DDL of `RCR.PASTA` and `RCR.CLIENTE` (only deltas; columns come from form SQL), `RCR.LIMITE`, `RCR.VW_PASTASHD`, `SSJR.FAT_FN_CALCULAVALORHORA_CAD`, the `CAD_PASTA_HIST` triggers.
- Validity dates, invoice periodicity or e-billing fields on the LD12 rule.
- Any doc that says whether a Matter in two LD12 rules is intended.
