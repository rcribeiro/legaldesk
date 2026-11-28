# Conditions, formulas and filters stored as data in the Legacy Solution

This is a static reading of both codebases, made on 2026-11-28 (no customer data, no live database). It lists what the Configuration Translator must convert into Conditions and Formulas (ADR-0019, ADR-0023) and what the Readiness Scan must flag. The examples in `spikes/expression-language/cases.json` come from here.

Paths are relative to the legacy working copies: LegalDesk 12 at `_trunk/LegalDesk`, SISJURI v11 at `sisjuriv11`.

## LegalDesk 12

| Mechanism | Storage | Syntax | Becomes |
|---|---|---|---|
| Profile data restriction | `SIS_RESTRICAO.RESTRICAO` + `INCLUDES`, `SIS_RESTRICAOPERFIL` | Dynamic LINQ over the screen's ViewModel. Tokens `$USER_ID $PROF_ID $PROF_GERENCIADO_ID $SIGLA $CURRENT_PROFILE $CURRENT_LOCALE $CURRENT_DATETIMEOFFSET(ms)`. Evaluator: `WebUtil/Dal/CachedRestrictionApplier.cs` | Row-level Condition (translatable subset → EF query) |
| Gatilho condition | `SIS_GATILHO.CONDICAO`, `RULE_ACTION` I/U/D/*, `SIS_GATILHO_PERFIL` (`ATIVO='N'` excludes a profile) | Dynamic LINQ over `_new`, `_old` and `_action`. Evaluator: `Trigger/Parse/FilterParser.cs`. No UI was found; rows are inserted by SQL | Automation Condition |
| Gatilho actions | `SIS_GATILHO_ACAO` (ORDEM, operation, PARAM1–4); `SCRIPT` CLOB is unused | A stack machine with about 74 verbs, including DML, `INVOKE` (reflection), `SEARCH`, loops and `GOTO` (`Trigger/Operation/**`) | Not translatable. Automation actions or a standard feature; listed by the Readiness Scan |
| Monetary-correction Formula | `CAD_INDICE.FORMULA_VALOR_ATUALIZADO`, `CAD_JURO.FORMULA`, `CAD_CALCULO.FORMULA_CALCULO` | Dynamic LINQ returning `Decimal?` over `_valorInicial`, `_vlrIndiceDtValor`, `_dataValor` and similar, plus `f*` functions. Evaluator: `Service/Juridico/LegalCalculator.cs` | Formula. The `f*` functions that query tables become host functions |
| Dictionary field attributes | `SIS_DICIONARIO_*.CAMPOS` (JSON), turned into code by IL generation | `RequiredIf(field, "C\|E\|I")`, `ReadOnlyIf(field, Operator, value)`, `MaskIf`, `AutoFill`, `DefaultValue`, `RegularExpression` | Layout Conditions |
| Lookup fixed filter | `[KendoDataSource(FixedFilter=…)]` | Kendo filter JSON plus macros (`$CURRENT_PROFISSIONAL`, `$PREF_<NAME>`, `$TODAY`). Evaluator: `WebUtil/View/ViewBuilder.cs` (`MacroSubstitution`) | Lookup Condition |
| Search-bar defaults | `SIS_PESQUISACAMPOS.VALOR_DEFAULT`, `OPERADOR` | Operator plus macros (`$PROFISSIONAL_LOGADO $HOJE $ANO_ATUAL $PREF_<KEY>`) | Saved filter defaults |
| Saved grid filters | `SIS_FILTRO_GRID.FILTRO`, `SIS_FILTRO.FILTRO` | Kendo/OData filter JSON | Saved filters (structured) |
| Workflow template criteria | `JUR_TEMPLATE_WORKFLOW.CONFIGURACAO` | `[{Campo, Operador, Valor}]`. Operators: I, D, C, NC, GT, LT, GTE, LTE, and A (changed). `CONDICAO_EXCLUSIVA` S = AND, N = OR (`Rule/Helpers/TemplateWorkflowPreviaHelper.cs`) | Automation Condition |
| Action restriction and rule switches | `SIS_RESTRICAOACAO.ACAO`, `SIS_PERFIL_RULE` | Comma list, `*`, `!action` | Permissions (not Conditions) |
| Raw SQL | `SIS_MAIL_CONFIG.SQL_ENVIO/SQL_UPDATE`, `DB_DRE_TIPOS.CAMPO_VALOR`, `SIS_SYNC_CHECKLIST.INVARIANTE_SQL` | SQL | Not translatable; listed by the Readiness Scan |

## SISJURI v11

| Mechanism | Storage | Syntax | Becomes |
|---|---|---|---|
| Tax base formula | `FINANCE.FIN_VATRIBUTOS.VATBASECALC` plus rate, deduction and min/max columns | `+ - * / ( )`, `$CONSTANT`, `$<tribute>`. One operation per pair of brackets, no precedence. Evaluator: `Repositorio/Compartilhado/Forms/ValorAgregadoCalculoF.pas` | Tax calculation is product code (ADR-0023); the parameters become typed Tenant Settings |
| Import/export layout | `FINANCE.FIN_LAYOUTIMPEXP.LAYPARAMETROS` | Pipe and `#` delimited text. Operators Igual, Diferente, Maior que, Menor que, Em; all compared as text (`BCSCadastro/Frames/LayoutImpExpProcessamentoFA.pas`) | Import Conditions plus a layout definition; the optional lookup SQL is flagged |
| Profile SQL restriction | `SSJR.CONF_RESTRICAO` (ALIASES, FILTRO), `CONF_PERFILRESTRICAO` | An Oracle WHERE fragment merged into the screen SQL (`Repositorio/FrameWork/Units/uConfiguradorProvider.pas`) | Row-level Condition when it is simple; otherwise flagged by the Readiness Scan |
| Configurador | `SSJR.CONF_VISAO.TELA/REGRAS` | XML (`Repositorio/Configurador/screen.xsd`, `business.xsd`). Sets RTTI properties, enables or disables actions, makes fields required or read-only, sets defaults | Layout and permissions |
| Saved Advanced Filter | `SSJR.BAS_PESQUISAGRAVADA.PARAMETROS` | XML holding full SQL text plus a Delphi filter string | Structured part becomes saved filters; the SQL is flagged |
| Search configuration | `SSJR.BAS_CONFIGPESQUISA.CONFXML` | XML restriction tree (`pesquisa.xsd`) | Saved filter defaults |
| Case "Ocorrência" rules and formulas | `SSJR.CAD_OCORRENCIA_REGRAS.REGRA`, `CAD_OCORRENCIA_FORMULA.FORMULA` | `$VARIABLE` tokens. The evaluator `SSJR.FAT_PD_OCORRENCIA` is **not in the repository** | Unknown until the procedure is read from a customer database |
| Preferences with exceptions | `SSJR.CAD_PREFERENCIA` (+ `SQLTABELA`) | Scalars; `SQLTABELA` holds lookup SQL | Tenant Settings |
| Hourly-rate rules | `CAD_EXCHONCATEG_HIST`, `CAD_EXCHONPROF_HIST` | `REGRA` F, V or P, plus value and cumulative flag | Typed billing parameters (Rule Catalogue) |
| Due-date rules | `CAD_CAS_DIASVENC`, `CAD_CLI_DIASVENC` | `TIPO` D, M or S, value, business days, last day | Typed billing parameters (Rule Catalogue) |
| Success-fee conditions | `RCR.CONDICAOEXITO`, `RCR.DETALHECONDEXITO` | Percentage or value bands by year | Typed billing parameters (Rule Catalogue) |
| Text templates | `SSJR.CAD_SERVICONFE.TEXTO_PADRAO` and others | `{PLACEHOLDER}` replacement | Templates |
| Report SQL | `SSJR.BAS_RELATORIOPARAMETRO.SQL` | Raw SQL | Not translatable; reports are rebuilt (Telerik Reporting) |
| Custom fields | `SSJR.CAD_CAMPOCUSTOMIZADO` | Type plus options | Custom Fields |

## Billing, tax and due-date logic hard-coded in SISJURI v11

This is input for the Domain Expert's Rule Catalogue (ADR-0014). Nothing here is decided by engineering. Paths are under `sisjuriv11/BCSFaturamento/Scripts/Atualizacao/` unless stated.

- **Taxes and rounding:**
  - `SSJR.fat_fn_CalculaImpostos_abnt` (`02 - Objetos…sql:3062`): ABNT NBR 5891 rounding.
  - `FAT_FATURAMENTO.pdImpostos` (`02…:13863`): zeros PIS/CSLL under R$10 at lines 13998–14009.
  - `pdCalculaIRRF` (`02…:15257`).
  - `pdCalculaIBSCBS` (`02…:15348`) and `fn_destacar_tributo` (`02…:15398`): the tax reform.
  - `FAT_FN_VALORGROSS_UP` (`00 - Atualizacao.sql:9532`).
  - `FAT_FN_VALORDESP_TRIB`, `FAT_FN_VALORD_TRIB_REEM`.
  - `sisjuriv11/BCSFinanceiro/Script/Atualização/02 - Objetos…sql:611` (`PD_IMPOSTOS_PARCELAS`).
- **Amounts, discounts and splits:**
  - `pdCalculaValor` (`02…:12470`) and `pdCalculaValorDesconto` (`02…:13107`).
  - `pd_percentual_rateio_fat` (`02…:14376`).
  - `pd_multipayer` and `pd_multipayer_FaturaAtiva` (`02…:14640`, `15023`).
  - `fnCalculaTabelaHora` (`02…:14067`) and `fat_correcaocasomisto` (`00…:11066`).
- **Currency, due dates and numbering:**
  - `fat_fn_indice_fatura` and `fat_fn_indice_fatura_conv` (`02…:2295`).
  - `fat_fn_datavenc` (`00…:9861`).
  - `fat_fn_numeracaofatura` (`00…:10539`).
- **Delphi:**
  - `Repositorio/Compartilhado/Forms/ValorAgregadoCalculoF.pas`: PCC 4.65% is hard-coded near line 475. Line 471 compares the PIS rate with `'0,65'` as text, so the result depends on the locale.
  - `BCSCadastro/Units/uFuncoesRegrasFaturamento.pas`.
  - `BCSFinanceiro/Units/uFuncoesFinanceiro.pas` and `uNFAjuste.pas`.
