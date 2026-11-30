# SISJURI v11 hourly-rate exceptions ("Exceção Tab. Honor.") — research

Read-only code research, 2026-11-29. Sources: `/mnt/e/Projetos/sisjuriv11` (Delphi 7 + Oracle PL/SQL),
LD12 `/mnt/e/Projetos/_trunk/LegalDesk/.ia` and `Banco de dados`. No database, no data.
Abbreviations: `S11 = /mnt/e/Projetos/sisjuriv11`, `ATU = S11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql`.

Note: the legacy code spells it **"Excessao"** (`CasoExcessao*`), and tables use **EXCHON** (EXCeção de HONorário).
Searching for "excecao/exceção" misses almost all of it. The terms NUE/NTV/NRF/"tab. honor" from the brief:
only "Tab. Honor" appears (tab caption `Exce'#231#227'o Tab. Honor`, `S11/BCSCadastro/Forms/CasoF.dfm:1056`); NUE/NTV/NRF **not found**.

## 1. Rate model

| Layer | Table / columns | Where maintained |
|---|---|---|
| Rate table (header) | `RCR.TABHONOR(TABELA char4, MOEDA, OBSERVACAO, STATUS)` | `BCSCadastro/DMs/TabHonorDM.dfm:10-14` (screen `TabHonorF`) |
| Value per Category in a table | `RCR.HONORARIO(TABELA, CATEG_ADVG, VALOR_HORA, MOEDA)` | `TabHonorDM.dfm:69-78`, frame `TabHonorCategFA` |
| Value per Professional in a table | `RCR.DETALHETABHONOR` (read as `SSJR.CAD_TABH_PROF`): `DTHCTABELA, DTHCCODADVG, DTHCCATEGORIA, DTHNVALOR, DTHCMOEDA` | `TabHonorDM.dfm:145-155`, frame `TabHonorAdvgFA` |
| Monthly snapshots | `HONORARIO_ANOMES`, `DETHONOR_ANOMES`, `PASTA_ANOMES`, `ADVOGADO_ANOMES`; edit history `CAD_TABHONOR_HIST`, `CAD_HONORARIO_HIST`, `CAD_DETHONOR_HIST` (key `ANO_MES` 'YYYY-MM') | `TabHonorDM.dfm:235-245, 331-345, 435-450` |
| Client default table | `CLIENTE.TABELA_PADRAO` is **copied** to the Matter when the Client is chosen | `BCSCadastro/Frames/CasoCadastroFA.pas:747` |
| Matter (Caso/PASTA) | `PASTA.TABELA`; matter tariff `PASTA.TPVALORHORA` (`F` = Único/fixed, `L` = Limite/cap) + `PASTA.VALOR_HORA` | `CasoCadastroFA.dfm:1592-1640` |
| Hour bands per Matter | `SSJR.CAD_TABELAHORA(VALOR_INICIAL, VALOR_FINAL, TABELAH, VALOR_COBRAR, PORC_COBRAR, VALOR_UNITARIO)`, `PASTA.TIPO_CALCULO` H(hours)/V(value)/Q(matter count) | `CasoDM.dfm:5312-5320`, `CasoFatHoraFaixaFA`; applied at billing in `fnCalculaTabelaHora` (`ATU:21648`) |
| Currency | Table currency (`DTHCMOEDA`/`MOEDA_TABH`); converted at billing via `fat_fn_indicemult`/`fat_fn_indice_faturamento` (`ATU:21685-21691`) | |

Professional row in a table: when a Professional is picked, the screen copies the value of his current
Category from `HONORARIO` into `DTHNVALOR` and `DTHCCATEGORIA` (`TabHonorAdvgFA.pas:132-160`); both stay
editable, so this is effectively a **table-level per-Professional override** (a copy that can drift; the
"Restaurar" rebuild is commented out, `TabHonorAdvgFA.pas:~75-110`).

