# Billing open points: legacy research (SISJURI v11 and LegalDesk 12)

Research from code and DDL only (no database, no data), 2026-11-29. Six open points from the billing research: Client
billing defaults, currency conversion and fixed-amount correction, holidays, the leftover cent of a spread discount,
range fee types, and carried-over balances in e-billing. Every example uses synthetic values.

Abbreviations:

- **ATU** = `/mnt/e/Projetos/sisjuriv11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql`
- **OBJ** = `.../BCSFaturamento/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql`
- **BCS** = `/mnt/e/Projetos/sisjuriv11/BCSCadastro`
- **LD** = `/mnt/e/Projetos/_trunk/LegalDesk` (the `tags` folders are ignored); **LD01**, **LD02**, **LD05** =
  `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`, `... 02 - Objetos.sql`, `... 05 - Sync com Sisjuri.sql`
- **BO4** = `LD/Banco de dados/Oracle/BackOffice LegalDesk 04 - Dados Oficiais.sql`
- **IA** = `LD/.ia`

Many SISJURI objects are referenced but have no source or DDL in either tree. The owner printed the most important ones
on 2026-11-30 with `make legacy-structure` (see `docs/specs/migration-clients-matters.md`, "Reading legacy code and
DDL"): code and structure only, no rows. That print is the customer's database code, so it is **not copied into the
repository**; it is cited as **STR:n** = line n of the print (each object's name is given with it). The sections below
were revised with it on 2026-11-30, and §g-§i are new. The last section lists what is still missing.

- **Owner decisions of 2026-11-30** recorded here: (35) the leftover cent of a spread discount goes to the largest line
  **after** conversion to the invoice currency, ties to the earliest line (§d); (36) Client billing defaults are
  copied into new Matters and Billing Arrangements, plus an explicit, previewed "apply to existing Matters" action
  (§a, §h); (37) Exchange Rates are stored as `numeric(18,10)` and a missing Exchange Rate is a Billing Issue that
  blocks the invoice (§b).

## a. Client billing defaults for new Matters

**Answer.** Both systems keep defaults on the Client and **copy** them into the Matter (Caso) when it is created. A later
change to the Client does not reach existing Matters, except through an explicit propagation, which covers only a few
fields. LD12 adds a real read-time fallback, but only on Billing Rules (Regra de Faturamento), not on the Matter.

### SISJURI v11

- **Fields on `RCR.CLIENTE`** (field definitions at `BCS/DMs/ClienteDM.pas:37-59, 133-143, 204-211`; the table's DDL is
  not in the sources): `TABELA_PADRAO` (rate table), `END_PADRAO` (billing address), `SOCIO_RESPONSAVEL`, `COD_REL`
  (invoice layout), `ORGNCODIG` (billing office), `CLICORIGINADOR`, `CLICIDIOMRELAT` (language), `FORMA_PGTO`,
  `CTANCODIG` (bank account), `PADRAODESP_AGRUPA_DISCR`, `CODIGO` (currency), `CRIACASONOVO`, `DESCONTO`,
  `APROVAR_PARCELAS`, `TIPO_GROSSUP_H`, `PERC_GROSSUP_H`, `UTILEBILLING`, `ID_EMPRESA`. The hint on `DESCONTO` says
  "Sugestão de % Desc. Padrão para os casos desse cliente" (`BCS/Frames/ClienteFA.dfm:1564-1570`).
- **Copy when the Matter is created.** `TfraCasoCadastro.pdOnRecordChanged` (`BCS/Frames/CasoCadastroFA.pas:689`) acts
  only in insert mode (:729). When the Client changes (:745-766) it copies: rate table, address, billing partner,
  `COD_REL`, office, originator, report and cover-letter language (both from `CLICIDIOMRELAT`), currency, bank account,
  expense presentation; `FORMA_PGTO` only if still empty (:759-760). `dblcbClienteExit` (:1504-1529) copies the discount
  (`DESCONTO` → `PASTA.DESCPADRAO`), instalment approval and gross-up. A Client with `CRIACASONOVO='N'` cannot get new
  Matters (:731-735).
- **Payors.** `pdIncluiEnderecoCaso` (:1730-1757) creates one `SSJR.CAD_MULTIPAYER_PASTA` row at 100% for the copied
  address. The Client's payors are not copied.
- **Not a Client default:** the fee type (`ID_TIPOHONORARIO` / `TPCOB*`). E-billing stays on the Client only.
- **Defaults for new Clients.** "Informações Padrão de Cliente" (`SSJR.CAD_PADRAOCLIENTE`: currency, person type,
  layout, rate table, office, payment method, bank account, collection letter; `BCS/DMs/PadraoClienteDM.dfm:10-70`) is
  applied to a new **Client**, keyed by currency and person type (`BCS/Frames/ClienteFA.pas:656-690`, triggered at
  :578-580). The language comes from `SSJR.CAD_IDIOMA.SUGESTAOMOEDACASO` (:670-672).
- **Propagation.** Editing the billing partner, bank account, payment method or office on a Client sets flags
  (`ClienteFA.pas:540-554`). On save, when preference `PRTCPADRAOCLIENTE` is on, the user is asked "Essa operação
  implicará na alteração de todos os casos desse cliente" (:494-511), and Yes calls `RCR.PDATUALIZACASOS`
  (`BCS/Scripts/Atualizacao/02 - Objetos BCSCadastro Versao Atual.sql:21-115`). That procedure updates **every** Matter of
  the Client, open or closed, but only those four fields (plus `banco_bol`). Rate table, currency, language and discount
  are never propagated. Defects: it commits *before* its `EXECUTE IMMEDIATE`; with no flag set it builds an UPDATE with
  no SET clause.
- **At billing time** there is no fallback to the Client: the engine reads the Matter's own columns (e.g. `descpadrao`,
  see `billing-arrangements-research.md` §4.1).

### LegalDesk 12

- `LDESK.CAD_CLIENTE` (LD01:6185-6215) carries `ID_MOEDA`, `ID_IDIOMARELATORIO`, `ID_IDIOMACARTA`,
  `ID_PROFISSIONAL_RESP`, `ID_TABELASERVICO`, `NOVOS_CASOS`, `UTILIZA_EBILLING`; the BackOffice DDL adds `ID_TABHONOR`,
  `ID_ESCRITORIO`, `ID_FORMA_PAGAMENTO`, `ID_CONTACORRENTE`, `ID_TIPO_FECHAMENTO`, `DESCONTO_PADRAO` and others
  (`client-matter-mapping.md:89-100`). The Client form groups five of them as "PADRÃO PARA NOVOS CASOS"
  (`LD/ViewModel/Cadastro/DefaultClienteView.cs:14`).
- **Copied in the browser** when a Client is chosen (`LD/Web/Areas/ClienteCaso/Scripts/edit.caso.js:249-268`), under
  preference `SUGERIR_CAMPOS_CADASTRO_CASO`; the user confirms before overwriting a filled field. The server fills a
  missing report language (`LD/WebAPI/Controllers/OData/BackOfficeCasoViewsController.cs:296, 469-493`).
- **Propagation** (`LD/Rule/Faturamento/ClienteAtualizaCasosProvisorios.cs:39-122`): a change of responsible partner,
  currency or languages updates only **provisional** Matters whose value still equals the Client's old value.
- **Read-time inheritance, Billing Rules only.** `[InheritConfig(ForeignKey="ClienteId")]` on
  `LD/ViewModel/Cadastro/BackOffice/Basico/DefaultBackOfficeRegraFaturamentoView.cs:92-104` (office, layout, payment
  method, closing type, bank account, discount, currency, language…): a null stored value reads as the Client's
  **current** value (`BackOfficeRegraFaturamentoViewsController.cs:95-103`).

**Example.** Client 100 has rate table T26, USD, English, office 2 and 5% discount. Matter 100/0007 is opened and gets
T26 / USD / English / office 2 / 5%. The Client then changes to T27 and office 3. In SISJURI, Matter 0007 keeps T26 and
office 2; if `PRTCPADRAOCLIENTE` is on and the user says Yes, every Matter of Client 100 moves to office 3 but keeps
T26. In LD12, a provisional Matter in USD would follow a currency change; a definitive one would not.

**Decided (owner, 2026-11-30, decision 36).** Copy at creation (what users know), with an explicit, previewed "apply to
existing Matters" action that lists the fields and Matters (and their Billing Arrangements) it will change before
anything is applied, and an audit entry. No silent read-time inheritance on billing fields: an invoice must not change
because a Client was edited later. The defaults for new **Clients** (`SSJR.CAD_PADRAOCLIENTE`) are settled in §h.

**`RCR.PDATUALIZACASOS` confirmed** (STR:3301-3399): it reads the Client's `socio_responsavel`, `forma_pgto`,
`ctancodig`, `banco_bol`, `orgncodig` (STR:3325-3328) and builds `UPDATE rcr.pasta SET … WHERE cod_cliente = …` for the
flagged fields only (bank account always with `banco_bol`, STR:3366-3372), over **every** Matter of the Client, open
or closed. It commits *before* running the update (STR:3386-3389); with no flag the statement has no `SET` and fails
with "Erro ao atualizar dados!" (STR:3393-3397); a null payment method or account also yields invalid SQL. The
"apply to existing Matters" action replaces it with a preview, a chosen subset of Matters, and one transaction.

## b. Currency conversion and fixed-amount correction

### What FAT_CORRECAOINDICE and FAT_CORRECAOTABCONV are

They are **SISJURI functions owned by `SSJR`**, not LD12 tables. LD12 only gets `EXECUTE` on them (LD05:4040, 4042) and
calls them when it syncs fixed-fee instalments into `LDESK.CAD_CASO_PARCELAS` (initial load LD05:6288-6290;
`CAD_PK_INTEGRACAO_SSJR.PD_CasoParc_SSJR` LD05:16802, calls at 16939-16941; `gerenc_pd_cargainicial_ssjr`
LD05:40156-40158). Their source is in neither tree; the owner's print has both (STR:2-219; the print repeats
`FAT_CORRECAOINDICE` and `FAT_CORRECAOTABCONV` identically at STR:222-441). Signatures:

