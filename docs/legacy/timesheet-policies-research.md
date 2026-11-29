# LD12 timesheet policies: profiles, cut-off, review, Work Groups, daily caps

Research only (code + DDL + `.ia` reverse-engineering docs). No database touched.
Paths are relative to `/mnt/e/Projetos/_trunk/LegalDesk/` unless they start with `sisjuriv11/` (= `/mnt/e/Projetos/sisjuriv11/`).
"Oracle 01/04/02" = `Banco de dados/Oracle/Instalação LegalDesk 0N - ….sql`.

---

## 1. "Perfil do usuário"

### What a profile is and how it is stored
- `SIS_PERFIL` (`Model/Models/Perfil.cs:15`): `NOME`, `CODIGO`, `CONSULTA` (S/N read-only profile, :45-46), `NIVEL` (:49-50), `TIPO` W|O|D|I (Web / Outlook / Dashboard / Integration, :113-115), `ACL_CUSTOM`.
  `Role.IsProfile()` = `Nivel >= 1000` and Tipo W or O (`Framework/Security/Role.cs:13,48-51`).
- User to profile: `SIS_USUARIOPERFIL` (`Model/Models/UsuarioPerfil.cs:13-50`), many per user, with a `PADRAO` (default) flag. The user picks the active one in the session, which becomes the claim `LdClaims.SelectedRoleClaim`. All profile-driven behaviour keys off that claim (`Rule/RuleRegistryPrincipalDecorator.cs:121`, `Model/Services/PreferenciaUtil.cs:130-141`).
- A profile carries: menus (`MenuPerfil`), searches, screen models, **rule switches (`PerfilRule`)**, restrictions (`RestricaoPerfil`, `RestricaoAcao`), **profile-level preferences (`PreferenciaPerfil`)**, report/export models, Matter-type and Matter-configuration links, tabs, filters and so on (`Perfil.cs:70-110`).
- Seeded profiles (Oracle 04:24-92): `GERALW` "Geral", `GERALADV` "Geral - ADV", `GERALD` (Dashboard), `GERALO` (Outlook), all at level 10001; `ADMIN` "Administrator" and `ADM_USUARIOPERFIL`, `ADM_MENUPERFIL`, `ADM_USUARIO`, `ADM_PERFIL`, `ADM_CAMPOSSENSIVEIS`, all at level 501; practice-area profiles `CIVEL`, `TRABALHISTA`, `TRIBUTARIO`, `CRIMINAL`, `CONSULTIVO`, `CONTRATOS`, `ConsultivoDJ` (CONSULTA='S').
  **No "Advogado", "Estagiário", "Secretária" or "Faturista" profile exists in code or seed data.** Customers create those themselves.

### Which timesheet rules check the profile: none, in code
- No timesheet rule or controller checks the profile or role. A grep for `SelectedRoleClaim|IsInRole|"ADMIN"` over `Rule/Faturamento/*.cs`, `Rule/Helpers/*.cs`, `WebAPI/Controllers/OData/Timesheet*.cs` and `RevisaoTimesheet*.cs` returns nothing.
- The exemption of "power users" is **configuration, not code**. There are two mechanisms:

**(a) Rules switched per profile: `SIS_PERFIL_RULE` (entity `PerfilRule`)**
- DDL: Oracle 01:1407-1423 (`ID_PERFIL`, `ID_RULE` = RuleName, `RULE_ACTION`, `ATIVO` default 'S', `RODAR` default 'N', optional `ID_MODELOTELA`). Model: `Model/Models/PerfilRule.cs:14-74`.
- At runtime `RuleRegistryPrincipalDecorator.RuleExceptions` loads the active rows for the selected profile (`Rule/RuleRegistryPrincipalDecorator.cs:118-141`) and builds `{rule → {action → run?}}`. A row tied to a screen model wins over the general row, and two general rows for the same rule and action raise an error (:76-110).
- `RuleEngine.FilterAndOrder` → `WhereRoles(...)` (`Framework/Rule/RuleEngine.cs:210-216`) → `RulesUtils.AcceptException` (`Framework/Rule/RulesUtils.cs:231-283`): actions I/C (insert), U, D, X and `*`. `RODAR='N'` skips the rule for that profile. `RODAR='S'` forces it to run, even a rule shipped `IsDisabled` (:277-281). `IsMandatory` rules ignore the table (:237).
- `.ia/rules.md:29-62` documents this as the official switch ("Cadastro Básico → Perfil Rule"). The screen also exists in the manual (`.ia/manual-advogado/index.html:121`, and "pode ser desligada por perfil" at :310-350).
- So "admin or billing clerk is exempt from closed-Matter, future-date and cut-off checks" = rows such as (`FATURISTA`, `CasoEncerrado`, I/U/D, RODAR=N), (`…`, `TimesheetFuturo`, …), (`…`, `TimesheetPeriodoCorteMensal`, …). The rule names are listed below.

