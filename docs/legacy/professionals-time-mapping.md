# Professionals and time entries: legacy field mapping and business rules

> **Corrections from a second pass over the code (2026-11-29).** The Professionals slice uses them; see `docs/specs/professionals.md`, "Decided from the legacy code".
> 1. **LegalDesk 12 does have Category names per language.** The BackOffice adds `CAD_IDIOMA_CATEGORIA` with its own screen, though nothing reads it. SISJURI v11 prints `SSJR.CAD_IDIOMA_CATADVG` on pre-bills in the Matter's language.
> 2. **`CAD_PROFISSIONAL` has an `ATIVO` column** (BackOffice, `BackOffice LegalDesk 01 - Estrutura Dados.sql:1497`). No code uses it: "active" is always `DATA_SAIDA IS NULL`. Any end date blocks time entries at once, even a future one (`Rule/Faturamento/LancamentoProfissionalInativo.cs:28-43`).
> 3. **`CAD_RESUMOHISTORICO.VALOR_HORA` is the Category's rate in the firm's standard rate table**, converted to the official currency (`ssjr.gerenc_fn_valorhora`, `Sync com Sisjuri.sql:927-979`). It is not a cost rate.
> 4. **The partner flag** is the Professional's, not the Category's. It is versioned in SISJURI (`SSJR.CAD_ADVOGADO_HIST`, behind the view `RCR.ADVOGADO_ANOMES`) and in the BackOffice history, but not in the install's `CAD_RESUMOHISTORICO`.
> 5. **`LIMITE_HORAS` is hours per day for any Category** (rule `TimesheetEstagiario`, despite its name). **`META_HORAS` is monthly hours** for managerial allocation only. **`META_PADRAO` has no reader.**
> 7. **Timesheet cut-offs are not per Office** (corrects 3.6). Preferences resolve per user, screen and profile, then general (`Model/Services/PreferenciaUtil.cs:102-148`); the Office only supplies holidays and working days. The install ships the monthly (`'S'`) and weekly (`'SEG'`) cut-offs switched on, and every active cut-off is enforced.
> 6. **`VIRTUAL = 'S'` Professionals** are placeholders the Protheus integration creates for unallocated managerial amounts ("Não Alocados", SIGLA `ESC`). They are not people.

Sources (no customer data present or used):
- **DDL** = `/mnt/e/Projetos/_trunk/LegalDesk/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql` (CAD_PROFISSIONAL :5916, CAD_CATEGORIA :4826, CAD_ESCRITORIO :4599, CAD_GRUPOJURIDICO :4689, CAD_TIPOATIVIDADE :4034, CAD_IDIOMA_ATIVIDADE :4205, CAD_AREA_ATIVIDADE :4318, FAT_TIMESHEET :10463, FAT_TIMESHEETVINCULADO :10715, sis_cronometro :10920, FAT_TIMESHEET_FLUXO_APROV :10999, FAT_TIMESHEET_PENDENCIA :13079, cad_tabhonor :7668, _hist :7707, _cat_hist :7815, CAD_CLIENTEPART :6577, cad_casopart :6989, cad_tipooriginacao :5564, cad_grupots :5625, cad_grupotsprofissional :6115, CAD_GRUPOJURPROFISSIONAL :6146, CAD_RESUMOHISTORICO :26301, cad_feriado :7202, FAT_EXCECAO_CORTE_TIMESHEET :27752, SIS_USUARIO :209).
- **DDL-BO** = `.../BackOffice LegalDesk 01 - Estrutura Dados.sql` (CAD_PROFISSIONAL_HISTORICO :1795, CAD_PROFISSIONAL_AUSENCIA :1678, CAD_TABHONOR_CAT_VLRS :3592, faixa tables :3901/:3998, CAD_CASO(_HIST).TIPO_TARIFA_HORA :9246-9300, FAT_TIMESHEET.ID_PREFAT_BKO :9158).
- **SYNC** = `.../Instalação LegalDesk 05 - Sync com Sisjuri.sql` (RCR.CATADVG trigger :27008, RCR.ADVOGADO :27051, RCR.ATIVIDADE :26784, RCR.ESCRITORIO :26884, RCR.PARTPAS :30066, RCR.TIPOORIGINACAO :29678, RCR.TIME_SHEET triggers :2969 and :28500, package procs PD_TimeLD :12094, PD_TimeLD_tabh :12307, PD_Time_SSJR :13209).
- **MAN-ADV** = `/mnt/e/Projetos/_trunk/LegalDesk/.ia/manual-advogado/index.html` (Timesheet Lançamento, Visões). **MAN-CAD** = `.ia/manual-cadastros/index.html` (Grupo de Trabalho, Tipo de Originação). **RULES** = `.ia/rules.md`; **ACHADOS** = `.ia/rules-achados.md`. **BKO** = `.ia/BackOffice/10-estados-e-regras.md`, `11-calculos.md`, `12-decisoes.md`. **VUE** = `.claude/skills/vue-prefatura/timesheet.md`.
- **SSJR-FAT** = `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql` (`fat_fn_calculavalorhora` :10455, `fat_fn_calculavalorhora_CAD` :10994). **BCS** = `/mnt/e/Projetos/sisjuriv11/BCSCadastro` (`DMs/ProfissionalDM.dfm`, `DMs/CategoriaProfissionaisDM.dfm`).

Classification: **CORE** = every firm needs it; **CONF** = choice list or Tenant Setting; **CF** = Custom Field candidate; **DROP** = technical, obsolete, derived or another slice. Vocabulary follows `GLOSSARY.md` / `docs/terminology.md` (Time entry, Narrative, Billable, Activity type, Office, Practice group, Rate table). Terms the glossary lacks and that this slice needs: **Professional**, **Category**, **Time entry**, **Activity type**, **Origination share**, **Rate table**. They should be proposed as glossary entries before use in code.

---

## 1. Entity map

