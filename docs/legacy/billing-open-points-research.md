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

Many SISJURI objects are referenced but have no source or DDL in either tree. The last section lists them. The owner can
print their code with `make legacy-structure` (see `docs/specs/migration-clients-matters.md`, "Reading legacy code and DDL").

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

**For our engine.** Copy at creation (what users know), with an explicit, previewed "apply to existing Matters" action
that lists the fields and Matters it will change, and an audit entry. Avoid silent read-time inheritance on billing
fields: an invoice must not change because a Client was edited later.

## b. Currency conversion and fixed-amount correction

### What FAT_CORRECAOINDICE and FAT_CORRECAOTABCONV are

They are **SISJURI functions owned by `SSJR`**, not LD12 tables. LD12 only gets `EXECUTE` on them (LD05:4040, 4042) and
calls them when it syncs fixed-fee instalments into `LDESK.CAD_CASO_PARCELAS` (initial load LD05:6288-6290;
`CAD_PK_INTEGRACAO_SSJR.PD_CasoParc_SSJR` LD05:16802, calls at 16939-16941; `gerenc_pd_cargainicial_ssjr`
LD05:40156-40158). **Their source is in neither tree.** Signatures inferred from the calls:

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

### How index correction works

The fixed amount is corrected from the Matter's `DATA_BASE` to the end of the hours reference period
(`uFaturamento.pas:615`) or to the instalment's `datafinal`, rounded to 2 decimals. At issue the user is asked "O valor da
parcela não está atualizado. Deseja fazer a correção?"; Yes writes `valoratualizado` and `dataatualizacao=trunc(sysdate)`;
an error only shows a message and the invoice goes out uncorrected (`uFaturamento.pas:618-648`). `PERCORRECAO` is passed
as a whole number (:603). Compound or simple, month lag, pro-rata and the meaning of `MESAMES` are **inside the missing
`FAT_CORRECAOINDICE`**: its dump is needed before we write the rule.

**Example.** BRL 10,000.00, base 01/2026, monthly index 0.50%, 0.40%, 0.30%. Compound: 10,000 × 1.005 × 1.004 × 1.003 =
10,120.47. Simple: 10,000 × 1.012 = 10,120.00. The R$ 0.47 difference is why the formula must be explicit.

### Proposals for our engine

1. **One exchange-rate service** (in a `.Contracts` project): `RateFor(from, to, asOf, rateType)` returns the rate with
   its source, bulletin, date and precision; never 0 or 1 by default. Store rates as `numeric(18,10)`, unique on (pair,
   date, type), never on the value; derive the inverse in decimal at full precision.
2. **Explicit date rule**, a Tenant Setting recorded on every line: previous business day of the invoice date (the
   legacy default) or the service date. Weekends and holidays use the last PTAX before the date, only within a declared
   look-back (e.g. 5 business days), and the fallback is recorded.
3. **Audit on every converted line:** original amount and currency, rate, rate date, source (PTAX / manual), bulletin,
   converted amount. Freeze the rates on the Pre-bill and copy them to the Invoice, as `FAT_CAMBIOFATURA` and
   `FAT_PREFATURA_COTACAO` do.
4. **One rounding rule**, decimal arithmetic, in the shared rounding helper: convert each line at full precision, round
   each line (or the total) to 2 decimals, and give the remainder to one defined line (see d). Legacy paths disagree, so
   the Domain Expert chooses which.
5. **Missing Exchange Rate / Missing Index Value Billing Issues** that block issuing that Invoice only, with "retry"
   once the rate is loaded. No silent 0, 1 or "last known".
6. **Correction as a pure, tested function:** `Correct(amount, baseDate, targetDate, index, compound|simple, lagMonths,
   proRata, percentApplied, floorAtZero)`, recording the index values used. Conformance cases come from the dumped
   `FAT_CORRECAOINDICE`.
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
  preference `DATAVENCAGENDA='N'`), `RCR.FN_PROXDIAUTIL` (ATU:9909) and `SSJR.FNDIAUTILANTERIOR` (ATU:9937). None of
  these has source in the tree. No time-entry cut-off or deadline code in the SISJURI sources reads it.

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

**For our spec:** there is no legacy rule to copy. Proposal: spread at full precision, round each share, and give the
remainder to the largest line **after conversion to the invoice currency**, ties to the earliest line (lowest date, then
id); the same rule for e-billing lines and Matter shares, in the shared rounding helper. Domain Expert to confirm.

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
    sources.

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
- **Suspected sign error.** Billed fees are `valorts + valortab − descontoexcedido − saldofinalproxfat + valorutilfat`
  (ATU:20668, 20561); the e-billing target is `valor_h − desconto + saldofatproxfat − fatsaldoant` (ATU:8863 / 9033), the
  opposite sign for both balances. To confirm with one synthetic invoice in the reference environment; the LEDES writer
  that reads these values was not found and may correct it.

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

## Objects referenced but not in the sources

To print with `make legacy-structure` (code and structure only). Owners as qualified in the code.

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