### How a time entry gets its value
- Valued on write by trigger `SSJR.CAD_TAEIU_TIMESHEET_DADOS` on `RCR.TIME_SHEET` (`ATU:11836`):
  `VALOR = VALOR_HORA * TEMPO_FATU / 6` (TEMPO_FATU in 10-min UTs) and `MOEDA_TABH` from view
  `ssjr.fat_vw_valorhoraadvg` for (client, matter, professional, `least(ANO_MES, current month)`, matter's table
  in `PASTA_ANOMES`) (`ATU:12035-12066`). On failure → VALOR 0. The view's DDL is **not found** in the sources;
  the same lookup appears in the LD12 sync (`_trunk/LegalDesk/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql:3185, 12012`).
- The rate function (the view presumably wraps it; billing calls it directly, `ATU:21685`):
  `ssjr.fat_fn_calculavalorhora(dthnvalor, cliente, caso, ano_mes, advg, categ, vh_caso, tp_caso)` (`ATU:10455-10537`)
  looks up the exceptions in force for `ano_mes` and calls the pure
  `ssjr.fat_fn_calculavalorhora_CAD(...)` (`ATU:10994-11060`).

**Precedence (from `fat_fn_calculavalorhora_CAD`, `ATU:11008-11058`):**
1. Base = Professional's value in the Matter's table for that month (`DETHONOR_ANOMES.DTHNVALOR`), or, if the
   Professional exception rule is `C`, the Category value `HONORARIO_ANOMES.VALOR_HORA` (`ATU:10528-10531`).
2. Matter tariff `F` (Único) replaces the base (`ATU:11008-11013`).
3. Category exception for the Matter: `F` fixed / `V` +amount / `P` +percent (`ATU:11017-11025`).
4. Professional exception for the Matter: `F` fixed / `V` / `P`; if `CUMULATIVO='S'` applied on top of step 3,
   else on top of step 2, i.e. it **replaces** the Category exception (`ATU:11027-11043`).
5. Matter tariff `L` (Limite) caps the result (`ATU:11045-11051`).
6. Floor at 0 (`ATU:11053-11055`).
Exceptions are found by `ano_mes BETWEEN ANO_MES AND NVL(ANOMES_FIM, current month)`, with `MAX()` (silently
picks one if periods overlap) (`ATU:10477-10485, 10510-10519`).
Hour bands (`CAD_TABELAHORA`) then work at billing time on top of these values (switch table / % / fixed per band).

## 2. Kinds of exceptions (all scoped to ONE Matter)

| Kind | Current table | Dated table | Columns | UI rules offered |
|---|---|---|---|---|
| By Category | `SSJR.FAT_EXCHONCATEG` | `SSJR.CAD_EXCHONCATEG_HIST` | `COD_CLIENTE, PASTA, CATEGORIA, REGRA, VALOR` (+ `ANO_MES, ANOMES_FIM`) | `V` Soma (+/− amount), `P` Porcent., `F` Fixo (`CasoExcessaoCategFA.dfm:87-95`) |
| By Professional | `SSJR.FAT_EXCHONPROF` | `SSJR.CAD_EXCHONPROF_HIST` | `COD_CLIENTE, PASTA, COD_ADVG, CATEGORIA, CUMULATIVO, REGRA, VALOR` (+ `ANO_MES, ANOMES_FIM`) | `V` Soma, `P` Porcent., `C` Categ., `F` Fixo + "Cumulativa?" (`CasoExcessaoProfFA.dfm:56-84`) |

Table names per dataset: `BCSCadastro/DMs/CasoDM.pas:866-903`. Screen: Matter form, tab "Exceção Tab. Honor",
sub-tabs Categoria/Profissional × Detalhe/Histórico (`CasoExcessaoFA.pas`, `CasoF.pas:149-153`).

- `F` (fixed new value, "Fixo") **is offered** in both radio groups (Category: Soma/Porcent./Fixo,
  `CasoExcessaoCategFA.dfm:87-95`, `CasoExcessaoCategAnoMesFA.dfm:96-104`; Professional: Soma/Porcent./Categ./Fixo,
  `CasoExcessaoProfFA.dfm:60-70`, `CasoExcessaoProfAnoMesFA.dfm:70-80`). An earlier draft of this note said it was not;
  that was wrong.