```
CAD_PESSOA (Person)  1 -- 0..1  CAD_PROFISSIONAL (Professional; ID_PESSOA NOT NULL)
SIS_USUARIO (User)  0..1 -- 0..1  Professional   (SIS_USUARIO.ID_PROFISSIONAL, nullable; no FK back)
Professional N -- 1 CAD_CATEGORIA (Category)            (NOT NULL)
Professional N -- 0..1 CAD_ESCRITORIO (Office)          (nullable in DDL; required by cut-off rules)
Professional N -- 0..1 CAD_GRUPOJURIDICO (Legal/practice group; belongs to one Office; has a responsible Professional)
Professional 1 -- N monthly snapshots: CAD_RESUMOHISTORICO (install) / CAD_PROFISSIONAL_HISTORICO (BO)
Professional N -- N CAD_GRUPOTS (Work Group, role Integrante/Responsável) via cad_grupotsprofissional
Professional 1 -- N CAD_PROFISSIONAL_AUSENCIA (BO), FAT_CASO_FAVORITO, sis_cronometro (timers)
Client/Matter -> Professional: responsible, requester, reviewer, originator, closer, reopener, billing contact
Client/Matter 1 -- N origination shares: CAD_CLIENTEPART / CAD_CASOPART (ID_PESSOA, ID_TIPOORIGINACAO, %), CAD_CASOPART_HIST (monthly)
FAT_TIMESHEET (Time entry) N -- 1 Matter, N -- 1 Activity type, N -- 1 Professional (worked), N -- 1 Professional (_REV), N -- 1 Practice group
   0..1 FAT_TABELADO (flat-fee service), 0..1 pre-bill, 0..1 fixed-fee review, 0..N FAT_TIMESHEETVINCULADO, 0..N FAT_TIMESHEET_FLUXO_APROV (rejection reasons), 0..N FAT_TIMESHEET_PAGADOR (value per payer)
Rate table: CAD_TABHONOR (sigla, currency) 1--N CAD_TABHONOR_HIST (monthly validity) 1--N CAD_TABHONOR_CAT_HIST (hourly value per Category)
```

Cardinalities and answers:
- **Is every Professional a User? No.** The glossary already says so. `SIS_USUARIO.ID_PROFISSIONAL` is nullable and a Professional can exist without a User (DDL :209-232). Linking a "vinculado" colleague who is not a User is refused with "O profissional {sigla} ainda não é usuário do sistema" (MAN-ADV, Timesheet Lançamento). The reverse also occurs: a User with no Professional cannot record time at all (rule `TimesheetManagedProfessional` throws if the `ProfissionalId` claim is missing, RULES :3039). **Every Professional is a Person** (`ID_PESSOA` NOT NULL, FK to CAD_PESSOA, DDL :5917). Name, tax id and e-mail live on the Person; the Professional holds only the work-related fields. A Person can be Professional and also Client/Payor/supplier (ADR-0024 roles).
- **Professional is also the "person" in origination.** `CAD_CASOPART.ID_PESSOA` comment: "pode ser um profissional/parceiro/fornecedor/cliente" (DDL :7030). MAN-CAD says the UI only offers Persons that are Professionals; rules `ParticipacaoExclusividadeSocio` silently skip a Person that is not a Professional (RULES :2562 observation).
- **Time entry worked-by vs billed-as.** `ID_PROFISSIONAL_TRAB` (who did the work) and `ID_PROFISSIONAL_REV` (both NOT NULL). The name suggests "reviewer", but the SISJURI sync maps TRAB to `cod_advg_real` and REV to `cod_advg`, and SISJURI defaults `cod_advg := cod_advg_real` when empty (SYNC :3079-3081). The rate lookup uses REV (`PD_TimeLD_tabh` :12307; BKO 12-decisoes §5 "valora pelo profissional revisado"). Copies set the Professional as their own reviewer (MAN-ADV Visões). **Uncertain**: REV is best read as "the Professional the time is billed under"; the actual human reviewer is the Matter's reviewer (`CAD_CASO.ID_PROFISSIONAL_REVISOR`). Domain Expert to confirm the meaning.
- **Office, Legal group.** Office = `CAD_ESCRITORIO` (belongs to a legal entity `ID_EMPRESA`; SISJURI RCR.ESCRITORIO; BO adds invoicing fields EMITENF, NIF, ...). Legal group (practice group) = `CAD_GRUPOJURIDICO` (SISJURI RCR.SETOR, keyed by office+sigla), has parent group `ID_GRUPOJURIDICO_SUP`, responsible Professional, `TIPO_EQUIPE`. A Time entry stores its own `ID_GRUPOJURIDICO` (NOT NULL), copied from the Professional's group **of the entry's month** (see 3.6). The Time entry has no Office column; the Office is derived from the group.
- **Work Group (Grupo de Trabalho) is not an org unit.** It delegates authority between Professionals: the Responsável of a group may record, change or delete time for the Integrantes, per flags (MAN-CAD Grupo de Trabalho; DDL cad_grupots :5625). It also drives timesheet review (who reviews whom), expenses approval, agenda, vacation, restricted Dossiers. For this slice only the "time on behalf of" and "reviewable set" meanings matter.
- **LD12 vs SISJURI v11.** SISJURI has no Person: `RCR.ADVOGADO` holds name, `advccpf`, OAB, rates inline; the sync creates a Person with type `F` and reuses code `cod_advg` as both Professional `CODIGO` and `SIGLA` (SYNC :27051-27133). SISJURI `RCR.CATADVG` = Category (carries `META_PADRAO`, `STATUS`, category-level share/rateio fields, `ASSINAFATURA`; BCS CategoriaProfissionaisDM). SISJURI has category names per language (BCS `IdiomaCategoriaFA`); LD12 has no such table (grep of DDL: none). SISJURI `RCR.TIME_SHEET` = Time entry, in **UT** (6 UT = 1 h) and status `N/F/W`; LD12 stores **minutes** and `P/F/W`. SISJURI `RCR.PASTA` = Matter, `PASTA_ANOMES` = Matter's rate table per month, `RCR.HONORARIO_ANOMES` = rate per Category per table per month.