- `SSJR.FAT_CORRECAOINDICE(valor_base, data_base, data_fim, 'V', percorrecao, indiceconv, 'S'|'N')`
- `SSJR.FAT_CORRECAOTABCONV(valor_base, data_base, data_fim, tabelaconv, 'S'|'N')`

The sync's rule: if the Matter has an index (`INDICECONV`) use the first, else if it has a conversion table
(`TABELACONV`) use the second, else `nvl(valoratualizado, valorbase)`; the result is `ROUND(..., 2)`, from the Matter's
`DATA_BASE` to the instalment's `datafinal`. SISJURI callers: `SSJR.fat_correcaocasomisto` (ATU:11066-11122, for
hourly-plus-fixed Matters, result `round(...,2)` at :11112, 11116) and Delphi `BCSFaturamento/Units/uFaturamento.pas:578-650`,
`BCS/Frames/CasoVencCondCobFA.pas:550-590`, `BCS/Forms/TabHonorF.pas:236-290`.

### The tables behind them

SISJURI (no DDL in the sources; columns from the Delphi forms):

| Table | What it holds |
| --- | --- |
| `RCR.TABCONV` | A conversion table: `COD_CONV`, currency 1 (`CODIGO`), currency 2 (`CODIGO2`), `TIPO` D daily / M monthly (`BCS/Frames/TabelaConversaoFA.dfm`) |
| `RCR.TABVAL_D` | Its rates: `COD_CONV`, `DATA`, `VALOR`, `FONTE`, `OBS` (`BCS/DMs/LancMoedaDM.dfm:10-40`); monthly rates sit on day 1 (`GERENC_FN_cambiomensal`, LD05:773) |
| `RCR.TABIND` / `RCR.TABIND_M` | Price indices (frequency D/M/B/T/S/A, `MESAMES` "tabela inteira atualizada mês a mês?") and their values by month (`BCS/Frames/IndiceFA.dfm`, `BCS/DMs/LancIndiceDM.dfm`) |
| `SSJR.FAT_CAMBIOFATURA` / `FAT_CAMBIOMINUTA` | The rate frozen on each invoice / draft (filled at OBJ:11507, 12414) |
| `RCR.PASTA` | The Matter's correction settings: `PERCORRECAO`, `INDICECONV`, `TABELACONV`, `TIPOCORRECAO` (T table / I index / N none), `DATA_BASE`, `VALORBASE` |
| `SSJR.FAT_CONDVENCIMENTOS` | Fixed-fee instalments: `valorbase`, `valoratualizado`, `dataatualizacao`, `datafinal`, `situacao` |

**DDL from the print (2026-11-30):** `RCR.TABCONV` (STR:834-878) has primary key `COD_CONV`, checks `TIPO IN ('D','M')`
and `CODIGO <> CODIGO2`, and **no unique key on the pair**, so two tables for one pair are possible (`FAT_FN_TABCONV`'s
`SELECT … INTO` then fails with too many rows, STR:727-731). `RCR.TABVAL_D` (STR:880-898) has primary key
`(DATA, COD_CONV)`: one rate per table per day, `VALOR NUMBER` unbounded, plus `FONTE` and `OBS`. `RCR.TABIND` (STR:900-911)
is `CODIGO, TIPO, MESAMES`; `RCR.TABIND_M` (STR:913-933) has primary key `(MESANO, CODIGO)` and also
`DATA_ATUALIZACAO`, `VALOR_MES_ANTERIOR`. `SSJR.FAT_CAMBIOFATURA` (STR:935-951) has primary key
`(FATURA, ORGNCODIG, COD_CONV)`: **one frozen rate per invoice per conversion table**, deleted with the invoice.

LD12 has its own: `LDESK.CAD_TABELACONVERSAO` (LD01:25351) and `CAD_VALORCOTACAO` (LD01:25393, `VALOR NUMBER`
unbounded, and the unique index includes `VALOR`, so two rates on one day are only blocked by the C# rule
`Rule/BackOffice/ValorCotacaoUnica.cs`), `FAT_PREFATURA_COTACAO` (LD01:12699, rate frozen per Pre-bill, `number(17,12)`).
`CAD_INDICE` / `CAD_INDICE_VALOR` (LD01:7565, 7592) serve the legal side (monetary correction of claims), not billing.

### How conversion works

1. **Multiply, round once to 2 decimals on the converted total.** `ROUND(valor_fat_h*indice, 2)` (OBJ:655-660; a
   comment says it went from 6 to 2 decimals); NFS-e `ROUND(((honor-desconto)+desp_trib+grossup+txadm)*INDICE, 2)`
   (OBJ:1284, 1669). Elsewhere parts are rounded first and then multiplied (OBJ:2851), so the order differs by path.
   The rate itself is never rounded (IA `BackOffice/11-calculos.md:284`).
2. **Which day's rate.** LD12 `sis_fn_indice_mult` reads preference `COTACAO`: default `DA` = the day before
   (`TRUNC(data)-1`), otherwise the same day (LD02:6225-6231). SISJURI: expenses use the expense date when
   `DTCONVDESP='D'`, else the invoice issue date (OBJ:281-282); time entries pass their own date to
   `fat_fn_indice_faturamento` (OBJ:8090, body missing); receivables use issue date, payment date or today by
   `CONVVALORDTEMINF` (OBJ:686, 701, 882).
3. **Direction.** The direct pair first, else 1 / the inverse (LD02:6240-6262). Bug: `fat_fn_indice_fatura_conv`
   (OBJ:2710) has `decode(NVL(tv.Valor,0),0,1/tv.Valor)`, which returns NULL when the inverse exists and divides by zero
   when it is 0.
4. **Missing rate: four different behaviours.** `fat_fn_indice_fatura` raises -20001/-20007 or returns NULL
   (OBJ:2414-2442); LD12 `sis_fn_indice_mult` returns **0** silently (LD02:6275); `fat_fn_valor_indice` returns **1**
   silently, so the invoice bills at 1:1 (LD02:1622-1640); `sis_fn_indice_mult_ultimo` uses the last non-zero rate of
   the previous 60 days (LD02:11183-11191). The new LD12 pre-bill engine refuses instead
   (`PREFAT_INDICE_COTACAO_NAO_ENCONTRADA`, `_ZERADA`, `_DUPLICADA`, IA `11-calculos.md:284-287`).