- `C` (Professional, "Categ."): the value field is disabled (`CasoExcessaoProfFA.pas:236-237`). Billing values the
  entry with the **Professional's own Category** rate, not with the exception's `CATEGORIA`; that column ("Categoria
  Nova") only changes the Category printed on the pre-bill and invoice. Full evidence in §5.
- Mother/child Matters: a child uses the mother's tariff (`VALOR_HORA/TPVALORHORA`) but only its **own**
  exceptions (`CasoExcessaoProfFA.pas:186-216`; `CasoDM.dfm:1563-1720`).
- Per Client, per rate table, per activity, per office: **not found** (activity only appears as per-Matter
  non-billable activity types `SSJR.CAD_PASTA_TIPOATIV`, `ATU:~21700`, not a rate).
- Date ranges: month granularity only (`ANO_MES`/`ANOMES_FIM`); overlap validation in the screens
  (`CasoExcessaoCategAnoMesFA.pas:66-215`, `CasoExcessaoProfAnoMesFA.pas:225-365`).
- Current → history: editing the "Detalhe" tab writes `FAT_EXCHON*`; history rows are produced by DB triggers
  using package `SSJR.CAD_PK_HISTORICO` (reset calls `PD_ZERA_LISTA_PROFCASO/CATEGCASO`, `CasoDM.pas:945-949`).
  The package body was printed on 2026-11-30 (§6); the trigger bodies are still not printed. Billing reads only the
  `_HIST` tables.
- LD12 BackOffice port: `.ia/BackOffice/11-calculos.md:110` states "Não há exceção por categoria nem por
  profissional além da que já está na tabela" — its resolver implements table → matter tariff (F/L) → floor only;
  it cites `FAT_FN_CALCULAVALORHORA_CAD` as origin (`:141`). So LD12 does not implement these exceptions.

## 3. Why billing clerks find it high-maintenance (inferred from model and screens)

1. **Matter-only scope.** Keyed by `COD_CLIENTE+PASTA`; nothing at Client or rate-table level, and child Matters
   don't inherit. A client discount of 10% across 40 Matters = 40 × N Category rows, re-done for each new Matter.
   The Client's default table is copied, not inherited (`CasoCadastroFA.pas:747`).
2. **Four grids, two models.** Current ("Detalhe") and dated ("Histórico") for Category and Professional; the
   current one feeds history through invisible triggers; backdating requires the history grid with manual
   overlap rules; an open period silently ends "today".
3. **Professional-keyed rows rot.** People join, change Category, or leave (`DATA_SAIDA IS NULL` filter hides
   leavers from the picker, `CasoExcessaoProfFA.dfm:206`); each event needs edits per Matter. Plus the separate
   per-Professional copy in every rate table (`DETALHETABHONOR`) that drifts from the Category value.
4. **Fixed values age.** `F`/Único and per-Professional table values are absolute: every annual table update
   needs them re-entered (only `V`/`P` are relative and survive).
5. **No retro-valuation.** Time entries are valued once by trigger; after changing an exception the clerk must
   filter time entries and run "Revalorizar" (pending only, `SITUACAO='N'`) (`BCSFaturamento/Forms/TimeSheetF.pas:283-316`).
   The exception screens don't drop/refresh pre-bills (no `fnApagaPreFat`, unlike Matter tariff changes,
   `CasoCadastroFA.pas:495-520`).
6. **Opaque semantics.** "Cumulativa?" (replace vs stack), `C`, `MAX()` on overlaps, a "Categoria Nova" that changes only the invoice label,
   different rule sets for Category and Professional.