---

## 2. Field tables

All LD12 rows also carry `ID_LICENCA` (DROP: Tenant = schema), `DATA/USUARIO_INCLUSAO/ALTERACAO` (platform audit, not fields), `ORIGEM_ALTERACAO` (sync flag, DROP), `CODIGO` (integration code, DROP except where it is the user-visible code), `CODIGO2` ("RECNO", DROP), `VIRTUAL` (placeholder row used by managerial allocation; DROP).

### 2.1 Professional (CAD_PROFISSIONAL)

| LD12 | SISJURI (RCR.ADVOGADO) | Type, req | Meaning / rule | Class |
|---|---|---|---|---|
| ID_PESSOA | (Person created by sync) | S50 NN | The Person (name, tax id, e-mail) | CORE |
| SIGLA | cod_advg | S10 NN, unique | Short initials; used in descriptions ("sigla" shortcut replaced by full name), UI, searches | CORE |
| APELIDO | apelido | S50 | Display/nickname; group-membership lists show it, else full name | CORE |
| OAB | oab | S20 | Bar registration number | CORE (Brazil; CF if non-BR Tenant) |
| ID_CATEGORIA | categoria | S50 NN | Category; sets daily-hours limit and rate (table value per Category) | CORE |
| ID_ESCRITORIO | escritorio | S50 | Home Office. NOT NULL commented out in DDL; cut-off rules refuse entries when missing | CORE |
| ID_GRUPOJURIDICO | setor (+escritorio) | S50 | Home practice group. Same remark | CORE |
| SOCIO | socio | S1 NN, N | Partner of the firm. Gate for responsible-attorney lists and partner-only origination types | CORE |
| REVISOR | revisor | S1 NN, N | Non-partner allowed to be a pre-bill reviewer / responsible on a Matter | CORE |
| TECNICO | tecnico (nvl recebe_rateio_desp) | S1 NN, S | "Technical" professional (keeps own cost vs spreads it); filters managerial reports; optional filter on the link-colleague list | CONF (needed for managerial slice) |
| RECEBE_RATEIO_DESP | recebe_rateio_desp | S1 NN, S | Receives firm-expense allocation | DROP here (Finance/Management) |
| DATA_ENTRADA | data_entrada | TSTZ NN | Hire date. Before it, no expected hours | CORE |
| DATA_SAIDA | data_saida | TSTZ | Leaving date; non-null = inactive: **no new/changed time entries** (RN-155), excluded from pickers | CORE |
| HORAS_DIA | horas_dia | NUMBER NN, 8 | Expected hours per working day; basis of daily "pending hours" % and managerial targets | CORE |
| PERC_REMUNERACAO_VARIAVEL | valor_medio | NUMBER | Variable-pay percentage (SISJURI name "valor médio") | DROP here (remuneration/HR; also uncertain) |
| COR | - | S30 | UI colour | CF/DROP |
| CODIGO_ASSOCIADO | - | S50 | Unknown integration code | DROP |
| Férias columns (INICIO/FIM_PERIODO_CONCESSIVO, PERIODO_VENCIMENTO, PARCELAS_RESTANTES, DIAS_SALDO, FERIAS_VENCIDAS, FERIAS_ACUMULADAS) | - | various | Vacation balance; rule `InserePeriodoConcessivo` (RULES :402) | DROP here (vacation slice) |
| (not in LD12 DDL; BCS only) | chapa, ord_hierarquica, sociots, partdistrib, reqaprov, inativa, bank/address fields, rateio-by-setor | | HR/finance/approval-hierarchy fields; not synced | DROP (Finance slice decides) |

Monthly history `CAD_RESUMOHISTORICO` (install) = per Professional per month range: VALOR_HORA, HORAS_DIA, DATA_ENTRADA/SAIDA, ESCRITORIO, GRUPOJURIDICO, CATEGORIA, RECEBE_RATEIO_DESP, TECNICO. BO `CAD_PROFISSIONAL_HISTORICO` is the same idea without VALOR_HORA, with SOCIO, written by rule `GerarHistoricoProfissional` (open row `AnoMesFinal = 9999-12`, closed at month change; RULES :891) and gap-checked on delete (`ProfissionalHistoricoPeriodo`, RULES :957). **CORE as concept**: Office, group, Category, partner flag and expected hours must be versioned by month because entries are classified, valued and allocated by the entry's month. `CAD_RESUMOHISTORICO.VALOR_HORA` is probably the Professional's cost rate (uncertain; not selling rate).

### 2.2 Category (CAD_CATEGORIA)

| LD12 | SISJURI (RCR.CATADVG) | Type, req | Meaning / rule | Class |
|---|---|---|---|---|
| NOME | descricao | S100 NN | Name | CORE |
| SIGLA | categ_advg | S10 NN, unique | Code shown in rate tables | CORE |
| ATIVO | status A/I | S1 NN | Inactive = cannot be chosen any more | CORE |
| LIMITE_HORAS | - | NUMBER | Daily hour cap per Professional of this Category (RN-194). Unit unclear (rule sums minutes; confirm hours vs minutes) | CONF |
| META_HORAS | - | NUMBER | Monthly hours target (managerial) | CONF |
| META_PADRAO | meta_padrao | NUMBER | Default target | DROP (duplicate of META_HORAS; uncertain) |
| TECNICO | 'S' | S1 NN | Technical category, for managerial reports | CONF |
| PERIODO_CONCESSIVO, DIAS_PERMITIDOS | - | NUMBER | Vacation rules (`ValidaDiasPermitidos`) | DROP here |
| (SISJURI only) participacao/rateiopratica/assinafatura/revisor/pctnumeroconta | | | Fee-share, invoice-signature, account fields | DROP (Finance/Billing) |

### 2.3 Activity type (CAD_TIPOATIVIDADE; i18n CAD_IDIOMA_ATIVIDADE; area link CAD_AREA_ATIVIDADE)

