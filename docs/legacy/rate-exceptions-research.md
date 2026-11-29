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
  Package/trigger bodies **not found** in the sources. Billing reads only the `_HIST` tables.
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

Not found: NUE/NTV/NRF terms; DDL of `FAT_EXCHON*`/`CAD_EXCHON*_HIST`; body of `ssjr.fat_vw_valorhoraadvg`,
`FAT_EXCHONCATEG_ANOMES`, `SSJR.CAD_PK_HISTORICO`, `SSJR.FAT_PD_REVALORIZATS`; any Client-, activity- or
office-level hourly-rate exception.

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