**(b) Cut-off preferences overridden per profile, user or screen**
- Preference precedence: Individual (user) → Screen+Profile → Profile → Screen → General (`Model/Services/PreferenciaUtil.cs:116-155`). Each level is honoured only if the preference's `EXCECAO_INDIVIDUAL`, `EXCECAO_TELA` or `EXCECAO_PERFIL` flag is 'S'.
- `PERIODO_CORTE_DATA`, `PERIODO_CORTE_MENSAL`, `PERIODO_CORTE_N_DIAS`, `PERIODO_CORTE_SEMANAL` and `PERIODO_CORTE_TOLERANCIA` are seeded with all three flags = 'S' (Oracle 04:5932-5962). `QTD_DIAS_ENCERRAMENTO_CASO` has `excecao_perfil='S'` (Oracle 04:5926-5930). So a "Faturista" profile can have `PERIODO_CORTE_MENSAL='N'` or a large Matter-closed tolerance.
- `PeriodoCorteHelper` reads these through `PrefRep.Get(..., viewModel: ViewModel)` (`Rule/Helpers/PeriodoCorteHelper.cs:203-233, 250-295`).

**Conclusion on the product owner's claim:** confirmed in effect, but not by a built-in role. LD12 ships every rule ON for everyone. A customer exempts admin or billing profiles by adding `SIS_PERFIL_RULE` rows (RODAR=N) and/or profile-level cut-off preferences. Out of the box nothing distinguishes a lawyer from a billing clerk.

Timesheet rules that can be switched per profile (RuleName, trigger), all `[BusinessRule]` with no `IsMandatory` and no `IsDisabled`:

| Check | RuleName | File:line |
|---|---|---|
| Closed Matter (+`QTD_DIAS_ENCERRAMENTO_CASO` days of tolerance) | `CasoEncerrado` I/U/D | `Rule/Faturamento/CasoEncerrado.cs:12-21,109` |
| Matter blocked for time (`BloqueiaTimesheet`) | `CasoBloqueado` I/U/D | `CasoBloqueado.cs:11-14,33` |
| Future date (except the `CLIENTE_TEMPOCOMP` client) | `TimesheetFuturo` I/U | `TimesheetFuturo.cs:14-20,62-73` |
| Cut-off: monthly / day-of-month / N business days / weekly | `TimesheetPeriodoCorteMensal`, `…Data`, `…NDias`, `…Semanal` I/U/D | see §2 |
| Over 24 h a day | `Timesheet24Horas` | `Timesheet24Horas.cs:12-13` |
| Category daily cap | `TimesheetEstagiario` | see §5 |
| Entry already reviewed | `LancamentoRevisado` U/D | see §3 |
| Entry billed or written off | `LancamentoSituacao` U/D | see §3 |
| Entry for another Professional | `TimesheetManagedProfessional` Any | see §4 |
| Inactive Professional | `LancamentoProfissionalInativo` | `LancamentoProfissionalInativo.cs:10-12` |

Endpoints also suppress rules with `Filter_Rule_<Name>`. For example, the review actions approve, reject, write-off, "mark as" and transfer turn off `LancamentoProfissionalInativo`, `TimesheetAtividadeInativa`, `Timesheet24Horas` and `TimesheetEstagiario` (`WebAPI/Controllers/OData/RevisaoTimesheetViewsController.cs:332,415-423,518-526,655,746`). They do **not** turn off cut-off or closed-Matter checks.