| LD12 | SISJURI (RCR.ATIVIDADE) | Type, req | Meaning / rule | Class |
|---|---|---|---|---|
| DESCRICAO | descricao | S100 NN | Name; one translated row per language in CAD_IDIOMA_ATIVIDADE (DESCRICAO, DESCRICAO_PADRAO). The entry shows it in the Matter's report language | CORE |
| DESCRICAO_PADRAO | descricao | S2000 | Default narrative applied when the Narrative is empty or still equals the previous language's default | CORE |
| COBRAVEL | cobravel / cobrarpadrao | S1 NN, S | **S** billable / **N** not billable / **Z** zero the time but still show the activity on the invoice. SISJURI `cobravel='N'` maps to **Z** (SYNC :26797) | CORE |
| PARTICIPACAO_CLI | part | S1 NN, S | Activity counts toward client participation; "protected" lines in pre-bill total changes (BKO 12-decisoes §6) | CONF |
| ZERA_TEMPO_REVISADO | - | S1 NN, N | When Tenant preference is on, entries with this type get reviewed time zero | CONF |
| ATIVO | status | S1 NN | Inactive types cannot be used and block editing old entries (RN-191) | CORE |
| CONFIGURACAO_IA, CONFIGURACAO_IA_EXTRA | - | S4000 | Narrative AI-validation config | DROP (vendor service; Automation if wanted) |
| CAD_AREA_ATIVIDADE (type to Practice area) | - | | Types linked to an area are offered only for Matters of that area; types linked to none are general use (RN-189) | CORE |
| CAD_CASO/CLIENTE/CONTRATO_TIPOATIVIDADE | | | Per Matter/Client/contract: activity types not billable (exceptions) | Billing slice |
| E-billing links (CAD_EBILLING*) | ebill_tpatv_relac | | UTBMS-style phase/task/activity | DROP/Billing slice |

### 2.4 Time entry (FAT_TIMESHEET)

| LD12 | SISJURI (RCR.TIME_SHEET) | Type, req | Meaning / rule | Class |
|---|---|---|---|---|
| ID_CASO | cod_cliente + pasta_real | S50 NN | Matter worked on. SISJURI `pasta` = billing Matter, may differ from `pasta_real` (child to parent mapping, transfers) | CORE |
| DATA | data (date only) | TSTZ NN | Day worked. New entries stored at 12:00 to avoid time-zone/DST day shifts (MAN-ADV Peculiaridades) | CORE (store a date, not an instant) |
| ID_PROFISSIONAL_TRAB | cod_advg_real | S50 NN | Who worked | CORE |
| ID_PROFISSIONAL_REV | cod_advg | S50 NN | Professional billed as / reviewer (see section 1, uncertain) | CORE |
| ID_TIPOATIVIDADE | codigo | S50 NN | Activity type | CORE |
| HORA_TRABALHADA | tempo_real | NUMBER(15,7) NN | Time worked, **minutes** in LD12; SISJURI **UT** (sync: `UT/6*60`) | CORE |
| HORA_REVISADA | tempo_fatu | NUMBER(15,7) NN | Reviewed/billable time (minutes); what is valued | CORE |
| HORA_PRODUTIVA | tempo_prod | NUMBER(15,7) NN | Productive time (managerial; must be <= worked, RN-211) | CORE |
| DESCRICAO | complemento | S4000 NN | Narrative shown to the client | CORE |
| OBSERVACAO | observacao | S2000 | Internal note | CORE |
| COBRAVEL | cobrar | S1 NN, S | Billable flag | CORE |
| SITUACAO | situacao (N/F/W) | S1 NN, P | **P** pending, **F** billed, **W** written off | CORE |
| FLUXO_APROVACAO | fluxo_revisao | S1 NN, P | **P** pending, **A** approved, **R** rejected (review flow) | CORE |
| REVISAO_FATURAMENTO | atvcrevisado | S1 NN, N | "Revisado": reviewed in billing/review screens; locks the entry | CORE |
| MOTIVO_REPROVACAO, ID_PROFISSIONAL_REPROVACAO, DATA_REPROVACAO, DATA_REENVIO_REVISAO | motivo/usuario/data_reprovacao | S4000 / S50 / TSTZ | Rejection note, who, when, resubmission date. Cleared when flow is not R (sync) | CORE |
| FAT_TIMESHEET_FLUXO_APROV (ID_MOTIVO_REPROVACAO to CAD_MOTIVO_REPROVACAO) | - | | Structured rejection reasons (list) | CONF (reason catalogue) |
| HORARIO_ESPECIAL | hor_especial | S1 NN, N | Worked in the small hours / special schedule | CONF (CF candidate) |
| COPIADO | - | S1 NN, N | Entry born from replicate/copy | DROP (derivable) |
| ID_TABELADO | ltbnnumlanc | S50 | Linked flat-fee service of the same Matter | Billing slice |
| ID_PREFATURA / ID_PREFAT_BKO, ID_REVISAO_FIXO, ID_WO, ID_SALDO_HORAS | numeroprefat etc. | S50 | Links to pre-bill, fixed-fee review, write-off batch, hours balance | Billing slice (links, not fields of entry) |
| ID_ANDAMENTO, ID_COMPROMISSO | - | S50 | Origin: Dossier event / calendar commitment | CORE if Dossier slice exists (optional link) |
| ID_GRUPOJURIDICO | escritorio + setor | S50 NN | Practice group of the Professional in the entry's month; auto-filled (RN-197) | CORE |
| ID_EBILLING* (4 cols) | id_fase/tarefa/atividade/documento | S50 | E-billing classification, required only if Client uses e-billing (RN-210); else wiped (RN-161) | CF/Billing slice |
| VALOR_HORA, ID_MOEDATABH | valor (total), moeda_tabh | NUMBER(17,4), S50 | **Derived**: hourly value and rate-table currency stored at entry time/sync; SISJURI stores total value, LD12 derives rate = value/(reviewed UT) (SYNC :13276) | DROP as input; store computed value on Pre-bill line |
| CORTE_GERENCIAL | - | S1 NN | Included in managerial allocation cut | DROP (Management) |
| DATA_SYNC, USUARIO_ALTERACAO_HORA_PROD | - | | Sync stamp; who changed productive time (RN-198) | DROP / audit |
| (not a column) | | | Entry language = Matter's report language, not stored (ADR-0024: Custom Field if needed) | n/a |