7. **Weak preview.** "Valor Original/Final" shows one month (current, or the period's start month) for one row;
   no impact on WIP, pre-bills or other months.
8. **No bulk tools.** No copy exceptions from Matter to Matter, apply to all Matters of a Client, or mass end-date.
   Only bulk action found: "all categories" in a rate table, created with value 0 (`TabHonorCategFA.pas:81-110`).

## 4. Suggestions: keep the power, cut the maintenance

1. **One "Rate Rule" model, scoped and inherited**: scope = Tenant table → Client → Matter (→ child Matter);
   target = Category | Professional (| Activity Type, later); adjustment = fixed / +amount / +percent /
   use-Category; nearer scope wins, with explicit "stack on" vs "replace" (rename "Cumulativa").
2. **Effective dates, not two grids**: `effective_from` (month) and optional `effective_to`; one list;
   no overlaps by constraint per (scope, target); history is just past rows (immutable once billed).
3. **Prefer relative adjustments** (%, +amount) and show their result per month, so table updates flow through;
   warn when a fixed value is older than the current table version.
4. **Target Category by default**; Professional overrides only when needed, flagged when the Professional
   changes Category or leaves (Data Issue-style "stale rule" list).
5. **Bulk tools**: apply a rule to many Matters (Client filter), copy rules Matter→Matter, end-date in bulk,
   import/export CSV.
6. **Preview before publish**: "explain this rate" trace (table → client → matter → professional → cap → floor)
   for any Professional/Matter/month, plus impact on unbilled Time Entries and open Pre-bills; then one-click
   revalue of unbilled entries (billed ones never change).
7. **Value at billing, not only at entry**: compute the rate from rules at Pre-bill time (store the trace), so
   rule changes don't need manual "Revalorizar".
8. **Migration**: map `CAD_EXCHON*_HIST` → dated Matter-scoped rules 1:1 (all columns, ADR-0030), including legacy
   `F` and `C`. The meaning of `C` and of `CUMULATIVO` with a Category `F` is settled from the code in §5.

Not found: NUE/NTV/NRF terms; DDL of `FAT_EXCHON*`/`CAD_EXCHON*_HIST`; `FAT_EXCHONCATEG_ANOMES`; any Client-,
activity- or office-level hourly-rate exception. `ssjr.fat_vw_valorhoraadvg`, `SSJR.CAD_PK_HISTORICO` and
`SSJR.FAT_PD_REVALORIZATS` were printed on 2026-11-30: §6.

## 5. Follow-up: rule `C` and "Cumulativa" over a Category `F` (2026-11-29)

Searched again: every `.pas`/`.dfm` under `S11/BCSCadastro` and `S11/BCSFaturamento` for `calculavalorhora`,
`EXCHONPROF`, `valorhoraadvg`, `Categoria Nova`; all 23 `.sql` files in S11 (incl. `BCSFaturamento/reforma.sql` and
`minha-versao.sql`, two copies of the PL/SQL); the 93 Crystal `.rpt` files (binary grep for `EXCHONPROF`,
`VW_TOTADVTFAT`, `FATURAMENTO_TS`: no hit, they read the views); LD12 `Banco de dados` and `.ia` (`EXCHON`: no hit;
LD12 reads SISJURI's view through the sync, `Instalação LegalDesk 05 - Sync com Sisjuri.sql:3185, 12012, 13312`).
No Protheus-side code is in either tree. The DDL of `ssjr.fat_vw_valorhoraadvg` is still not in the sources, but its
key (`cod_cliente, pasta, cod_advg, ano_mes, tabela`) and every caller of the rate function pass the same arguments.

### 5.1 What `C` does

1. **Rate.** `fat_fn_calculavalorhora` (`ATU:10455-10537`) reads the Category value `HONORARIO_ANOMES.VALOR_HORA`
   for `vpcCateg` (`ATU:10490-10500`) and passes it as the base **only when the Professional rule is `C`**
   (`decode(nvl(vpcRegraProf,'-'), 'C', vpiValorHoraCategoria, vpivalorhora)`, `ATU:10528-10531`). `vpcCateg` is the
   caller's category: billing passes `b.dthccategoria` (`ATU:21685, 21691`; `02 - Objetos…:14104, 14110`), i.e. the
   Professional's own Category in the rate table (`DETHONOR_ANOMES`), **never the exception's `CATEGORIA`**. The
   Category exception is also looked up for that own Category (`ATU:10477-10485`).
2. **Rule body.** In `fat_fn_calculavalorhora_CAD` (`ATU:10994-11060`) `C` falls into the `Else` branch:
   result = the Category-adjusted value (`vliValorProf := vliValorCateg`), whatever `CUMULATIVO` says.
3. So `C` means: **on this Matter, ignore this Professional's personal value in the rate table
   (`DETALHETABHONOR.DTHNVALOR`) and use his Category's value**, still applying the Matter's Category exception and
   the Matter tariff. It is the only rule without a value, which is why the screen disables the value field.
4. **"Categoria Nova".** `CATEGORIA` is filled with the Professional's table Category when he is picked
   (`CasoExcessaoProfFA.pas:110-113`) and can be changed for **any** rule. The pre-bill/invoice views print it instead of
   the month's Category whenever an exception row with a Category exists (`RCR.VW_TOTADVTFAT`,
   `02 - Objetos…:3-30`; `SSJR.FAT_VW_FATURAMENTO_TS`, `ATU:57-72, 130-140` and four more copies to `ATU:995`). The
   rate on those lines is `valor / (tempo_fatu/6)`, i.e. the stored entry value (`ATU:30`), so it is unaffected.
5. **Suspects found on the way** (screen previews only; billing is unaffected):
   - The preview "Valor Final" of a `C` rule shows the value computed from the Professional's table value
     (`CasoExcessaoProfFA.pas:134-135` uses `VALOR_ORIG`, built from `A.DTHNVALOR`, `:163-217`), while billing uses the
     Category value. They differ exactly when the personal value in the table differs from the Category value.
   - The preview's 4th union (child Matter with a Category exception) has the `Cumulativo` branches swapped compared
     with the 2nd (`CasoExcessaoProfFA.pas:203-207` vs `:177-181`; same in `CasoExcessaoProfAnoMesFA.pas:436-441`).
   - `MAX(regra), MAX(valor)` are taken independently (`ATU:10477, 10510`): overlapping rows could mix the rule of
     one row with the value of another. The screens refuse overlaps (`CasoExcessaoProfAnoMesFA.pas:225-365`).

**Answer:** the hourly rate does **not** come from the new Category. It is the Professional's own Category rate (with
the Matter's Category exception); the new Category only changes what the pre-bill and invoice show.
**Recommended default:** keep that meaning ("use the Category rate" adjustment, plus an optional *invoice Category*
on any Professional rule). **Left for the Domain Expert:** whether firms that picked a different Category with `C`
expected the rate to follow it (the screen label "Categ." invites that reading). The Readiness Scan counts the rows
where `REGRA='C'` and `CATEGORIA` differs from the Professional's Category, so the question only matters if it is
non-zero for a Tenant.

### 5.2 "Cumulativa" over a Category `F`

`fat_fn_calculavalorhora_CAD` (`ATU:11008-11058`) is unambiguous:

| Matter | Category rule | Professional rule | Result |
|---|---|---|---|
| base B (table value of the Professional; Matter tariff `F` replaces it) | `F` x | `V` +a, Cumulativa S | x + a |
| | `F` x | `V` +a, Cumulativa N | B + a (the Category `F` is ignored) |
| | `F` x | `P` p%, Cumulativa S | x × (1 + p/100) |
| | `F` x | `P` p%, Cumulativa N | B × (1 + p/100) |
| | `F` x | `F` y | y (Cumulativa irrelevant) |
| | `F` x | `C` | x (Category value with its exception; Cumulativa irrelevant) |
| | any | any | then Matter tariff `L` caps, then floor 0 |

**Answer and recommended default:** "stack" applies the Professional adjustment to the Category-adjusted value
(x); "replace" applies it to the value before the Category exception (B). The new model keeps exactly this
(ADR-0039). Nothing is left for the Domain Expert on this point beyond the usual Keep confirmation of the Spec.

## 6. From the printed database code (2026-11-30)

The owner printed `SSJR.CAD_PK_HISTORICO`, `SSJR.FAT_VW_VALORHORAADVG` and `SSJR.FAT_PD_REVALORIZATS` with
`make legacy-structure` (code only, no rows). The print is the customer's code and is not copied here; **STR:n** is
line n of it (see `billing-open-points-research.md`, introduction).

### 6.1 How the rate tables keep their history (`SSJR.CAD_PK_HISTORICO`, STR:1079-3299)

The package is the usual mutating-table workaround: row triggers collect the changed rows in package lists
(`PD_INSERE_LISTA_*`) and statement triggers write the history (`PD_ATUALIZA_*`, `PD_*_INCLUI/ALTERA/EXCLUI`).

1. **Which month a change belongs to** (`FN_TABH_ANOMES`, STR:2029-2066; the same rule in every `PD_ATUALIZA_*`):
   - `HABHIST = 'N'` (history off): the **earliest** month already in the history (for rate tables, the earliest of
     *any* table, the per-table query being commented out, STR:2042-2050). A change rewrites every month from there on,
     so it applies retroactively to all months.
   - else `HISTMESANT = 'S'`: the **previous** month (a change made on 3 December applies to November's entries);
   - else the current month.
   Rows from that month on are deleted and the current state is inserted for that month (e.g. STR:1798-1805,
   2077-2084): a change also erases any later month typed into the history by hand. For participations and exceptions
   with history off and no row yet, `MIN()` returns null (no exception is raised), so the first row gets a null month
   (STR:1781-1790, 1884-1894); only the rate-table path has `NVL` (STR:2048).
2. **Per-Professional rows are a materialised copy of the Category rate.** Adding a Category rate to a table inserts one
   `SSJR.CAD_TABH_PROF` row per Professional of that Category who has none (STR:2210-2220). Changing the Category's
   value updates the Professionals' rows **only where their value still equals the old Category value**
   (STR:2310-2320), so a personal rate that differs survives and one that happens to be equal is overwritten. Changing
   the row's Category, or deleting it, deletes every Professional row of the old Category in that table, **personal
   rates included** (STR:2290-2308, 2381-2383). The first change of a month copies the whole table into that month
   (`SSJR.CAD_PD_HISTORICOTABHONOR`, not printed; called at STR:2193-2196 and in every rate procedure).
3. **A Professional's Category change by month** (`SSJR.CAD_ADVOGADO_HIST`, `PD_ADVOGADOAM_*`, STR:2969-3108,
   3256-3296) re-prices the Professional in **every** rate table for that month. On insert of a new month the row's
   Category and value are set to the new Category's value **unconditionally** (STR:3010-3020; the condition that kept
   personal rates is commented out, call TVBKIV, STR:3022-3027): the personal rate is lost from that month. On update,
   only rows still at the old Category's value move (STR:3067-3087). Deleting a month copies the previous month's row
   back (STR:3270-3282). `RCR.DETHONOR_ANOMES` is then rebuilt from `RCR.DETHONOR_ANOMES_VW` for that month onward
   (`PD_DETHONORAM_*`, STR:3110-3254; with history off, deleting a row deletes it for **all** months, STR:3248-3251).