---

## 2. Timesheet cut-off

Four independent rules, each enabled by its own preference and each applied to the **office (`Escritorio`) of the Professional** worked (`TimesheetPeriodoCorteData.cs:65-67`):

| Mode | Preference (seed value) | Meaning | Rule |
|---|---|---|---|
| Monthly | `PERIODO_CORTE_MENSAL` = **'S'** (Oracle 04:5941) | The month before last is always closed. Last month stays open until the end of month + `PERIODO_CORTE_TOLERANCIA` business days, at hh:mm. | `TimesheetPeriodoCorteMensal.cs:84-124`; helper `GetDateTimeCorteMensal` `PeriodoCorteHelper.cs:97-117` |
| Day of month | `PERIODO_CORTE_DATA` = '' (1..31/N) (04:5935) | The period closes on day D of each month, with tolerance. | `TimesheetPeriodoCorteData.cs:240-298`; helper :119-157 |
| Rolling N business days | `PERIODO_CORTE_N_DIAS` = '' (04:5947) | No entry dated on or before today minus N business days (office holidays). Optional `PERIODO_CORTE_N_DIAS_BLOQUEIO_POR_LACUNAS` blocks everything while any business day in the month is below `HorasDia`. | `TimesheetPeriodoCorteNDias.cs:251-294, 333-…`; helper :159-171 |
| Weekly | `PERIODO_CORTE_SEMANAL` = **'SEG'** (DOM..SAB/N) (04:5953) | Closes each week on that weekday, with tolerance `PERIODO_CORTE_TOLERANCIA_SEMANAL` ('0/12:00', 04:6033). | `TimesheetPeriodoCorteSemanal.cs:246-…`; helper :173-216 |

- Tolerance format `dias/hh:mm`, business days counted with the office's holidays (`PeriodoCorteHelper.cs:87-95, 218-233`). Seed `PERIODO_CORTE_TOLERANCIA`='0/12:00' (04:5959).
- **A 15-day (fortnightly) period: not found.** The only modes are monthly, day-of-month, rolling N business days and weekly.
- Update and Delete also test the **stored** date, so an entry cannot be moved out of a closed period (e.g. `TimesheetPeriodoCorteMensal.cs:90-92,104-106`).
- Seed defaults turn on both monthly and weekly (Monday) cut-off (04:5941, 04:5953). No later update script changes them (not found in `Atualização LegalDesk 04`).

Who may still record in a closed period:
1. **Profiles where the rule is off** (`SIS_PERFIL_RULE` RODAR=N), or **profile, user or screen preference overrides** (§1).
2. **Cut-off exceptions** `FAT_EXCECAO_CORTE_TIMESHEET` (`Model/Models/ExcecaoCorteTimesheet.cs:16-91`: optional Professional, Client, Matter, DataInicial/DataFinal, DataLimite, Ativo). They apply **only on Update** and only when `Data` is not among the changed fields, i.e. reclassification (Matter or activity) of a closed-period entry (`PeriodoCorteHelper.cs:376-457`; `camposNaoPermitidosReclassificar = {"Data"}` :377). The Professional matched is the **logged-in user's** Professional (:383-385, :447).
3. **Monitor unlock** `SIS_TSMONITOR_DESBLOQUEIO` (`Model/Models/TsMonitorDesbloqueio.cs:14-55`). If `CORTE_PERMITE_EXCECAO_POR_DATA`='S' (seed 'N', 04:5965), an unlock row for the Professional's user dated within the entry's month opens that whole month (`TimesheetPeriodoCorteData.cs:327-342`, same in the other three rules). It is maintained with plain CRUD (`WebAPI/Controllers/OData/TSMonitorDesbloqueioViewsController.cs:8`); access is governed by menu and profile.
4. **Rejection grace** `CORTE_FLUXO_REVISAO` (N business days, 04:6014). On `TimesheetView`, an entry with `FluxoAprovacao='R'` and `DataReprovacao` set may be edited until DataReprovacao + N business days (0 = same day). On the `RevisaoTimesheet*` screens the reviewer gets the same window after `DataReenvioRevisao` (FluxoAprovacao='P') (`TimesheetPeriodoCorteData.cs:73-87, 97-238`; same in NDias :85-99, Semanal :80-93). **The monthly rule has no such grace** (`.ia/rules.md` TimesheetPeriodoCorteMensal; the code has no `ValidaFluxoRevisao`).