Related small tables: `sis_cronometro` (timer: Professional, title, start, elapsed seconds, active, JSON of form fields; CONF-free, CORE if timers are in scope), `FAT_CASO_FAVORITO` (Professional x Matter favourites, CORE-lite), `FAT_TIMESHEETVINCULADO` (shared entries: origin entry, colleague, entry created for them, SINCRONIZA_TEMPO/DESCRICAO, SITUACAO), `FAT_TIMESHEET_PENDENCIA` (day-pending items from Dossier events, commitments, notifications, e-mail, shared entries), `FAT_EXCECAO_CORTE_TIMESHEET` (cut-off exceptions by Client/Matter/Professional/date window), `sis_tsmonitor_desbloqueio` (one-off unblocks per user and month).

### 2.5 Origination (CAD_TIPOORIGINACAO, CAD_CLIENTEPART, CAD_CASOPART)

| LD12 | SISJURI | Meaning / rule | Class |
|---|---|---|---|
| TIPOORIGINACAO.DESCRICAO, ATIVO | RCR.TIPOORIGINACAO descricao, status | Type name | CORE |
| .TIPO CL/CA/A | tipo C/P/A | Applies to Client (CL), Matter (CA) or both | CORE |
| .OBRIGATORIO | obrigatorio | Every such type must be present on each Client/Matter (RN-162); Payor-only Clients exempt | CONF |
| .SOMAORIGINACAO | somaoriginacao | Shares of that type must sum exactly to this total (RN-168); 0 = no check | CONF |
| .INCLUSAOSOCIO | incsocio | Only partners may hold this type (RN-166) | CONF |
| .PRAZOVALIDADE | prazovalidade | Validity in days; fills the end date from the start date (RN-151 area; `CasoParticipacaoPrazoDataOriginacao`, RULES :2233) | CONF |
| CLIENTEPART/CASOPART.ID_PESSOA | RCR.PARTCLI / PARTPAS `cod_advg` | Person (Professional) who holds the share | CORE |
| .PARTICIPACAO | participacao | Percent, 0.01 to 100 | CORE |
| .TIPO I/E | always 'I' on sync | Internal vs external (partner/supplier) | CORE (flag) |
| .DATA_INICIAL / DATA_FINAL | data_inicial/final | Validity window; start defaults to open date; start required if end set; start <= end | CORE |
| CASOPART_HIST | - | Monthly snapshot (ANO_MES_INICIAL/FINAL) for management reports | DROP (derive) |
| UNIQUE (caso, tipo originação, pessoa) | | One share row per holder and type | CORE |

Matter/Client role columns (already in the Client/Matter mapping): `CAD_CLIENTE.ID_PROFISSIONAL_RESP` (NN), `CAD_CASO.ID_PROFISSIONAL_RESP/SOLIC/REVISOR/ORIGINADOR/ENCERRAMENTO/REABERTURA`, BO `CAD_CLIENTE.ID_PROFISSIONAL_COBRANCA`. Rule: Matter responsible must be an active partner or reviewer (MAN-CAD).

### 2.6 Rate table (needed to value entries; billing slice owns it)

`CAD_TABHONOR` (SIGLA unique, ID_MOEDA) > `CAD_TABHONOR_HIST` (ANO_MES_INICIAL/FINAL; unique sigla+period) > `CAD_TABHONOR_CAT_HIST` (ID_CATEGORIA, VALOR_HORA NUMBER(17,4); unique per hist+category). BO adds current values `CAD_TABHONOR_CAT_VLRS` and **bands** (`CAD_TABHONOR_FAIXA_HISTORICA` with `..._HIST_VLRS`: ranges with own currency and value per category). The **Matter** points to a table (`CAD_CASO.ID_TABELAHONORARIO`, monthly in `CAD_CASO_HIST`), default from the Client. No rate is stored per Professional in LD12; the Professional's rate is the Category's value in the Matter's table for the entry's month. SISJURI has the same shape (`PASTA_ANOMES.tabela`, `HONORARIO_ANOMES` by category) plus per-Matter exceptions (section 4).

---

## 3. Time entry lifecycle

### 3.1 Statuses (three independent axes)
1. **Billing status** `SITUACAO`: P pending (born), F billed, W written off. Entries not in P cannot be edited or deleted (RN-158); SISJURI trigger refuses deleting non-pending entries (SYNC :2995) and entries linked to a valid draft invoice ("minuta").
2. **Review flow** `FLUXO_APROVACAO`: P, A, R. Rejected entries show reasons, note, reviewer, date; the Professional may answer with a justification (JUSTIFICAR, up to 4000 chars; raises a high-priority notice to the reviewer; flags "Possui justificativa / Justificativa aceita"). Deleting a rejected entry deletes its reason history (RN-156). A SISJURI trigger that would force A/P from the "revisado" flag is dead code (`1=2`, SYNC :1602).
3. **"Revisado" flag** `REVISAO_FATURAMENTO`: set by billing/review screens; once set the entry is locked outside the review screens (RN-157).
Additional lock: linked to a pre-bill (any state; checks the stored link, not the payload) (RN-159, BKO 10 §6) and absorbed by a fixed-fee review (RN-195).