4. **Matter exceptions** (`PD_ATUALIZA_CATEGCASO` STR:1869-1947, `PD_ATUALIZA_PROFCASO` STR:1949-2027): insert opens a
   row from the change's month with no end; update closes the open row at the previous month and opens a new one;
   delete closes it at the previous month. Rows starting in the change's month or later are deleted first, so editing
   an exception twice in a month leaves one row, and deleting one created this month leaves nothing.
5. The same month rule versions the cost split by office and sector (`SSJR.CAD_DETALHERATEIO_HIST`,
   `SSJR.CAD_RATEIOADVG_HIST`, STR:2877-2967) and the Client and Matter participations (`CAD_PARTCLI_HIST`,
   `CAD_PARTPAS_HIST`, only with `UTILHITPART = 'S'`, STR:1764-1867): Analytics, not rates.

### 6.2 The rate view (`SSJR.FAT_VW_VALORHORAADVG`, STR:3401-3424)

Over `SSJR.FAT_VW_DETHONOR_ANOMES` (not printed), one row per month, Professional, Matter and rate table, with the
table's currency:

- `CATEGORIA` = the Category of the Matter's Professional exception in force that month
  (`SSJR.CAD_EXCHONPROF_HIST`, `ano_mes BETWEEN ano_mes AND NVL(anomes_fim, 'YYYY-MM')`: the literal `'YYYY-MM'`
  sorts after every real month, so an open row never ends), else the table row's Category (STR:3403-3409);