---

## 3. Editing after review

Timesheet flags (`Model/Models/Timesheet.cs`):
- `SITUACAO` P|F|W: pending / billed / written off (:137-140).
- `REVISAO_FATURAMENTO` → `Revisado` S/N (:298-303). Set by the fixed-fee review screen (`RevisaoTimesheetFixoViewsController.cs:1343`).
- `FLUXO_APROVACAO` A|R|P: approved / rejected / pending (:240-243), plus `MOTIVO_REPROVACAO`, `ID_PROFISSIONAL_REPROVACAO`, `DATA_REPROVACAO` (:248-264) and `DATA_REENVIO_REVISAO` (:276).
- `HORA_TRABALHADA` (timekeeper), `HORA_REVISADA` (reviewer), `HORA_PRODUTIVA` (billable), `ID_PROFISSIONAL_REV` (Professional billed as) (:82-117). `USUARIO_ALTERACAO_HORA_PROD` records who changed productive time (:234).
- Justification: `JUSTIFICATIVA_PROFISSIONAL`, `POSSUI_JUSTIFICATIVA`, `SITUACAO_JUSTIFICATIVA` (:333-350).
- No "alterado" or "bloqueado" flag exists on the entry. Blocking is per Matter (`BloqueiaTimesheet`).

Rules:
- **`LancamentoRevisado`** (U/D): if the stored `Revisado='S'` **or** stored `FluxoAprovacao='A'`, the entry is frozen for everyone (`LancamentoRevisado.cs:59-64,113-116`). One exception: on review screens, when **every** changed field is in `{FluxoAprovacao, Revisado, MotivoReprovacao, ProfissionalReprovacaoId, DataReprovacao, SituacaoJustificativa, JustificativaProfissional, PossuiJustificativa}` (:21, 69-87), so a reviewer can undo or redo the review. On the fixed-fee review screen only `Revisado` counts (:57-60).
- **`LancamentoSituacao`** (U/D): only `Situacao='P'` is editable. On review screens, F/W entries may still change `{Descricao, HoraProdutiva, FluxoAprovacao, Revisado}` (`LancamentoSituacao.cs:24, 53-78, 91-102`).
- **`TimesheetFinalizado`**: an entry bound to a fixed-fee review (`RevisaoFixoId`) is frozen unless that review is cancelled; on the fixed-fee screen only `{Descricao, HoraProdutiva, Situacao}` may change (`TimesheetFinalizado.cs:17, 26-53`).
- **`TimesheetHoraProdutivaTolerancia`**: productive time on review or pre-bill screens may change only for entries newer than `TOLERANCIA_TEMPO_PRODUTIVO` months (`.ia/rules.md:3001-3013`).
- **`TimesheetHoraRevisada`**: on an Update from `TimesheetView`, the timekeeper's new `HoraTrabalhada` propagates to `HoraRevisada`/`HoraProdutiva` **only while those still equal the stored worked time**. Once a reviewer has changed them, they are decoupled and the timekeeper can no longer move them (`.ia/rules.md:3015-3025`).

Timeline for the timekeeper:
- Pending, not reviewed: editable, subject to cut-off.
- Approved (A) or Revisado=S: **not editable** (by anyone, outside the review-field escape).
- Rejected (R): editable within the `CORTE_FLUXO_REVISAO` window (§2.4). Saving without a justification flips it back to `FluxoAprovacao='P'` with `DataReenvioRevisao = today 23:59:59` (`WebAPI/Controllers/OData/TimesheetViewsController.cs:239-260`).
- Billed or W-O: not editable.