### 3.2 Who can edit or delete, by stage
- Pending, unreviewed, not in a pre-bill: the owner Professional (and managers, see 3.7) can create, change, delete, subject to every date/block rule below.
- In a pre-bill: only the review/pre-bill screens, and only the reviewer of that Matter's pre-bill or someone with the `ALTERAR` grant, while the pre-bill is in P (or AF/R with the grant) (BKO 10 §3; VUE §3.4). Editable there: reviewed time, productive time, Narrative, date (within the pre-bill period), Professional billed-as, activity type, transfer to another Matter, zero, mark reviewed, restore original (BKO 12 §4).
- Reviewed, billed, written off, in fixed-fee review: not editable by the Professional; only specific review fields (description, productive time, situation) via the review screens.
- Copying/replicating: new entry with worked time kept, reviewed and productive set equal to worked, reviewer = the Professional, no pre-bill / flat-fee / hours-balance / Dossier-event / commitment links; "copied" flag set on copy and replicate-by-Matter. Replicate by date range can use office working days (office holidays). Transfer changes the date of the same entry and removes accepted shared-entry links.

### 3.3 Time units
- Stored in **minutes** (decimal 15,7) in LD12 (RULES Timesheet24Horas :2849, BKO 11 "Tempo é sempre em minutos"); SISJURI stores **UT** (6 UT = 1 h; sync converts, SYNC :12150 and :13255).
- Preference `TEMPO_TS`: `HM` hours:minutes (default; "0800"), `UT` units (3 digits), `HF` fractional hours. `UT_QUANT_MINUTOS` (default 10) = minutes per UT. **Rounding**: on save, worked, reviewed and productive times are rounded **up** to a multiple of the UT, except under `HF` (RN-200). Example: 12 min with 10-min UT becomes 2 UT. Worked, reviewed and productive start equal; deliberate review adjustments are not overwritten. `TEMPO_TS_FAT` sets display in billing screens only.
- Rule inconsistency: `TimesheetHoraTrabalhada` (RN-201) rounds by UT even under `HF` while RN-200 does not (RULES :3031 obs.).

### 3.4 Billable vs non-billable
Entry flag `COBRAVEL` (default S) plus the Activity type's `COBRAVEL` (S/N/Z). With preference `ZERAR_TEMPO_REVISADO_TS` on and an activity that is not billable (criterion differs with Protheus integration), reviewed time is zeroed and pre-bill value becomes 0 (RN-192; buggy, see section 5). Marking "not billable" in review zeroes value but keeps reviewed time (BKO 12). Matter/Client/contract can list non-billable activity types (billing slice).

### 3.5 Narrative and language
Narrative required, up to 4000 chars; Observation internal up to 2000. Helpers: suggestion from the Matter's own entries (first of month to yesterday), shortcuts replacing a Professional's sigla by full name (default F8) and replacing dictionary terms (default F9; table `CAD_TERMOS_SUBSTITUICAO`), optional AI validation (`VALIDACAO_TOTVS_DTA`; vendor-specific). Activity type list is shown in the Matter's report language and restricted to the Matter's practice area; default narrative of the type in that language fills an empty/untouched field. A flag/banner warns the Professional to write in the Matter's language.

### 3.6 Dates, blocks and closed periods
- **Future dates refused** (in the Professional's time zone, `SYS_TIMEZONE`) except Matters of the Client in `CLIENTE_TEMPOCOMP` (RN-196).
- **Max 24 h per Professional per day** (RN-187) and **Category daily cap** (RN-194). Both compare exact date instants (risk, see 5).
- **Matter blocked** for time: `CAD_CASO.BLOQUEIA_TIMESHEET` refuses create/change/delete (RN-137).
- **Matter closed**: refused when closed and tolerance exceeded; closed Matters stay selectable for `QTD_DIAS_ENCERRAMENTO_CASO` days (default 0) (RN-139). Matter-dropdown also shows closed Matters whose close date >= entry date (replicate).
- **Already pre-billed/invoiced period**: date <= last pre-bill (fees > 0) or invoice period end of the Matter or parent Matter: refused for insert/update/delete, comparing both new and stored date (RN-140, RN-141). SISJURI has preference `INCLANCTOPERIODOPREFAT` per Client to allow it (SYNC :2998).
- **Cut-off by Office** (four variants; Professional must have an Office): by date (RN-203), monthly with tolerance (RN-204), weekly (RN-206), sliding window of N days with optional "no gaps" block (RN-205). Exceptions: `FAT_EXCECAO_CORTE_TIMESHEET` (Client/Matter/Professional/date window), one-off unblocks (`sis_tsmonitor_desbloqueio`), special periods for rejected/returned entries (`CORTE_FLUXO_REVISAO`, `CORTE_PERMITE_EXCECAO_POR_DATA`).
- Moving an entry to another month refused when `BLOQUEAR_ALTERACAO_DATA_TIMESHEET` = S (RN-188).
- Inactive Professional (has leaving date) cannot get entries (RN-155). Inactive Activity type: cannot create or edit (RN-191). Date must be in the Matter's activity-type area (RN-189).
- Office/group of the Professional for the entry's month: from `CAD_RESUMOHISTORICO`, else current Professional (RN-197); changing the date re-derives them.

### 3.7 Timers (cronômetro)
A timer belongs to a Professional (`sis_cronometro`: title, start, elapsed seconds, active, JSON of the draft form). Editing a running timer only updates the timer. Saving it as a time entry creates the entry and deletes the timer (RN-193); time is prefilled from elapsed time (including the running part).

### 3.8 On behalf of others and shared entries
Create/change/delete for another Professional needs Work Group authority (RN-202): group with module Timesheet where the actor is Responsável and the matching flag (include/change/delete on Equipe, or on Responsável peers when "see peers" is on) is on. UI asks for named confirmation. **Shared entries**: origin entry plus links; recipient accepts or declines; source edits copy Narrative/time to recipients still pending (RN-209).

---

## 4. Valuation (all of this is billing logic: **for the Domain Expert / Rule Catalogue**; described, not judged)

**LD12 + new BackOffice worker (BKO 11 §1-§3, 12 §5):**
1. Hourly value = value of the **Professional's Category in the Matter's Rate table** (table valid for the entry's month; band valid for the month overrides table and currency; Category as of the entry's month, history then current).
2. Matter-level tariff (`TIPO_TARIFA_HORA` on Matter and monthly in `CAD_CASO_HIST`): **N or empty** no own tariff; **F** (Único) replaces the table value with the Matter's `VALOR_TARIFA_HORA`; **L** (Limite) caps at the limit only if table value is strictly greater. F with no value: refused. L with no value: no cap.
3. Floor zero: negative becomes 0, no refusal. Rate not rounded.
4. Entry value = `valorHora x reviewedMinutes / 60`; preference `MODO_ARREDONDAMENTO_VALOR_TIMESHEET`: `R` raw (rounded per group), anything else rounds each entry to 2 decimals. Case gross = sum over groups (Matter, Professional, rate, Category, currency, index) of round(sum x index, 2).
5. Currency = rate table's (band's) currency; conversion by index/quotation happens at pre-bill level, per entry line.
6. Month without a Matter history row refuses the Matter (code) vs owner's stated fallback to previous month: unresolved conflict (BKO 12 §5 vs 11 §3).
7. LD12 stores derived `VALOR_HORA` and `ID_MOEDATABH` on the entry; no rate exists for a missing table (stored 0).