- `VALOR_HORA` = `SSJR.FAT_FN_CALCULAVALORHORA(table value, Client, Matter, month, Professional, **table row's
  Category**, Matter tariff value, tariff type)` (STR:3411), i.e. §1's precedence;
- `VALORHORAORIG`, `CATEGORIAORIG` = the table's own value and Category (STR:3412).

This **confirms §5.1 from the view itself**: the rate is computed with the Professional's own table Category, and the
exception's Category is only what is shown.

### 6.3 Revaluation (`SSJR.FAT_PD_REVALORIZATS(entry)`, STR:3426-3484)

1. Skips an entry that is on a valid draft invoice still open (`minuta` set, `conferencia = 'N'`, `valida = 'S'`,
   STR:3434-3443).
2. The rate table is the Matter's table **for the entry's month** (`RCR.PASTA_ANOMES`, STR:3447-3453); the value is the
   view's `VALOR_HORA × TEMPO_FATU / 6` and the currency the view's (STR:3455-3463). Not rounded here.
3. **Any failure** (no rate row, two rows, …) values the entry at **0** in the Matter's currency, silently
   (STR:3464-3473).
4. Writes only Unbilled entries (`situacao = 'N'`) whose currency or value changed (STR:3476-3480). Because the test is
   `MOEDA_TABH <> x OR VALOR <> y`, an entry whose stored currency or value is null is **never** revalued.