Reviewer actions: `MarcarComoAprovado` (:398-427) and `MarcarComoReprovado` (:493-534, which inserts `TimesheetFluxoAprovacao` reasons and sends the notification "timesheet-reprovado" to the timekeeper, :570-600) in `RevisaoTimesheetViewsController.cs`. The same actions exist in `RevisaoTimesheetPorCasoViewsController.cs:537`.

---

## 4. Work Groups ("Grupo de Trabalho")

Data model:
- `CAD_GRUPOTS` (`Model/Models/GrupoTrabalho.cs:14-201`; DDL Oracle 01:5625-5690, with column comments).
- `CAD_GRUPOTSPROFISSIONAL` (`GrupoTrabalhoProfissional.cs:13-66`): `ID_GRUPOTS`, `ID_PROFISSIONAL`, `TIPO` **R = Responsável (leader)** or **I = Integrante (member)** (:61-66). A Professional can be in many groups.
- Leader flags, about the timesheets of **other leaders (peers)** of the same group: `RESP_INCLUI`, `RESP_ALTERA`, `RESP_EXCLUI`, `RESP_VISUAL` (see peers) (01:5660-5664).
- Leader flags, about **members**: `GRUPO_INCLUI`, `GRUPO_ALTERA`, `GRUPO_EXCLUI` (01:5666-5670).
- Group "type" flags (defaults): `GRUPO_TIMESHEET` S, `GRUPO_DESPESA` S, `GRUPO_AGENDA` S, `GRUPO_OPORTUNIDADES` S, `ASSUNTO_JURIDICO` S, `GRUPO_AGEND_FERIAS` N (leaders approve vacation), `RH` N, `CONTROLE_PRAZO` N (owns judicial-deadline appointments), `EQUIPE_JURIDICA` N (team for IE indicators) (01:5641-5690).
- Members never get rights over the leader or other members. Only leaders (R) act on others.

What the groups drive:
- **Recording, changing or deleting time and expenses for others.** `TimesheetManagedProfessional` (Any action, on Timesheet and SolicitacaoDespesa) rejects entries whose Professional ≠ the user's Professional unless `TimesheetManagingHelper.CanManageProfessional` allows it (`Rule/Faturamento/TimesheetManagedProfessional.cs:12-14, 26-62`).
  - Helper (`Rule/Helpers/TimesheetManagingHelper.cs:30-86`): peers come from groups where the user is R, `RESP_VISUAL='S'`, `GRUPO_TIMESHEET` (or `GRUPO_DESPESA`)='S', and `RESP_INCLUI`/`ALTERA`/`EXCLUI` matches the action (:35-62). Members come from groups where the user is R and `GRUPO_INCLUI`/`ALTERA`/`EXCLUI` matches (:66-82).
  - **Quirk:** the members branch does not check `GRUPO_TIMESHEET`/`GRUPO_DESPESA`.
  - This is how a secretary records for a partner: the secretary is R and the partner is I (or a peer R).