**SISJURI v11 `fat_fn_calculavalorhora` + `_CAD` (SSJR-FAT :10455-:11050):**
- Inputs: table value of the Category for the month (`HONORARIO_ANOMES`, table from `PASTA_ANOMES` for the month), **exception by Category** (`CAD_EXCHONCATEG_HIST`: regra, valor, month range) and **exception by Professional** (`CAD_EXCHONPROF_HIST`: regra, valor, `cumulativo` S/N, month range), Matter hourly value `valor_hora` and `TPVALORHORA`.
- Order: base = table value (if Professional rule is `C`, the Category table value). Matter value = `valor_hora` of the Matter when `TPVALORHORA=F`, else base. Category adjustment: `F` fixed value; `V` Matter value + amount; `P` Matter value + percent; none = Matter value. Professional adjustment: `F` fixed; `V` amount added to the Category-adjusted value if cumulative S, else to the Matter value; `P` the same with percent; none = Category-adjusted value. If `TPVALORHORA=L` the result is capped at the Matter value. Negative becomes 0.
- Entry value = rate x reviewed UT / 6, via view `fat_vw_valorhoraadvg` (cod_cliente, pasta, billed-as professional, month, table); on failure value 0 and Matter currency (SYNC :3180-3194). History rows (`cad_pd_inserehistorico`) are created before revaluation.
- **LD12 DDL has no category/professional exception tables**; BKO 12 §5 states they are "out of the product". **Flag**: this drops behaviour customers on SISJURI may rely on; the Domain Expert must confirm.

---

## 5. Business rules (RN id from MAN-ADV unless noted)

Disabled/buggy markers from ACHADOS. "Std" = standard product rule; "Cond" = Tenant-configurable (Condition/Setting); "Drop".