### 6.4 What this confirms or corrects in ADR-0039 and ADR-0041

| Assumption | Code | Verdict |
| --- | --- | --- |
| ADR-0039 §6.1: base = the Category's value, adjusted by the table's personal rate for the Professional (`DETALHETABHONOR`) | §6.1 item 2: personal rows are copies of the Category value; only those that differ are real overrides | **Confirmed.** Migration §12 ("values that differ from the Category value become Rate Table rules") is right, but must be computed **month by month** from `DETHONOR_ANOMES` against `HONORARIO_ANOMES` (a personal rate disappears in the month a Category change is inserted, §6.1 item 3), merging consecutive months with the same value into one dated rule |
| ADR-0039 §6.1: the Category comes from the Professional Period of the month | §6.1 item 3: SISJURI moves the table row's Category with the Professional's monthly Category (`CAD_ADVOGADO_HIST`) | **Confirmed**, so Spec question 2 of `rates-and-valuation.md` is answered: the two differ only where a monthly Category change was edited (update path) while a personal rate existed; the Parity Run shows those entries |
| ADR-0039 §7: monthly dates; history is the past rules | §6.1 items 1 and 4 | **Confirmed.** `HISTMESANT` becomes the editor's suggested "effective from" (previous month) when migrated as `'S'`; `HABHIST = 'N'` Tenants have one undated version per table (the Pre-load starts it at the earliest month) |
| ADR-0039 §11: the invoice Category never changes the rate | §6.2 | **Confirmed** |
| ADR-0041 §1: value = rate × minutes / 60 | `VALOR_HORA × TEMPO_FATU / 6` (STR:3455), `TEMPO_FATU` in 10-minute units | **Confirmed** (same quantity) |
| ADR-0041 §4-5: the worker revalues Unbilled entries; billed are frozen | §6.3 items 1 and 4 | **Confirmed**, with two deliberate differences already in ADR-0041: entries on a Pre-bill in review are revalued and flagged (SISJURI skips entries on an open draft invoice), and a missing rate still values at 0 but is listed by the Valuation check (`no-rate-for-category`) and blocks the Pre-bill (`missing-rate` Billing Issue), so it is never silent. SISJURI's "null never revalued" defect is not reproduced; the Pre-load's `valuation-differs` reconciliation lists those entries |

Nothing in §6 needs the Domain Expert. Still not printed: `SSJR.FAT_FN_CALCULAVALORHORA` (its source is in ATU,
§1), `SSJR.FAT_VW_DETHONOR_ANOMES`, `RCR.DETHONOR_ANOMES_VW`, `SSJR.CAD_PD_HISTORICOTABHONOR` and the triggers.