**Example.** USD 1,000.00 for an invoice issued Tuesday 10/03/2026, `COTACAO='DA'`: the rate of 09/03 is used. With
PTAX 5.1234 the result is BRL 5,123.40. If only BRL→USD 0.1952 is stored, 1 / 0.1952 = 5.122951 gives BRL 5,122.95:
R$ 0.45 lost to the stored inverse.

### Conversion: settled from the dumped functions (2026-11-30)

Objects: `SSJR.FAT_FN_INDICE` (STR:442-524), `SSJR.FAT_FN_INDICE_D` (STR:526-600), `SSJR.FAT_FN_INDICEMULT`
(STR:602-636), `SSJR.FAT_FN_INDICE_FATURAMENTO` (STR:639-715), `SSJR.FAT_FN_TABCONV` (STR:717-757), `RCR.INDICE_CONV2`
(STR:760-832).

1. **Meaning of a stored rate.** A `TABCONV` row (`CODIGO` = A, `CODIGO2` = B) with `VALOR` v means **1 B = v A**: every
   converter is called as (target currency, source currency) and the caller multiplies the source amount by the result
   (STR:3513-3517; ATU:8872, 8882, 20480). Example: (`R$`, `US`) = 5.1234 converts USD 1,000.00 to R$ 5,123.40.
2. **Which table and day.** Only **daily** tables are read (`tc.tipo = 'D'`, STR:467, 490, 551, 574, 785, 802; monthly
   tables never reach these converters), at exactly **`TRUNC(date) − 1`**, the previous *calendar* day (STR:463, 547,
   781). There is no look-back: an invoice dated Monday needs a Sunday row, so a Tenant must key weekend and holiday
   rates or billing fails.
3. **Direction.** The direct pair first; when it has no row or a 0, the inverse pair. `FAT_FN_INDICE` and
   `INDICE_CONV2` return the inverse already inverted, `1 / v` (STR:483, 795). `FAT_FN_INDICE_D` returns the inverse
   pair's raw value (STR:567), to be fed to `FAT_FN_INDICEMULT`, which returns `1 / x` whenever no daily direct pair
   exists (STR:617-631). Billing pairs them correctly (`fat_fn_indicemult(… fat_fn_indice_faturamento …)`, which
   calls `FAT_FN_INDICE_D`; ATU:20480, 21686). **Defect:** the standalone `SSJR.FAT_FN_CALCULATABELAHORA` pairs
   `FAT_FN_INDICEMULT` with `FAT_FN_INDICE` (STR:3514, 3517, 3529, 3532, 3551), which inverts twice when only the
   inverse pair is stored: R$ 5,123.40 becomes R$ 195.18 for USD 1,000.00 at 5.1234 (§e).
4. **Missing or zero rate.** `FAT_FN_INDICE_D` always raises -20001 (no row) or -20007 (zero) (STR:590-596).
   `FAT_FN_INDICE` and `INDICE_CONV2` do the same unless called with `'S'`, when they **return −1 or −2 as if they were
   rates** (STR:506-520, 814-828); a caller that doesn't test for them bills a negative amount. `INDICE_CONV2` divides by
   zero when the stored inverse is 0 (STR:795).
5. **Which date per item** (`FAT_FN_INDICE_FATURAMENTO`, STR:639-715; `vpcTipoLanc` D expense, L flat-fee service,
   C fixed-fee condition, which billing also uses for time entries, ATU:20480, 21687):

   | Document (`vpiTipoFat`) | Expense | Flat-fee service | Fees, fixed fees |
   | --- | --- | --- | --- |
   | Invoice and draft invoice (4, 5, 6) | expense date if `DTCONVDESP = 'D'`, else the rate frozen on the print queue (`FAT_FN_INDICE_FILAIMP`, not printed) | entry date if `DTCONVTABELADO = 'I'`, conclusion date if `'C'`, else print queue | print queue |
   | 7, 8 | the rate passed in | same | same |
   | Anything else (Pre-bill) | expense date if `'D'`, else the office's issue date (`FAT_FN_DATAEMICANCFATURA(office,'E','P')`) | `'I'` / `'C'` as above, else issue date | issue date |

   The same currency on both sides returns 1 (STR:660-661).
6. **Rounding.** No converter rounds and the rate is never rounded; the callers round the converted amount to 2
   decimals, in different orders by path (above, item 1 of "How conversion works").

### Our single Exchange Rate rule (proposal, with the owner's decisions of 2026-11-30)

1. **One service** `IExchangeRates` in a `.Contracts` project: `RateFor(from, to, rateDate)` returns the rate, its
   meaning stated once ("1 `from` = rate `to`"), source (PTAX / manual), bulletin, the date of the rate actually used
   and whether a look-back applied. **Stored as `numeric(18,10)`** (*decided, 37*), unique on (pair, date, source),
   never on the value. Only one direction is stored per pair; the inverse is derived as `1 / rate` in decimal at full
   precision, so the 0.45 loss of the example above can't happen.
2. **Missing rate = Billing Issue** `missing-exchange-rate` that blocks that arrangement's Pre-bill and Invoice
   (*decided, 37*; `docs/specs/billing-arrangements.md` §13), with "Reprocessar" once the rate is loaded. Never 0, 1,
   −1, −2 or a silent "last known".