| RN / rule | Trigger and effect | Candidate |
|---|---|---|
| 137 Caso bloqueado | create/change/delete entry when Matter `BLOQUEIA_TIMESHEET` = S: refuse | Std (the flag is data) |
| 139 Caso encerrado | Matter closed and tolerance days passed: refuse | Std + Setting (days) |
| 140 / 141 Pre-bill / invoice period | date <= last pre-bill/invoice end (own or parent Matter): refuse I/U/D | Std; SISJURI per-Client override = Cond |
| 155 Inactive Professional | Professional has leaving date: refuse I/U | Std |
| 156 Rejected cleanup | delete a rejected entry: delete reason history | Std |
| 157 Reviewed lock | U/D when stored flag reviewed: refuse (review screens may change only review fields). **Bug**: some sibling rules read the lock from the payload (ACHADOS :79) | Std |
| 158 Situation lock | U/D when situation <> P: refuse | Std |
| 159 Pre-bill lock | U/D when linked to pre-bill: refuse. **Bug**: legacy variant reads payload (ACHADOS :79) | Std |
| 161 / 210 E-billing | Client uses e-billing: phase, task, activity required, document auto-filled; else wipe | Cond (per Client) |
| 187 24h/day | sum of day > 24h: refuse. Exact-datetime match (RULES :2849) | Std |
| 188 Move to other month | refuse if preference S | Setting |
| 189 Activity x area | type not linked to Matter area (and not general): refuse | Std |
| 190 Flat-fee link | flat fee must exist, same Matter, not completed before entry date | Billing slice |
| 191 Inactive activity | edit with inactive type: refuse | Std |
| 192 Non-billable activity | zero reviewed time. **Bug**: tested variable never assigned; swapping to a billable type does not restore time outside Protheus (ACHADOS :14) | Setting |
| 193 Timer close | create from timer: remove timer | Std |
| 194 Category daily cap | sum of day > `LIMITE_HORAS`: refuse. Exact-datetime match | Cond (Category field) |
| 195 Fixed-fee finalised | U/D when absorbed by an active fixed-fee review | Billing slice |
| 196 Future date | date > today (user's zone) unless Client is `CLIENTE_TEMPOCOMP` | Std + Setting |
| 197 Group fill | insert without group: month history, else current, else refuse | Std |
| 198 Productive-time author | stamp who changed productive time (review/pre-bill screens). `TimesheetHoraProdutivaTolerancia` leaves status NotApplicable (ACHADOS :124) | Std (audit) |
| 199 Productive tolerance | change older than N months refused (0 = off) | Setting |
| 200 Time normalisation | round up to UT; sync three times | Setting (unit, mode) |
| 201 Suggest worked time | on entries created in review/pre-bill: worked = reviewed | Setting |
| 202 Manage others | on behalf of another Professional only with group authority | Std |
| 203-206 Cut-offs | four variants (date / monthly / weekly / N days + gaps). Throw on a misconfigured preference (ACHADOS :55); N-days scans every day on every I/U/D (:109) | Cond (choose one policy per Office) |
| 209 Shared entries sync | origin edits copy narrative/time to pending recipients; delete removes links. Paging bug on delete (RULES :2954) | Std |
| 211 Productive > worked | review screens only; refuse if preference on (default on) | Setting. Silent outside review screens (RULES) |
| 212 / 213 Matter without Professional remuneration | **Disabled** (both duplicates: `ValidaLacamentoEmCaso` x `ValidaLancamentoEmCaso`, ACHADOS :47) | Drop |
| `TimesheetAreaTipoAtividade` etc. | see 189 | |
| Origination: 151 dates, 162 mandatory type, 166 partner-only, 168 sum; `PercentualSomaOriginacao` has debug full-table load (ACHADOS :107); `ParticipacaoExclusividadeSocio` skips a holder that is not a Professional | Std with type flags as data | CONF |
| `GerarHistoricoProfissional` | on Professional I/U: keep monthly history; duplicate file `GerarProfissionalHistorico.cs` does not compile (ACHADOS :40) | Std (concept) |
| `ProfissionalAusenciaPeriodoUnico` | no overlapping absences per Professional | Std (if absences in scope) |
| `CodigoBackofficeProfissional` | when pref `LD_BACKOFFICE`=L, Professional code := sigla | Drop |

---

## 6. Preferences that change time-entry behaviour

| Preference | Effect | Default | Class |
|---|---|---|---|
| TEMPO_TS / UT_QUANT_MINUTOS / TEMPO_TS_FAT | entry format, UT size, billing display | HM / 10 / HM | Tenant Setting |
| REGRA_SUGESTAO_TEMPO_PRODUTIVO (T/R), SUGERIR_TEMPO_TRABALHADO, VALIDA_TEMPO_PRODUTIVO, TOLERANCIA_TEMPO_PRODUTIVO | productive/worked time suggestion and checks | T / N / on / 0 | Setting |
| ZERAR_TEMPO_REVISADO_TS | zero reviewed time for non-billable activity | N | Setting |
| BLOQUEAR_ALTERACAO_DATA_TIMESHEET | forbid moving entry to another month | N | Setting |
| CLIENTE_TEMPOCOMP | one Client allowed to book future dates | none | Setting (could be a Client flag) |
| PERIODO_CORTE_DATA / _MENSAL / _SEMANAL / _N_DIAS (+ _TOLERANCIA, _TOLERANCIA_SEMANAL, _N_DIAS_BLOQUEIO_POR_LACUNAS, CORTE_FLUXO_REVISAO, CORTE_PERMITE_EXCECAO_POR_DATA) | cut-off policy | none | Setting (one policy per Office) |
| SYS_TIMEZONE | zone for date checks | none | Setting |
| QTD_DIAS_ENCERRAMENTO_CASO | days a closed Matter still accepts time | 0 | Setting |
| MONITOR_TOLERANCIA | days before an entry counts as late | 3 | Setting |
| TIMESHEET_EXIBIR_TEMPO_REVISADO, VISAO_DIARIA_TS, VISAO_PREFERENCIAL_TS | UI only | N / P / M | per-user UI (DROP as Setting) |
| TS_ATALHO_SIGLA_PROFISSIONAL, TS_ATALHO_TERMO_SUBSTITUICAO | editor shortcuts | F8 / F9 | UI |
| FILTRAR_PROFISSIONAL_TECNICO_AO_VINCULAR | link list restricted to technical | N | Setting |
| HABILITAR_VALIDACAO_EBILLING | e-billing check on replicate/transfer | S | Billing |
| MODO_ARREDONDAMENTO_VALOR_TIMESHEET | raw vs per-entry rounding of value | R/L | Billing |
| VALIDACAO_TOTVS_DTA, TOTVS_DTA_* | AI narrative validation (vendor) | N | DROP |
| INTEGRACAO_PROTHEUS, PESQUISA_CLIENTE_SIMPLIFICADA, CASO_CLIRAIZ, LD_BACKOFFICE | ERP/integration variants | N | DROP |
| HABILITAR_INTEGRACAO_COM_LEITOR_DE_TELA, AUTOCOMPLETE_KEYUP_TIMEOUT | accessibility / UI | N / 1000 | DROP (platform) |
| SISJURI: ZERARTEMPREVTS, INCLANCTOPERIODOPREFAT (per Client) | see 3.4 / 3.6 | | Setting |

Rules are individually switchable per profile in the legacy ("Regras por Perfil"); in the new platform this maps to Conditions, not per-rule toggles (suggestion).

---

## 7. Open questions for the Domain Expert

1. Is `ID_PROFISSIONAL_REV` "billed-as professional" or "reviewer"? Should a new Time entry carry both the worker and a billing professional, and who is allowed to differ?
2. Category `LIMITE_HORAS` and `META_HORAS`: unit (hours or minutes) and meaning; is the daily cap meant for interns only (rule is named Estagiário)?
3. SISJURI rate exceptions by Category and by Professional (F/V/P/C, cumulative) and Matter tariff F/L: keep, or confirm they are dropped (BKO 12 §5 says out of product)? How are these customers migrated?
4. Which cut-off policy do firms actually use (date, monthly, weekly, N days with gap block)? Can the new product offer just one configurable policy per Office?
5. Rounding: round worked time up to UT but keep minutes? Should `HF` also skip rounding in "suggest worked time" (current inconsistency)?
6. Matter without history row for the entry's month: refuse or fall back to previous month (BKO 11 vs 12)?
7. Is "write-off" (W) a status of the entry or of billing? What can a Professional still do to a written-off entry?
8. Is a partner (`SOCIO`) a Professional flag or a Category attribute? Should "reviewer" be an ability of the Professional or of the Matter?
9. Monthly history of Professional (Office, group, Category, partner, hours/day): confirm the fields that must be versioned; is `CAD_RESUMOHISTORICO.VALOR_HORA` a cost rate?
10. Are entries allowed for a Professional without a User (staff entering on behalf), and who may enter on behalf (Work Groups vs a simple "assistant" permission)?
11. Entry language: derive from the Matter's report language (no column) or keep as field?
12. Which e-billing (UTBMS) obligations remain for the first Tenants?
13. Should the 24 h/day and category cap compare calendar days (legacy compares exact instants and may miss entries stored at different times)?