- **Professional picker on the timesheet and expense screens:** `ManageableProfissionalViewsController.cs:30-57` (groupType timesheet/despesa: own + members + peers if RESP_VISUAL). Oracle views `FAT_VW_TIMESHEET_PROF_GERENC` and `CAD_VW_PROF_GERENCIADOS_FERIAS` encode the same logic (Oracle 02:1057-1098, 1196-1238).
- **Team timesheet review (leader):** `TimesheetRevisaoViewsController.cs:83-115` filters entries to own + members + visible peers of `GRUPO_TIMESHEET` groups. `RevisaoTimesheetViewsController.cs:153-175` does the same when not "por caso".
- **Expense approval:** `AprovacaoDespesaViewsController.cs:50-66` (`GRUPO_DESPESA`).
- **Agenda:** `ManageableAgendaProfissionalViewsController.cs:25-50` (`GRUPO_AGENDA`) chooses whose agenda a user may see or manage.
- **Judicial deadlines:** `CompromissoControlePrazo` (shipped `IsDisabled`, opt-in per profile). Leaders of a `CONTROLE_PRAZO='S'` group bypass the freeze on deadline-category appointments; everyone else cannot delete them or change their type, date or status (`Rule/Juridico/CompromissoControlePrazo.cs:84-108`; `.ia/rules.md:1379-1392`).
- **Restricted Dossiers (Processos):** `JUR_RESTRICAO_ASSUNTO` (`Model/Models/RestricaoAssunto.cs:13-65`: Work Group × Office × optional Practice Area). In a restricted office/area, only Professionals in the listed groups (any TIPO) may insert, update or delete the Processo and its children (`Rule/Juridico/AssuntoRestricao.cs:16-22,194`; `.ia/rules.md:1288-1299`).
- **Notifications and working area:** `NotificacaoGridViewsController.cs:80-100` and `WorkingAreaController.cs:505-520, 843` widen to managed Professionals (GRUPO_TIMESHEET).
- **Vacation and HR:** `AgendamentoDeFeriasViewsController.cs:57,126,167,202` (`RH`, `GRUPO_AGEND_FERIAS`).
- **IE indicators:** `WebAPI/Utils/IE01ProcessosEquipeQuery.cs:33,119,135`, `IE02AtividadesQuery.cs:98` (`EQUIPE_JURIDICA`); `Rule/CadastroBasico/GrupoTrabalhoEquipeJuridicaDuplicidade.cs:33`.
- **Other references** (not traced): `Oportunidade`, `RegraDistribuicao`, `RegraSolicitacao` and `TemplateWorkflow` each carry `GrupoTrabalhoId`. `GRUPO_OPORTUNIDADES` and `ASSUNTO_JURIDICO` have **no reader in C#** besides the edit screen (`Web/Areas/CadastroBasico/Views/GrupoTrabalho/_GrupoTrabalhoModal.cshtml:48,69`). Not found in the Oracle objects either.

SISJURI origin: groups were a hierarchy (`rcr.gruposts.gtsncodigopai`) with `gtscvishoriz` (horizontal visibility) and `gtscperm` a|i|e (cumulative change < include < delete). The LD12 load maps level-1 to R and the rest to I, and adds "Exceção" groups from `TS_GTSEXCEPTS` (Oracle 05:5690-5760). SISJURI's own use: `sisjuriv11/Repositorio/Compartilhado/DMs/LancDespesaDM.pas:225-275`.

Not the same thing: `GrupoJuridico` (`TimesheetGrupoJuridico` rule, `ID_GRUPOJURIDICO` on the entry) is a billing/practice group, not a Work Group.

---

## 5. Category daily cap

- Column: `CAD_CATEGORIA.LIMITE_HORAS NUMBER` (Oracle 01:4826-4839); model `Categoria.LimiteHoras` decimal, nullable (`Model/Models/Categoria.cs:81-83`). Shown on the Category form (`ViewModel/Cadastro/BackOffice/Basico/DefaultBackOfficeCategoriaView.cs:144-146`).
- Enforced only by rule **`TimesheetEstagiario`** (Timesheet I/U) (`Rule/Faturamento/TimesheetEstagiario.cs:12-85`):
  - It reads the Professional's **current** `CategoriaId`, not the category for the entry's date (:50-57).
  - It sums `HoraTrabalhada` (minutes) of this entry plus every other entry of the same Professional with exactly the same `Data` (:62-70).
  - It errors if the sum is greater than `LimiteHoras × 60` (:72-80), with message `LimiteHorasTrabalhadas`.
  - A null limit means no check. Despite the name, the rule applies to any category.
- Only worked time is checked. Revised and productive time are not.
- Switched off by the review endpoints (`Filter_Rule_TimesheetEstagiario`, `RevisaoTimesheetViewsController.cs:332,422,525,655,746`) and can be turned off per profile (§1).
- The 6 h trainee value: **not found in code or seed data**. It is customer data in `LIMITE_HORAS`.
- No client-side enforcement found (grep of `Web/Areas`, `ViewModel`, `WebAPI`, `Service` for `LimiteHoras` finds only the Category form).
- Related: `Timesheet24Horas` caps at 1440 minutes a day (`Timesheet24Horas.cs:12-13`; `.ia/rules.md:2845`).
- Equality quirk: `t.Data == timesheet.Data` compares the whole `DateTimeOffset` (`.ia/rules.md:2937-2948`).