3. **Rate date** (Tenant Settings, migrated from `DTCONVDESP` and `DTCONVTABELADO`): fees and fixed fees at the rate
   frozen when the Pre-bill is generated (SISJURI's print queue); expenses at the expense date or with the fees; flat-fee
   services at the entry date, the conclusion date or with the fees. The rate looked up is the one for **the day before**
   the reference date, as in both legacy systems. Unlike SISJURI, a day with no rate (weekend, holiday) uses the latest
   rate before it within 5 Business Days, and the line's trace says so: an **Intentional Divergence**, since PTAX
   publishes no weekend rates and SISJURI firms key them by hand.
4. **Frozen** on the Pre-bill, one rate per pair, and copied to the Invoice (as `FAT_CAMBIOFATURA`, LD12
   `FAT_PREFATURA_COTACAO`); a reissued Pre-bill keeps them unless the reviewer refreshes them.
5. **Rounding:** each line is converted at full precision and rounded once with `Money.Round` (halves away from zero,
   ADR-0041 §1); a spread amount's leftover cent goes to the largest line **after** conversion, ties to the earliest
   line (*decided, 35*; §d).

### How index correction works

The fixed amount is corrected from the Matter's `DATA_BASE` to the end of the hours reference period
(`uFaturamento.pas:615`) or to the instalment's `datafinal`, rounded to 2 decimals. At issue the user is asked "O valor da
parcela não está atualizado. Deseja fazer a correção?"; Yes writes `valoratualizado` and `dataatualizacao=trunc(sysdate)`;
an error only shows a message and the invoice goes out uncorrected (`uFaturamento.pas:618-648`). `PERCORRECAO` is passed
as a whole number (:603).

**Settled from `SSJR.FAT_CORRECAOINDICE` (STR:2-158), 2026-11-30.** Arguments: base value, base date, target date,
`'V'` (corrected value) or `'I'` (factor), periodicity, index code, raise errors `'S'`/`'N'`.

1. **`PERCORRECAO` is the correction periodicity in months**, not a percentage (`vpiPeriodicidade`, STR:7, 29).
2. **Which months.** A loop runs from the month after the base month to the target month (target null = today; months
   compared as `yyyy-mm`, so the day is ignored and there is no pro-rata), and each step applies the index of the
   **previous** month (STR:27, 31, 38). So the indices used are those of the base month up to the month before the
   target month.
3. **Compound, monthly:** the running factor is multiplied by `1 + rate/100` every month (STR:141).
4. **Stepped by the periodicity:** the amount only changes on anniversaries, base month + n × `PERCORRECAO`. In that
   month the running factor, including that month's step, is captured (STR:134-137), and the result is
   `base × last captured factor` (STR:146). Between anniversaries the last correction stays. `PERCORRECAO` 0 or null
   means never corrected.
5. **`'I'` returns the running factor to the target month**, not the captured one (STR:148-154), so the factor and the
   value disagree between anniversaries. The LD12 sync asks for `'V'`.
6. **No rounding inside**; callers round to 2 decimals (LD05:6290; ATU:11112, 11116).
7. **Negative monthly rates reduce the amount**; the floor at zero is commented out (STR:60-62).
8. **A missing index month counts as 0 %** (STR:45-46, 54-57). With `'S'`, it raises -20051 only for months before the
   previous calendar month (STR:41-43), so the latest month may be missing silently. The LD12 sync always passes `'N'`.
9. **Accumulated indices are recognised by their code.** For `'SELIC'` the stored values are accumulated and the month's
   rate is `A(m−2) − A(m−1)` (a decreasing series, as Receita Federal publishes it, STR:64-97); for `'TJ'` it is
   `A(m−1) − A(m−2)` (STR:99-132). A missing earlier value counts as 0, so the whole accumulated value becomes one
   month's rate. `TABIND.TIPO` and `TABIND.MESAMES` are not read. The difference of two accumulated values is the
   monthly rate only if they accumulate **simply**; for a compound factor such as the TJSP "Tabela Prática" the exact
   monthly rate is `F(m)/F(m−1) − 1`. Which kind the Tenant stores under `TJ` is a fact of its data (Parity Run check:
   compare our corrected instalments with `VALORATUALIZADO`), not a rule.

**`SSJR.FAT_CORRECAOTABCONV`** (STR:160-219), the "conversion table" correction: `base × v(target − 1) / v(base − 1)`
from a daily table, exact days, not stepped, no periodicity. Only when the target date is today or earlier (else the
base, STR:177); a missing day leaves the base unchanged, or raises with `'S'` (the message names the base date even
when the target is missing, STR:203); a negative result returns the base (STR:210-212).

**Example 1 (index, quarterly).** Base R$ 10,000.00 on 15/01/2026, `PERCORRECAO` 3, IGP-M January 0.50 %, February
0.40 %, March 0.30 %, April 0.20 %. The first anniversary is 04/2026.

| Target date | Indices applied to the running factor | Captured factor | Value (`'V'`, rounded by the caller) |
| --- | --- | --- | --- |
| 10/03/2026 | Jan, Feb | none yet | **10,000.00** |
| 05/04/2026 | Jan, Feb, Mar | 1.005 × 1.004 × 1.003 = 1.01204706 | **10,120.47** |
| 20/05/2026 | Jan to Apr (running 1.01407115, what `'I'` returns) | 1.01204706 | **10,120.47** |

Simple interest would give 10,120.00; SISJURI is compound. With March missing and `'N'`: 1.005 × 1.004 × 1 →
**10,090.20**, with no warning.

**Example 2 (conversion table).** Base R$ 10,000.00 on 01/03/2026, target 01/06/2026; the table holds 5.0000 on
28/02/2026 and 5.2500 on 31/05/2026: 10,000 × 5.25 / 5.00 = **10,500.00**.

### Proposals for our engine

1. **Exchange Rates:** the single rule above ("Our single Exchange Rate rule"), with decisions 35 and 37.
2. **Audit on every converted line:** original amount and currency, rate, rate date, source (PTAX / manual), bulletin,
   converted amount.
3. **Correction as a pure, tested function** `Correct(amount, baseDate, targetDate, index, periodicityMonths)` that
   reproduces `FAT_CORRECAOINDICE`: compound monthly indices from the base month to the month before the target month,
   applied in steps of the periodicity, negative rates allowed, no rounding inside, `Money.Round` once on the result,
   recording every index value used. Examples 1 and 2 above become conformance cases. The index declares its kind
   (monthly %, accumulated decreasing as SELIC, accumulated increasing as TJ, or a factor) instead of SISJURI's
   hard-coded codes; the Pre-load sets `SELIC` and `TJ` to SISJURI's kinds.
4. **Missing index month = Billing Issue** `missing-index-value`, blocking that arrangement's Pre-bill, instead of
   SISJURI's silent 0 %: an **Intentional Divergence**, the same policy as decision 37 for Exchange Rates. The
   conversion-table correction follows the same rule.
7. **Sources** (checked 2026-11-29). Exchange rates: Banco Central PTAX OData,
   `https://olinda.bcb.gov.br/olinda/servico/PTAX/versao/v1/odata/CotacaoMoedaDia(moeda=@moeda,dataCotacao=@dataCotacao)?@moeda='USD'&@dataCotacao='MM-DD-YYYY'&$format=json`
   (buy and sell, bulletin type; use "Fechamento PTAX"), also `CotacaoMoedaPeriodo`; open data under ODbL. Indices: BCB
   SGS `https://api.bcb.gov.br/dados/serie/bcdata.sgs.{code}/dados?formato=json&dataInicial=dd/MM/yyyy&dataFinal=dd/MM/yyyy`,
   monthly % change: 433 IPCA, 188 INPC, 189 IGP-M (confirm 189 in the SGS metadata). A nightly job imports them; manual
   entry stays possible with a source note.

## c. Holidays

**Answer.** Neither system models state or municipal holidays. SISJURI: one holiday = one office + one exact date. LD12:
one office or all offices, a one-off date or a yearly one.

### SISJURI v11

- **`RCR.CALENDARIO`**: `DATA`, `ESCRITORIO` (office code), `ORGNCODIG`, `DESCRICAO`; key DATA + ESCRITORIO
  (`BCS/DMs/CalendarioDM.dfm:28-58, 72`; DDL not in the sources). No recurring rows.
- **Entry:** a manual screen, menu "Feriado" (`BCS/Forms/PrincipalF.dfm:181-183`, `BCS/Forms/CalendarioF.pas:29-43`).
  No import.
- **Use:** invoice due dates, through `RCR.PROXDIAUTIL(date, orgncodig)` (ATU:2537, 2688, 2836, 2911, 3572, 3728, when
  preference `DATAVENCAGENDA='N'`), `RCR.FN_PROXDIAUTIL` (ATU:9909) and `SSJR.FNDIAUTILANTERIOR` (ATU:9937).

**Settled from the print (2026-11-30).**

- **`RCR.CALENDARIO`** (STR:3891-3909): `DATA`, `ESCRITORIO` (office abbreviation, `VARCHAR2(5)`, required),
  `ORGNCODIG` (office code, **nullable**), `DESCRICAO VARCHAR2(25)`; primary key `(DATA, ESCRITORIO)`, foreign keys to
  `RCR.ESCRITORIO` by both. One row = one office and one exact date: no "all offices", no yearly rows, no half days, no
  national holidays computed; each office keys every holiday every year. Trigger `SSJR.LDESK_SYNC_TAEIUD_FERIADO` feeds
  LD12.
- **`RCR.PROXDIAUTIL(day, orgncodig)`** (STR:3790-3804): the same day if it is a business day, else the next one. Sunday
  moves +1, Saturday +2, then a holiday (`RCR.FN_VERIFICAFERIADO(day, orgncodig) <> 'F'`, not printed) moves +1 and the
  loop repeats.
- **`RCR.FN_PROXDIAUTIL(day, orgncodig, n)`** (STR:3808-3860), "utilizada no Corte TS": with `n ≤ 0` the same as
  `PROXDIAUTIL`; with `n > 0` it counts **n business days after** the day (the day itself never counts). So SISJURI's
  time-entry cut-off does read the office calendar (this note said otherwise before 2026-11-30).
- **`SSJR.FNDIAUTILANTERIOR(day, office abbreviation)`** (STR:3864-3888): the same day if it is a business day, else
  the previous one (Sunday −2, Saturday −1, a holiday −1, recursively). It reads `CALENDARIO` directly **by
  abbreviation**, while the two others go through `FN_VERIFICAFERIADO` **by office code**, so a row with a null
  `ORGNCODIG` may count for one and not the other.
- **Weekends** come from `TO_CHAR(day, 'D')` = 1 (Sunday) / 7 (Saturday) (STR:3798, 3825, 3871), which depends on the
  session's `NLS_TERRITORY`: right for BRAZIL and AMERICA, wrong where the week starts on Monday.

**Example** (office SP; 20/11/2026, Friday, keyed as a holiday). `PROXDIAUTIL(21/11/2026 Sat)` = Mon **23/11**;
`FN_PROXDIAUTIL(19/11/2026 Thu, SP, 2)` skips Fri 20 and gives Mon 23 (1), Tue **24/11** (2);
`FNDIAUTILANTERIOR(22/11/2026 Sun)` goes to Fri 20, a holiday, then Thu **19/11**.

**Mapping.** The platform's `BusinessCalendar` (`Calendar.Contracts`, ADR-0042) covers all three:
`AddBusinessDays(day, n)` for n > 0 is exactly `FN_PROXDIAUTIL` (never counting the day itself); "same day or next" is
`IsBusinessDay(day) ? day : AddBusinessDays(day, 1)` and "same day or previous" the same with −1. One difference to keep
in mind when a billing rule is ported: `FN_PROXDIAUTIL(day, office, 0)` rolls a holiday forward, while
`AddBusinessDays(day, 0)` returns the day as it is. `CALENDARIO` rows become dated Firm
Holidays of their office (until offices exist, of the Tenant; one row per office and date, so the same date in every
office can be merged into one Tenant-wide holiday only when every office has it). Nothing here is left for the Domain
Expert.

### LegalDesk 12

- **`LDESK.CAD_FERIADO`** (LD01:7202-7267): `DATA`, `DESCRICAO`, `ID_ESCRITORIO` (null = all offices), `TIPO` F fixed /
  V variable, `QUANTIDADE_HORAS` (working hours that day, e.g. a half day), `DIA`, `MES`, `ANO` (null = every year),
  `CONTA_PRAZO_JURIDICO` S/N. Unique (licence, date, office) (:7232; rule `LD/Rule/BackOffice/FeriadoUnico.cs:41-54`).
- **Entry:** screens under Cadastro Básico and the Office screen (`LD/Web/Areas/CadastroBasico/Scripts/Feriado/*.js`,
  `LD/Web/Areas/BackOffice/Scripts/Escritorio/Feriado/*.js`). The only bulk load is the SISJURI sync (LD05:4566-4574,
  trigger `ssjr.ldesk_sync_taeiud_feriado` on `rcr.calendario` at LD05:28913-28960). Defect: it finds the office by
  code; when not found `ID_ESCRITORIO` becomes null and **an office holiday becomes an all-office holiday**.
- **Business days in C#:** `LD/Rule/Helpers/DiaUtilHelper.cs` — holidays of the office plus all-office ones (:170-176);
  weekends, then yearly or same-year matches (:153-167); for legal deadlines, a holiday with `CONTA_PRAZO_JURIDICO='S'`
  counts as a business day. `CalcularPrazoDiasUteis` (:86-114) with postpone/anticipate (:129).
- **Users of it:** legal deadlines (`LD/Rule/Juridico/ExecutaTemplateWorkflow.cs:475-482`,
  `AndamentoGerarCompromisso.cs:125-126`, `AssuntoResponsavelGeraTarefa.cs:134`) and time-entry cut-off
  (`LD/Rule/Helpers/PeriodoCorteHelper.cs:91, 170, 192, 247`; `LD/Rule/Faturamento/TimesheetPeriodoCorteNDias.cs:366`,
  using the Professional's office).
- **SQL functions disagree with the C#:** `ldesk.fn_dias_uteis` / `fn_dias_uteis_ano_mes` (LD02:302-353) count only the
  office's exact-date rows, ignoring all-office and yearly holidays, and use the NLS-dependent `to_char(data,'D')`;
  `sis_fn_feriado` (LD02:596-612) ignores the office; `sis_fn_horasuteis` (LD02:1696+) has its fixed-holiday block
  commented out.

**Example.** São Paulo office: yearly 25/01 (office SP), and 21/04 Tiradentes for all offices. A 3-business-day deadline
from Friday 17/04/2026 counts Mon 20, skips Tue 21, then Wed 22 and Thu 23: due **23/04**. `fn_dias_uteis(01/04, 30/04,
SP)` does not subtract 21/04, because that row has no office, so a dashboard and a deadline disagree.

### Public sources for Brazilian holidays

| Source | Coverage | Licence / terms | Fit for a SaaS product |
| --- | --- | --- | --- |
| BrasilAPI `/api/feriados/v1/{ano}` | National (computed from Easter + fixed dates); undocumented `?uf=` | Code MIT; service terms and limits not published | Low: state results mix city holidays, miss some state ones |
| Nager.Date | National, one SP state day | Code MIT; hosted API terms allow private / non-profit use, **commercial use needs sponsorship** | No (hosted); self-hosting gives thin Brazil data |
| Invertexto api-feriados | National + state | Token; terms silent on commercial use | Weak |
| feriadosapi.com | National, state, **municipal by IBGE code**, FEBRABAN | API key; terms not readable (site refused automated access) | Only municipal API found; paid: needs its terms and a contract, ask first |
| calendario.com.br | — | API discontinued | No |
| python-holidays | National + 27 states + some cities | MIT, offline | Good cross-check in tests |
| npm date-holidays | National + 27 states + 6 cities | Code ISC, **data CC BY-SA 4.0** | Cross-check; copying its data brings share-alike obligations |
| GitHub joaopbini/feriados-brasil | National, state, municipal (IBGE code; CSV/JSON/SQL) | MIT; sources "diversas fontes da web" | Seed data after review |
| ANBIMA feriados (xls) | National bank holidays 2001-2099 | "Fonte: ANBIMA"; terms page not found | Reference for bank business days (due dates) |

**Proposal.** Compute national holidays in code from federal law (Lei 662/1949, 6.802/1980, 10.607/2002, 14.759/2023)
and test them against python-holidays and ANBIMA. Keep state and municipal holidays as curated Tenant configuration
keyed by state and IBGE `municipality_code` (ADR-0032), seeded from a reviewed open dataset, plus per-office additions and
half days. Court suspensions (feriados forenses, recesso) are not covered by any source and matter most for deadlines.
Whether Carnaval and Corpus Christi count is a Domain Expert decision.

## d. The leftover cent of a spread discount

**Answer: in practice SISJURI gives the leftover to no one.** The e-billing lines give a residue to the largest line
chosen *before* conversion; the invoice-discount spreading has a fix-up that never runs.

### E-billing line values (`EBILL_PD_VALORES_MINUTA` ATU:8794-8968, `EBILL_PD_VALORES_FATURA` ATU:8970-9133)

Same logic in both, per Matter, separately for time entries and expenses.

- **Target:** `vliSaldo := reg1.valor_h - reg1.desconto/*- reg1.desconto2*/ + reg1.saldofatproxfat - reg1.fatsaldoant`
  (ATU:8863 / 9033). `desconto` is the cap excess (`sum(descontoexcedido)`); the spread invoice discount `desconto2`
  (`sum(descontorateado)`, ATU:17530-17531) is **commented out**, so the invoice discount never reaches the e-billing
  lines. Expenses (`vliSaldo := reg1.valor_d`, :8925 / 9092) get no discount.
- **Line share of the cap discount:** `reg1.desconto * ((reg.valor * rcr.indice_conv2(moedaFatura, reg.moeda, dataEmi)) / reg1.valor_h)`
  (:8872 / 9042), at the issue-date rate, while the line itself is converted with the invoice's frozen rate
  (`FAT_FN_INDICEMULT(... fat_fn_indice_minuta|fatura ...)`, :8882 / 9052), rounded to 2 decimals.
- **"Largest" line:** `if (reg.valor) > vliValMaior then ... vliCodMaior := reg.numero` (:8876-8879 / 9046-9049). It
  compares the raw `valor` **in the line's own currency, before conversion and before the discount**. Ties: strict `>`,
  so the first in cursor order wins — the lowest time-entry number (`order by t.numero`, :8817 / 8990) or expense code
  (:8831 / 9003).
- **Applying it:** `if vliSaldo <> 0 then update ... set ebilling_valor = ebilling_valor + vliSaldo where cod_timesheet = vliCodMaior`
  (:8899-8910 / 9068-9078). If every line is ≤ 0, `vliCodMaior` stays 0 and the residue is lost. The "residue" also
  carries the cap balances of (f), not just rounding.

**Example 1 (rounding, tie).** Invoice in BRL; three time entries #101-#103, each USD 200.00 at 5.00 = R$ 1,000.00;
`valor_h` 3,000.00; cap discount 100.00. Each line: round(1,000 − 33.3333) = 966.67; sum 2,900.01; target 2,900.00;
residue −0.01. All tie at 200, so #101 becomes 966.66.

**Example 2 (currency).** #201 is USD 300 (R$ 1,500), #202 is BRL 1,000. The comparison is 300 against 1,000, so #202
gets the residue although #201 is the larger line in invoice currency.

### Spreading the invoice discount across Matters (`SSJR.FAT_FATURAMENTO.pdCalculaValorDesconto`)

Two copies diverge:

- **OBJ:13106-13290.** Each Matter's share is `round(valorh_faturado / totfaturado * descontofatura, 2)` (:13129-13137),
  cursor in ascending order of `valorh_faturado, valortab, valord_faturado, pasta` (:13161), so the last Matter is the
  largest in its own currency. The fix-up "aplica a diferenca no ultimo caso (maior valor h)" (:13246-13253) **never
  runs**: `vliTotDescRateado` is declared without a value (:13124), `NULL + x` stays NULL (:13238), and
  `vliDescontoFilaImp - NULL <> 0` is never true.
- **ATU:20750-20909** (later script): the same share, no `order by` (:20801), no running total, no fix-up at all.

Either way the shares can miss the typed discount by a cent or more. Which copy is installed needs the dump of the
`SSJR.FAT_FATURAMENTO` package body.

**Example.** Invoice discount R$ 100.00 over three Matters of R$ 1,000.00 each: 33.33 × 3 = 99.99; the client sees a
discount of 100.00 on the invoice header and 99.99 in the Matter breakdown.

**Decided (owner, 2026-11-30, decision 35):** spread at full precision, round each share, and give the remainder to the
largest line **after conversion to the invoice currency**, ties to the earliest line (lowest date, then id); the same
rule for e-billing lines and Matter shares (Matters: largest base after conversion, ties to the lowest Matter number),
in the shared rounding helper. It is an **Intentional Divergence**: SISJURI compares lines before conversion (Example 2
above) and, for Matter shares, never applies its fix-up. Recorded in ADR-0038 §9, ADR-0045 §5 and their Specs.

## e. Range fee types 018–020 and 032–036

- **Where they appear.** BO4:1741-1744: "Tipos 007 a 031 - carga inicial a partir do Protheus (NRA010 / NTH010 ...). Os
  tipos com faixa de valor (018, 019, 020 e 032 a 036) não foram importados." The other names are seeded at
  BO4:1547-1672. No Protheus source (`.prw`/`.tlpp`) exists on `/mnt/e/Projetos`, and the names of these eight types are
  nowhere in `_trunk`.
- **TOTVS documentation** (help-centre and TDN pages; read through search results because the sites refuse automated
  access): **018 = "Fixo (Partido) com Faixa de Valor (Quantidade de casos)"**: like 003 Fixo-Partido, but the
  instalment comes from how many Matters the contract has and which range that number falls in. Set on the contract
  (JURA096): "Tipo Faixa", a "Faixas de Valores" grid (table NTR) with ranges that must not overlap or leave gaps, and
  "Tipo Valor" = fixed, unit or "útil" value. The Protheus 12 release notes: "Faturamento por Faixa de Valores… cálculo
  do valor de honorários com base nas horas, valores dos Time Sheets ou quantidade de casos ativos vinculados ao
  Contrato". **019, 020 and 032–036 are not confirmed**; by the naming pattern they are likely the range variants
  by hours and by time-entry value, alone or combined with fixed fees or a cap. A dump of `NRA010` / `NTH010` from a
  standard Protheus install (catalogue data, not customer data) would settle the names.
- **SISJURI's equivalent (code found).** Matter tab "Fat. Hora Faixa" (`BCS/Frames/CasoFatHoraFaixaFA.dfm`): table type
  Static or Progressive (:36-42), calculation H hours / V value / Q quantity of Matters (:178-206), range from / to,
  amount to charge, % to charge, rate table, unit value, "considerar os casos encerrados no mês"; stored in
  `SSJR.CAD_TABELAHORA`. Calculation: `fnCalculaTabelaHora` in `SSJR.FAT_FATURAMENTO` (ATU:21648-21944; OBJ:14067),
  called only for V and H (ATU:20525-20527).
  - **Static** (ATU:21809-21845): the measure (total hours or total time-entry value) must fall in exactly one range,
    else error -20051. That range charges its fixed amount, or % × total value, or re-prices every time entry at its rate
    table × %, or the total value.
  - **Progressive** (ATU:21847-21938): tiers in ascending order. By value, each tier adds its fixed amount or
    `(min(total, to) − from) × %`. By hours, time entries are walked in date order and hours are split across tier
    boundaries, each tier pricing its hours at its own rate table × %, or adding its fixed amount. Each step is logged
    in `SSJR.FAT_FAIXA`.
  - **Quantity of Matters:** only screen checks (`CasoFatHoraFaixaFA.pas:93, 317, 427`), no billing calculation in the
    sources. The LD12 sync values a `Q` Matter's fixed instalment with `SSJR.CAD_FN_RECALC_QTD_CASOS(client, Matter,
    instalment)` (LD05:6284, 16935), whose body is still not printed: it is where type 018's arithmetic lives.
  - **Crossing a tier boundary.** The package splits the entry that crosses a boundary: the tier takes `to −
    accumulated` hours and the rest is carried to the next tier on the same entry (ATU:21887-21923); a tier with a fixed
    amount adds it once when reached and prices no hours (ATU:21878-21880, 21902, 21910). By value, each tier adds
    `(min(total, to) − from) × %`, so tiers written 0–10,000 and 10,000.01–20,000 lose 0.01 × % per tier: the ranges are
    meant to be contiguous and inclusive, as the screen's "no overlap, no gap" check implies.
- **The printed standalone `SSJR.FAT_FN_CALCULATABELAHORA`** (STR:3486-3687) is an older copy, not the billing one: it
  is called only by the LD12 sync, to show the value of a Matter's fixed instalments in LD12 (LD05:6293, 16944, 40161;
  grant at LD05:4038). It differs from the package function (it re-walks every entry per tier and uses a 0.01 offset
when an entry crosses into a tier, STR:3630, 3658) and is wrong in three ways: its totals query has no `SUM`
  (STR:3549-3563), so with more than one unbilled time entry it fails into its handler and both totals become 0; a
  **static by hours** table compares the **value**, not the hours (STR:3570-3571); and it converts at today's rate with
  the double inversion of §b (STR:3514). The LD12 instalment values of band Matters therefore can't be trusted as a
  Parity reference; the Pre-load must recompute them. `SSJR.FAT_FAIXA` (STR:3748-3762) is only the log of the package
  calculation (Matter, tier, type, amount, %, index, original fees, rate table, result, Pre-bill, User).

**Example.** Tiers: 0–10 h at the Senior table (R$ 500/h), 10–30 h at the Standard table (R$ 300/h), 30–999 h at 50% of
the Standard table. A month with 35 h, **progressive**: 10 × 500 + 20 × 300 + 5 × 150 = **R$ 11,750**. **Static**, same
ranges: 35 h falls in 30–999, so all 35 h at 150 = **R$ 5,250**. Static by value with a fixed amount: total time-entry value
R$ 14,000 falls in the R$ 0–20,000 range → charge R$ 8,000 flat. Type 018 by quantity: 1–10 active Matters R$ 5,000/month,
11–25 R$ 9,000/month; with 12 active Matters the instalment is R$ 9,000.

## f. Carried-over balances in e-billing

- **What they are.** The only balances in `EBILL_PD_VALORES` belong to the **per-invoice cap** ("Valor Limite por
  fatura: o sistema irá faturar somente até este valor. Se o valor da fatura for maior que o limite, será guardado este
  saldo para as próximas faturas", `BCS/Docs/Documents/BCSCadastro.rtf:2790-2791`):
  - `rcr.fatpasta.saldofatproxfat` = excess deferred to later invoices;
  - `rcr.fatpasta.fatsaldoant` = earlier excess billed now.
  Calculation ATU:20499-20521 ("Deixa saldo para as próx faturas" / "Utiliza saldo"); copied at ATU:18456-18467 and
  17122-17132; balance on hand `fat_saldobancohoras_moeda` = Σ(deferred − used) (ATU:9136-9200); group in
  `SSJR.FAT_SALDOLIMITE` (ATU:18471-18497); the cancel screen warns when later invoices used the balance
  (`BCSFaturamento/Frames/OperacaoFaturaDetalheFA.pas:171-199`).
- **Not part of it:** advances (`valoradiantamento`, `SSJR.FAT_VW_SALDOADIANTAMENTO`, `RCR.FN_VERIFICAADIANTAMENTO`),
  the invoice discount (`desconto2`), prior-invoice balances, retainers or partial payments.
- **Sign error: confirmed from the code (2026-11-30).** Billed fees are `vlh + vlt − saldofinalproxfat + valorutilfat`
  (ATU:20556-20562; with the cap excess `descontoexcedido` taken off at ATU:20572), where the deferred excess is
  `fees − per-invoice cap` (computed in the cap's currency and converted back) when the fees reach the cap, and the
  balance used is `min(cap − fees, balance on hand)` otherwise (ATU:20499-20521). The Pre-bill stores `pre_fatpasta.valor_h = valorts`, the time-entry
  value **before** both balances, with `saldofatproxfat = saldofinalproxfat` and `valorutilfat` (ATU:17122-17132).
  `EBILL_PD_VALORES_MINUTA` reads exactly those columns (`pfp.valor_h`, `pfp.saldofatproxfat`,
  `pfp.valorutilfat fatsaldoant`, ATU:8796) and targets `valor_h − desconto + saldofatproxfat − fatsaldoant`
  (ATU:8863; `_FATURA` at :9033). The lines add up to about `valorts − desconto` (ATU:8869-8894), so the residue put on
  the largest line is `+deferred − used`, and the e-billing total differs from the invoice by **2 × (deferred − used)**.
  `RCR.FNLIMITE` (STR:3689-3725) is not involved: `'i'` returns `max(a − b, 0)` and `'s'` returns `min(a + b, limit)`;
  billing uses `'i'` only for the overall-cap excess (`FNLIMITE('i', fees, RCR.LIMITE(already billed + opening balance,
  cap))`, ATU:20572). `SSJR.FAT_SALDOLIMITE` (STR:3729-3746) keeps one row per balance group: Client, Matter, amount
  (negative = deferred, positive = used, ATU:18480-18481), currency, reference period, status N/F/W and cancelled. The
  LEDES writer that reads these values was never found, so whether a vendor received the wrong totals can't be told
  from code; the platform does not reproduce it (option 1 below, recommended).

**Example.** Cap R$ 10,000 per invoice. Invoice A: fees R$ 12,000 → bills 10,000 and defers 2,000. E-billing target =
12,000 + 2,000 = 14,000; lines add to 12,000, so +2,000 lands on the largest line: e-billing lines total 14,000 against an
invoice of 10,000. Invoice B: fees 7,000 + 2,000 used = bills 9,000; target 5,000, so −2,000 lands on the largest line.

**Options in LEDES** (no format has a balance-forward field: 1998B and 1998BI have none, `INVOICE_NET_TOTAL` is total
minus tax; XML 2.x has discounts, credits, funds applied and credit notes, see `ledes-formats.md` §4):

1. **Recommended:** keep the cap out of the time-entry lines. Bill only what the invoice charges: trim the lines over the
   cap with a negative `LINE_ITEM_ADJUSTMENT_AMOUNT` (1998B / 1998BI) or `fee_item_disc_cred` / `matter_disc_cred`
   (XML); when the deferred excess is billed later, send those original time entries (or one adjustment line) and say
   so in `INVOICE_DESCRIPTION`.
2. One invoice-level adjustment line (−deferred / +used) so `INVOICE_TOTAL` equals the invoice. Simple, but some
   e-billing vendors reject such lines or require line detail.
3. Credit note or rebill (XML 2.2) for corrections only, not for routine deferral.
4. Never move the balance onto the largest line as SISJURI does: it misstates one timekeeper's line under UTBMS review.

## g. Client and Matter numbering (`CAD_FN_NUMERACAOCLI`, `CAD_FN_NUMERACAOCASO`)

`docs/specs/matter-numbering.md` (ADR-0049) is not on `main` yet (PR #81); its last open question, whether SISJURI's
next-number functions read `NUMCASOCLI` and fill gaps, is answered here, and PR #81 should take this section.

- **Next Matter number** (`SSJR.CAD_FN_NUMERACAOCASO(client)`, STR:953-1022): `NVL(MAX(pasta), 0) + 1` over
  `RCR.PASTA` (STR:969-971), **for that Client only when `NUMCASOCLI = 'S'`**, otherwise over every Matter of the Tenant
  (STR:972-974). **Gaps are never reused.** Two optional filters narrow the `MAX`:
  - `LACNUMCASO = 'S'`: only numbers below `RCR.FN_CUSTOMIZANUMCASOS(cod_cliente)` count (STR:976-978), a per-Client
    **ceiling**, so numbers kept above it (a reserved range) don't push the sequence;
  - else, if preference `NUMCUSTOMCASO` holds text, that text is appended **as raw SQL** to the `WHERE` clause
    (STR:980-992): a Tenant-specific filter that only its value (a preference row, not printed) can explain.
  If the number found already exists **for that Client**, the function runs the plain query again without the filters
  (STR:1003-1021), i.e. the overall (or per-Client) maximum + 1. No lock: two users saving at once can get the same
  number, and the second save fails on the key.
- **Next Client code** (`SSJR.CAD_FN_NUMERACAOCLI`, STR:1026-1076): `NVL(MAX(cod_cliente), 0) + 1` over every Client, below
  `RCR.FN_CUSTOMIZANUMCLIENTE` when `LACNUMCLIENTE = 'S'` (STR:1045-1047), with the same "taken → plain maximum + 1"
  fallback. No per-group blocks here: the company-group blocks (`UTILNUMESTRUTCLIENTE`) are computed by the Client screen
  (`ClienteFA.pas:182-224`), not by this function.

**Migration mapping (settled).** As in `matter-numbering.md`: `NUMCASOCLI = 'S'` → scope `client`, otherwise `tenant`;
codes kept as they are; counters raised to the highest number in the scope; next number = counter + 1, never a gap
(the same as SISJURI). Added by this research:

1. When `LACNUMCASO` or `LACNUMCLIENTE` is `'S'`, SISJURI's next number is the highest **below the ceiling**, not the
   highest overall. The Readiness Scan reports the preference and, per scope, how many numbers lie at or above the
   ceiling (codes and counts only); the counter is then set to the highest number below the ceiling, the reserved
   numbers stay typed codes (`manualNumbers = allowed`), and the Intentional Divergence `numbering-ceiling` says that
   the platform has no ceilings (a later Tenant Setting if a Tenant needs one). The ceiling functions' bodies are not
   printed (see the last section).
2. When `NUMCUSTOMCASO` is not empty, the Readiness Scan reports it as a warning for the Tenant Admin to read (it is
   SQL, never executed by the platform; ADR-0009).

**Example.** `NUMCASOCLI = 'S'`, Client 1023 has Matters 1-6 and 9000 (a reserved number), `LACNUMCASO = 'S'` with
ceiling 9000 → SISJURI's next is 7; the platform's counter is set to 6, so the next is `1023/7` too, and 9000 stays.
With `NUMCASOCLI = 'N'` and the Tenant's highest Matter number 104,233 (any Client), the next Matter of every Client is
104,234.
When a counter set below a reserved number reaches it, the generator must skip the taken number instead of failing
(SISJURI jumps to the plain maximum + 1 in that case); PR #81's "next number" rule should say so.

## h. Defaults for new Clients (`SSJR.CAD_PADRAOCLIENTE`)

**DDL** (STR:3764-3788), "Dados Padrões no Cadastro de Cliente por Moeda e Tipo (Pessoa Física/Jurídica/Estrangeira)":
one row per **(currency, person type)** (unique index `CAD_PADRAOCLIENTE_I`), all required except the last:

| Column | Meaning | Platform default it becomes |
| --- | --- | --- |
| `MOEDA` | currency (key) | the Client's Billing Currency the row applies to |
| `TIPO` | F individual, J company, E foreign (key) | the Person kind (Natural Person, Legal Person, foreign) |
| `CODIGOREL` | invoice layout | invoice template |
| `TABHONOR` | rate table | default Rate Table (copied to new Matter Rate Terms) |
| `ORGNCODIG` | billing office | billing office |
| `FORMA_PGTO` | payment method | payment method |
| `CTANCODIG` | bank account for that payment method | bank account |
| `COD_RELCARTACOB` | collection letter layout (optional) | collection letter template |

**How it is applied** (unchanged from §a): when a **Client** is created, its currency and person type pick the row and
the screen fills those fields (`BCS/Frames/ClienteFA.pas:656-690`); the language comes from the currency
(`SSJR.CAD_IDIOMA.SUGESTAOMOEDACASO`). Then the Client's own fields are copied into each new Matter (§a). So SISJURI
has two levels of defaults: Tenant → new Client, and Client → new Matter.

**Mapping (decision 36).** A Tenant-level **Client defaults** list (Tenant configuration, ADR-0019 / ADR-0044), keyed by
Billing Currency and Person kind, prefills a new Client's billing defaults (editable); the Client's billing defaults are
then copied into each new Billing Arrangement and Matter (ADR-0045 §3), with the explicit, previewed "apply to existing
Matters" action for later changes. The Pre-load maps each `CAD_PADRAOCLIENTE` row to one entry (it is configuration,
not personal data) and archives the table. The term "Client defaults" needs a glossary entry before it is named in code.

## i. Hourly rates, history and revaluation

`SSJR.CAD_PK_HISTORICO`, `SSJR.FAT_VW_VALORHORAADVG` and `SSJR.FAT_PD_REVALORIZATS` are settled in
`docs/legacy/rate-exceptions-research.md` §6.

## Objects referenced but not in the sources

To print with `make legacy-structure` (code and structure only). Owners as qualified in the code.

**Printed on 2026-11-30 and settled above:** `SSJR.FAT_CORRECAOINDICE`, `SSJR.FAT_CORRECAOTABCONV`, `SSJR.FAT_FN_INDICE`,
`SSJR.FAT_FN_INDICE_D`, `SSJR.FAT_FN_INDICEMULT`, `SSJR.FAT_FN_INDICE_FATURAMENTO`, `SSJR.FAT_FN_TABCONV`,
`RCR.INDICE_CONV2`, `RCR.TABCONV`, `RCR.TABVAL_D`, `RCR.TABIND`, `RCR.TABIND_M`, `SSJR.FAT_CAMBIOFATURA`,
`SSJR.CAD_FN_NUMERACAOCASO`, `SSJR.CAD_FN_NUMERACAOCLI`, `SSJR.CAD_PK_HISTORICO`, `RCR.PDATUALIZACASOS`,
`SSJR.FAT_VW_VALORHORAADVG`, `SSJR.FAT_PD_REVALORIZATS`, `SSJR.FAT_FN_CALCULATABELAHORA`, `RCR.FNLIMITE`,
`SSJR.FAT_SALDOLIMITE`, `SSJR.FAT_FAIXA`, `SSJR.CAD_PADRAOCLIENTE`, `RCR.PROXDIAUTIL`, `RCR.FN_PROXDIAUTIL`,
`SSJR.FNDIAUTILANTERIOR`, `RCR.CALENDARIO`.

**Still to print** (none blocks a decision above; each refines a Parity check): `SSJR.FAT_FN_INDICE_FILAIMP`,
`SSJR.FAT_FN_DATAEMICANCFATURA` (the print-queue rate and the office's issue date of §b); `SSJR.FAT_FATURAMENTO`
package body (which copy of `pdCalculaValorDesconto` and `fnCalculaTabelaHora` is installed);
`SSJR.CAD_FN_RECALC_QTD_CASOS` (bands by quantity of Matters, type 018); `RCR.LIMITE`; `RCR.FN_VERIFICAFERIADO`;
`RCR.FN_CUSTOMIZANUMCASOS`, `RCR.FN_CUSTOMIZANUMCLIENTE` (numbering ceilings); `SSJR.FAT_FN_CALCULAVALORHORA`,
`SSJR.FAT_VW_DETHONOR_ANOMES`, `RCR.DETHONOR_ANOMES_VW`, `SSJR.CAD_PD_HISTORICOTABHONOR` (rate history, §i); the
triggers that call `CAD_PK_HISTORICO`. The earlier full list follows.

- **Correction and conversion:** `SSJR.FAT_CORRECAOINDICE`, `SSJR.FAT_CORRECAOTABCONV`, `SSJR.FAT_FN_INDICE`,
  `SSJR.FAT_FN_INDICE_D`, `SSJR.FAT_FN_INDICEMULT`, `SSJR.FAT_FN_INDICE_FATURAMENTO`, `SSJR.FAT_FN_INDICE_FILAIMP`,
  `SSJR.FAT_FN_INDICE_MINUTA`, `SSJR.FAT_FN_INDICE_REIMPRESSAO`, `SSJR.FAT_FN_TABCONV`, `SSJR.FAT_FN_DATAEMICANCFATURA`,
  `RCR.INDICE_CONV2`; tables `RCR.TABCONV`, `RCR.TABVAL_D`, `RCR.TABIND`, `RCR.TABIND_M`, `RCR.MOEDA`,
  `SSJR.FAT_CAMBIOFATURA`, `SSJR.FAT_CAMBIOFATURA_TMP`, `SSJR.FAT_CAMBIOMINUTA`, `SSJR.FAT_CONDVENCIMENTOS`.
- **Billing engine:** package `SSJR.FAT_FATURAMENTO` (to settle which copy of `pdCalculaValorDesconto` and
  `fnCalculaTabelaHora` is installed), `SSJR.FAT_FN_CALCULATABELAHORA`, `SSJR.CAD_FN_RECALC_QTD_CASOS`,
  `SSJR.FAT_PD_REVALORIZATS`, `SSJR.FAT_PD_OCORRENCIA`, `SSJR.FAT_VW_VALORHORAADVG`, `SSJR.CAD_FN_PREF`,
  `SSJR.CAD_FN_PREFERENCIA`, `RCR.FNLIMITE`, `RCR.LIMITE`, `RCR.FN_VERIFICAADIANTAMENTO`, views `RCR.VW_DESPESA`,
  `SSJR.FAT_VW_SALDOADIANTAMENTO`; tables `RCR.FATURA`, `RCR.FATPASTA`, `RCR.PRE_FATPASTA`, `RCR.TIME_SHEET`,
  `SSJR.TIME_SHEET_FATURA`, `SSJR.DESPESA_FATURA`, `SSJR.FAT_SALDOLIMITE`, `SSJR.CAD_TABELAHORA`, `SSJR.FAT_FAIXA`
  (the table listing also names any trigger on them).
- **Clients, Matters, numbering, history:** `SSJR.CAD_FN_NUMERACAOCASO`, `SSJR.CAD_FN_NUMERACAOCLI`,
  `SSJR.CAD_PK_HISTORICO`, `RCR.PDATUALIZACASOS`; tables `RCR.CLIENTE`, `RCR.PASTA`, `SSJR.CAD_PADRAOCLIENTE`,
  `SSJR.CAD_PREFERENCIA` (structure only; the preference values themselves are rows and stay out).
- **Holidays:** `RCR.PROXDIAUTIL`, `RCR.FN_PROXDIAUTIL`, `SSJR.FNDIAUTILANTERIOR`, table `RCR.CALENDARIO`.
- **Dashboard:** `GERENC_PD_CARGADASHBOARD` (owner not stated in `lddashboard-research.md`).
