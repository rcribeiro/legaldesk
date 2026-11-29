# LegalDesk 12 home dashboard (LDDashBoard and the Área de Trabalho): research

Input for ADR-0040 and `docs/specs/home-dashboard.md`. Read from code, scripts and the `.ia` manuals only; nothing was run against a database, and no customer data was read. Researched 2026-11-29.

**Citation keys:**
- `LDD` = `/mnt/e/Projetos/_trunk/LDDashBoard/trunk` (the dashboard application, .NET 8 + React 16 + Kendo UI)
- `LD` = `/mnt/e/Projetos/_trunk/LegalDesk` (LegalDesk 12)
- `DDL` = `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`
- `SEED` = `LD/Banco de dados/Oracle/Instalação LegalDesk 04 - Dados Oficiais.sql`
- `GER` = `LD/.ia/manual-gerencial/index.html`, chapter "Dashboard"
- `ACH` = `LD/.ia/gerencial-achados.md`
- `WA` = `LD/WebAPI/Controllers/WorkingAreaController.cs`

## 1. Summary

- **Two different things are called "Dashboard" in LegalDesk 12.**
  - The **Área de Trabalho** is a panel of widgets on the Página Inicial. Each User chooses and orders their widgets. It is served by LDDashBoard, a separate application embedded in an `<iframe>` under `/dash/` (`ACH:19`; `LDD/README.md`, "Deploy").
  - **Gerencial › Dashboard** is an Oracle APEX application (`LD/Analise Gerencial/Oracle/DashBoard/f111.sql`). It shows margins, results and targets that the PL/SQL managerial processing pre-computes (`GER`, "Nota de fronteira"; `ACH:11`).
  - This research and the new home dashboard cover the first. The second is managerial reporting, a separate later capability.
- **A widget is about 12 rows in 16 `DSH_*` tables plus a React file with the same name.**
  - The rows hold the SQL text (or an HTTP call), its parameters, filter controls, the expected column names and the links (§3).
  - Adding a widget needs a database script, a frontend rebuild and a deployment (`LDD/.claude/skills/create-widget/SKILL.md:9-14, 76-84`). Tenant administrators cannot create widgets: they only offer existing ones to profiles (§5).
- **55 widgets are seeded** (§2). Most are lists of things to act on, such as appointments, approvals, reviews and late timesheets. Some are counters. Only a few are charts: the Kendo gauges for hours against target, the aging pie, and the 2025 `ic-*`/`ie-*` series.
- **Permissions are coarse, and in places the server does not enforce them** (§6). The legacy model fails exactly where the new design must be strict:
  - widget data is fetched by widget id with no check that the User may see that widget;
  - client-sent parameters override server context such as `prof_id`;
  - many widgets show the whole firm's data to anyone they are offered to.
- **Performance is handled in the browser.** Widgets load lazily as they scroll into view, a widget can refresh only some of its data sources, and stale responses are dropped (§7). The server caches nothing (`NoStore` on every endpoint), and data sources run one after the other.

## 2. Widgets shipped

From the `-- Begin`/`-- End` blocks of `SEED` (lines given). "Who sees it" is the profile assignment in §5. Data: `SQL` means a stored SELECT run by LDDashBoard; `WEB` means a POST to LegalDesk 12's `WorkingAreaController`. "Mine" means the data is filtered by the signed-in User's Professional (`prof_id`).

### Front-office: agenda, legal work and contracts

| Widget (`dsh_layout.nome`) | Title (pt-BR) | Shows | Data | Scope | SEED |
|---|---|---|---|---|---|
| `next-follow-up`, `late-follow-up`, `today-follow-up` | Próximos compromissos / Compromissos atrasados / Compromissos do dia | Appointment lists, with links to the appointment and the agenda | WEB | Mine | 20740-21392 |
| `administrative-commitment`, `judicial-commitment` | Compromissos Administrativos / Jurídicos | Appointment counts by category | SQL | Firm | 27445-28493 |
| `Assuntos sem andamento` | Assuntos sem andamento | Dossiers without recent progress | SQL | Mine, by profile | 24506-24864 |
| `contrato-vigencia`, `contrato-status`, `contrato-atualizacao` | Vigência / Situação / Atualização de contratos | Contracts close to expiry, by status, and due for update | SQL | **Firm** (GER: "mostra a carteira do escritório") | 28498-29240 |
| `solic-prazo`, `solic-status`, `solic-proximo` | Prazo / Situação / Próximas solicitações | Legal requests by deadline and status | SQL | Firm | 29261-29882 |
| `jo-*` (5 lists + 4 "Gráfico" variants) | Processos sem andamentos, novos distribuídos, com fatos relevantes, estratégicos… | Lawsuit lists and charts | WEB | Firm | 29898-30925 |
| `ic-01` to `ic-05` | Volume total de processos ativos; Valor envolvido por prognóstico; Inclusões no mês; Novos vs. encerrados; Economia gerada | Client-portfolio indicators (2025 series) | SQL | Firm | 30938-34871 |
| `ie-01` to `ie-05` | Quantidade de processos da equipe; Volume de atividades; Horas lançadas / entregas; Total de pontos baixados; Média por profissional | Team indicators | SQL | Firm | 34882-39378 |
| `revisao-compromisso-pendente`, `controladoria-compromissos-revisao` | Compromissos pendentes de revisão | Appointment review queues | SQL | Mine / controllership | 39382-40297 |

### Time and billing

| Widget | Title | Shows | Data | Scope | SEED |
|---|---|---|---|---|---|
| `hour-goal` | Horas x Meta do Profissional | Gauge of recorded hours against the target, with a period selector | WEB `WorkingArea/HourGoal` | Mine | 24093-24240 |
| `group-hour-goal` | Horas x Meta do Grupo | The same per Work Group, over two columns | WEB | Groups I lead | 24242-24504, 27024-27025 |
| `late-timesheet` | Timesheets atrasados | Working days with less time than expected | WEB `WorkingArea/LateTimesheets` | Mine | 23309-23458 |
| `manage-late-timesheet` | Timesheets atrasados da equipe | The same for the team | WEB | Team | 23460-23609 |
| `revisao-timesheet-pendente` | Revisão de timesheets pendentes | Time entries waiting for my review | WEB | Mine | 21394-21679 |
| `timesheets-reprovados` | Timesheets Reprovados | My rejected time entries | SQL | Mine | 25203-25498 |
| `revisao-pre-fatura-pendente` | Revisão de pré faturas pendentes | Pre-bills where I am the reviewer, by deadline | SQL | Mine (`b.id_revisor = {<prof_id>}`) | 21681-21918 |
| `prazo-conclusao-pre-fatura` | Prazo para conclusão da Pré-Fatura | Pre-bills close to their deadline | SQL | Mine | 26778-27016 |
| `Aging` | Aging | Receivables by age band (pie) | SQL | Firm | 23611-23827 |
| `Faturamento Grupo` | Faturamento do grupo | Billing per group, over two columns | SQL | Firm | 23829-24091 |

### Budget control, expenses, HR and other

| Widget | Title | Scope | SEED |
|---|---|---|---|
| `alert` | Alertas (configured alerts) | Mine | 21920-22040 |
| `prestacao-contas`, `payment-request`, `expired-payment-request` | Prestações de Contas; Solicitações de Pagamento; Pagamento fora da política de vencimento | Mine | 22042-22604, 24866-25201 |
| `financial-account-classification`, `pco-expense-approval`, `pco-stock-approval`, `lancamentos-sensibilizados-pendente` | Budget-control approvals and classifications | Approver | 22606-23307, 26601-26776 |
| `despesas-aprovadas`, `despesas-reprovadas`, `despesas-pendentes-aprovacao` | Expenses approved, rejected and awaiting approval | Mine | 25500-25970, 27172-27408 |
| `profissionais-proximos-ferias`, `solic-pendentes-ferias`, `prof-periodovencimento-ferias` | Vacations | Manager | 25971-26599 |

**React components with no seed in the product script:**
- `billable-hour-goal`: a billable-hours gauge against a Category target. It shows "Não há meta cadastrada para a categoria desse profissional" when the target is missing (`LDD/LDDashBoard/ClientApp/js/component/widget/billable-hour-goal.jsx:236-239`).
- `hour-goal-custom`, `checklist`, `sync-*`, `group-billing` (the last two only get a two-column update, `SEED:27024-27025`).

These are installed per customer from `Cfg/widgets/*.sql` (`LDD/.claude/skills/create-widget/SKILL.md:51`). In practice, then, there was **per-customer widget code**, which ADR-0009 forbids.

### How the time widgets compute (rules to keep)

- **Hours against target** (`WA:637-685`):
  - Target = the Professional's `HorasDia` × the working days in the chosen period. Working days exclude weekends and the holidays of the Professional's office (`DiaUtilHelper`).
  - The period starts no earlier than the Professional's entry date and covers at most one year.
  - Worked hours = the sum of every entry's minutes in the period, **billable or not** (`WA:666-668`).
  - The period choices are week, month and year to date (`dsh_controle` `data-options`, `LDD/.claude/skills/create-widget/reference/resource-config.md:56-64`).
- **Late timesheets** (`WA:384-460`): each working day from the **first of yesterday's month** (or the Professional's entry date, if later) **up to yesterday**, where the recorded minutes are below `HorasDia × 60`. A day with nothing recorded counts as the full `HorasDia` late. Re-checked 2026-11-29:
  - `PeriodoCorteHelper.GetDate` (`LD/Rule/Helpers/PeriodoCorteHelper.cs:330-375`) returns `[first open day, today 23:59:59]`. The first open day is the earliest day after the enabled cut-offs (`:341-362`), moved to a business day (`:365-366`).
  - The widget uses **only the end**: `endDate = today − 1 day` (yesterday 23:59:59, `WA:416-417`) and `startDate = day 1 of endDate's month` (`WA:418-419`). It never uses the cut-off start, `datePeriods[0]`.
  - So **future days and today are never listed**. On the 1st of a month, the window is the whole previous month.
  - The cut-off settings don't move the window at all. Days already closed by the cut-off still show as late, though the Professional can no longer fix them.
  - `ManageLateTimesheets` (team) does the same per Professional (`WA:542-553`).
  - **Suspect:** paging (`Skip`/`Take`, default 8) is applied to the list of *worked* days *before* the loop over all days (`WA:436-439`). Every worked day outside the first page is then reported as fully late.
- **The Category's billable target** (`billable-hour-goal`) reads a per-Category target that the professionals research found has no reader in the product (`docs/legacy/professionals-time-mapping.md:8`, `META_HORAS`/`META_PADRAO`).

## 3. How a widget is defined (the `DSH_*` model)

Tables, from `DDL`. Every table also has `id_licenca` and audit columns.

```
dsh_layout (31952)          nome = React file name; colunas 1-3 (31955); linhas (31956)
  dsh_fonte (31977)         groups the data sources; inicializacao_automatica S/N (31981)
    dsh_recurso (31997)     tipo SQL|WEB, configuracao CLOB JSON (31999)
      dsh_parametro (32244) parametro, tipo ctx|data|string|decimal, valor, valor_padrao, inicial, id_controle
    dsh_fonte_item (32020)  names a resource for the frontend: 'Dados', 'Total'
      dsh_item_atributo (32057)  one row per expected result column
    dsh_controle (32222)    UI filter control, e.g. data-options (week/month/year to date)
  dsh_fonte_layout (32087)  binds source + layout; descricao VARCHAR2(50) = the title, pt-BR only (32092)
    dsh_componente (32124)  the widget instance; its id is the uuid in URLs and the API
    dsh_acao (32321)        links: 'contextual' (one item) and 'todos' (the filtered list)
dsh_componente_perfil (32395)   widget offered to a profile
dsh_componente_usuario (32353)  a User's selection per profile, with ordem; UK (componente, usuario, perfil, licenca, ordem) (32386)
dsh_pagina, dsh_painel, dsh_pagina_painel, dsh_painel_componente (31906-32186)  pages and panels, unused by the product
```

**How a data source runs** (`LDD/LDDashBoard/Repository/WidgetRepository.cs`):
- **SQL:** the `dql` text from `dsh_recurso.configuracao`.
  - `{<name>}` placeholders become bind parameters (`:337-347`).
  - `{{<sysdate>}}`, `{{<trunc_date:campo>}}` and similar map to Oracle or SQL Server syntax (`:349-376`).
  - `ldesk.` is replaced by the configured schema (`:378`).
  - Paging comes from `skip`/`take` (`:388`).
  - The SELECT's column aliases must match `dsh_item_atributo`, or the widget fails with "missing columns" (`:657-658`).
- **WEB:** a POST to LegalDesk 12's API or OData endpoints, carrying the User's cookie and profile (`:550-571`, `:622-637`). Only POST with JSON works (`LDD/.claude/skills/create-widget/reference/resource-config.md:43`).
- **Context parameters** (`tipo = 'ctx'`): `nome_user`, `user_id`, `prof_id`, `sigla`, `perfil_codigo` and `user_ad`, read from the session claims (`:712-731`).
- **Response shape:** `settings = { type, description, autoBind, sources[{name, values[]}], parameters, customParameters, actions }` (`LDD/LDDashBoard/Service/WidgetService.cs:206-239`). The React file `widget/<type>.jsx` is imported dynamically and reads `sources` by name (`LDD/README.md`, "Como os Widgets Funcionam").

**Known defects in the definitions:**
- `solic-proximo` is seeded twice with different SQL (`ACH:60`, D-27).
- The SQL Server seed uses `sys.dual`, so that widget never exists there (`ACH:59`, D-26).
- `dsh_pagina_painel.id_painel` has a foreign key to the wrong table (`DDL:32169`, `ACH:121` D-74).

## 4. How a User adds, arranges and configures widgets

From `GER` ("Tarefas", "Campos e filtros", "Comportamentos condicionais"):
- The Página Inicial shows the panel, with **Mostrar/Esconder**, **Atualizar** and **Configurações** buttons.
- **Configurações da Área de Trabalho** is a two-column dialog: available widgets (A to Z, with an accent-insensitive search) and selected widgets.
  - The User moves widgets across and **reorders them by dragging**.
  - Saving replaces the whole selection and reloads the panel. Saving with nothing selected leaves the panel empty.
- **The selection is per User and profile.** Switching profile switches the panel (`dsh_componente_usuario.id_perfil`).
- **Sizes are fixed per widget type.** `colunas` is 1 to 3 (`DDL:31955`), and every cell is 453 px high (`LDD/LDDashBoard/ClientApp/js/component/panel-manager.jsx:107-112`). Users can't resize.
- **Widget controls:**
  - a period selector on some widgets (`dsh_controle`);
  - **maximize** to full screen;
  - **click an item** to open the record (`dsh_acao` 'contextual');
  - **"ver todos"** opens the list screen with the widget's filter (`dsh_acao` 'todos', placeholders `{uuid}`, `{cfg}`, `{baseDate}`).
- **The panel is hidden on phones** (shown on tablets).
- **When the User changes the colour palette, the panel reloads.** The theme reaches the iframe through Penpal `initTheme` (`panel-manager.jsx:35-63`).
- **No refresh date is shown anywhere** ("nenhuma das cinco telas indica quando o processamento correu pela última vez", `GER`, conceito transversal). The home widgets query live data, so this matters less for them than for the APEX dashboard.

## 5. How widgets reach profiles, and how new widgets are made

- **Offering widgets to a profile:** the **Área de Trabalho** screen (Sistema) creates pairs of (profile, widget) in `DSH_COMPONENTE_PERFIL`. The profile must be of level ≥ 10001 and not of type Dashboard (`LD/tests/LegalDesk/Sistema/AreaDeTrabalho/AreaDeTrabalho.md:9-12`).
- **Rule RN-012** (`Rule/CadastroBasico/PerfilComponenteUsuario.cs:45-57`, via `ACH:87`): when a User gets a profile, they receive every widget of that profile, ordered A to Z, but only if they had none for it yet.
- **Rule RN-001** (`Rule/CadastroBasico/AreaDeTrabalhoComponenteUsuario.cs`) propagates an assignment change to every User of the profile. **Two Suspects:**
  - it deletes the selection rows of *other* profiles of the same Users (`ACH:61`, D-28);
  - it inserts rows with a null `ordem`, so the order is undefined and the unique key never applies (`ACH:87`, D-47).
- **Default assignment at install:** derived from **menu access**. A widget is offered to every web profile that can open the screen the widget links to (for example `RevisaoTimesheetView`, `PreFaturaView`, the "Jurídico" menu group; `SEED:27027-27133`). Selections are then created for every User of those profiles (`SEED:27136-27141`).
  - This is the right instinct: a widget follows the permission to open its screen.
- **New widgets are made by developers, not admins.** A developer writes:
  - a PL/SQL block of inserts into the `dsh_*` tables, with raw SQL in `dsh_recurso.configuracao`;
  - a React file;
  - then rebuilds the frontend and redeploys (`LDD/.claude/skills/create-widget/SKILL.md:9-14, 40-50, 76-84`).

  Templates exist for gauge, pie/donut, column/bar, list, paged list and KPI (`SKILL.md:24-30`). The titles are pt-BR only, in a 50-character column (`DDL:32092`); English is a client-side message lookup (`LDD/LDDashBoard/ClientApp/js/i18n/`).

## 6. Permissions and scoping: what the legacy does and fails to do

| Aspect | Legacy behaviour | Evidence |
|---|---|---|
| Which widgets a User gets | The selection for the User and the active profile | `LDD/LDDashBoard/Utils/Widget/WidgetQueries.cs:81-90` |
| Whose panel is read | The User id comes **from the URL** (`ByUser/{uuid}`), not from the session | `LDD/LDDashBoard/Controllers/Manager/PanelManagerController.cs:26-29`, `Repository/WidgetRepository.cs:278-295` |
| Widget data | `Init/{uuid}` and `Filter/{uuid}` load any widget by id. Nothing checks that it was offered to the User's profile | `WidgetService.cs:206-255`, `WidgetQueries.cs:21-27` |
| Context parameters | Parameters the client sends in the `source` group are merged **after** the stored ones and win (`parametersB`), `ctx` ones like `prof_id` included | `WidgetRepository.cs:248-276, 302-317` |
| Data visibility | Each SQL text applies its own filter, or none. Contracts and legal requests show the whole firm (`GER`, "A widget não é filtrada pelo utilizador"). Profile row restrictions and confidentiality are not applied, because the SQL bypasses the application's query layer | `GER`; the `dql` texts in `SEED` |
| Settings screen | Opens and saves even when `/dash/` is not deployed | `ACH:85` D-45 |

**Lesson for the new design:**
- Identity and scope must come from the server session only.
- Widget data must pass through the same visibility rules as the list screen it summarises.
- The server must check that the widget is available to the User before running it.

## 7. Performance techniques in the legacy

- **Lazy loading.** A widget's data is requested only when its cell nears the viewport (`IntersectionObserver`, `rootMargin: 400px`), behind the `LazyLoadWidgets` setting (`LDD/LDDashBoard/ClientApp/js/component/lazy-widget.jsx:9-49`; `panel-manager.jsx:13-26, 110-121`). Off by default.
- **Selective sources.** `Filter` accepts `sources: [...]` to run only some of a widget's queries, such as a combo box's options without recounting the totals (`LDD/LDDashBoard/Utils/Widget/PayloadContracts.cs:11-13`; `WidgetRepository.cs:192-207`; 20 tests in `LDD/LDDashBoard.Tests/README.md:7-9`).
- **Stale responses are dropped.** Each source has a version counter, and older responses are ignored (`LDD/LDDashBoard/ClientApp/js/component/widget-source-client.js:11-22`).
- **`inicializacao_automatica = 'N'`.** The widget does not run its queries at Init and waits for its filter (`DDL:31981`).
- **Paging in SQL** for lists (`BuildPageQuery`), and "never page an aggregate" (`SKILL.md:47`).
- **No server cache:** every endpoint is `NoStore` (`WidgetManagerController.cs:29`). Sources of one widget run **sequentially** (`WidgetRepository.cs:210-249`).
- **Pre-aggregation exists only for the managerial APEX dashboard.** `GERENC_PD_CARGADASHBOARD` materializes `DB_RESULTADO_CLICAS` and `GERENC_POSICAOFINANCEIRA` in PL/SQL, on a schedule that is not in the repository (`ACH:11`; `GER`, "Referência técnica"). It shows no "as of" date, which `GER` names as a reading hazard.

## 8. What the new design keeps, changes and drops

| | Legacy | New (ADR-0040) |
|---|---|---|
| **Keep** | Per User × profile selection, chosen from a per-profile catalogue | Same, with a Profile default the Tenant Admin sets, and a reset to it |
| **Keep** | Offer a widget where the User can open its screen | A widget declares the Permission it needs; it is offered only when the Active Profile holds it |
| **Keep** | Item link and "ver todos" filtered list | Every widget links to its list with the same filter in the URL |
| **Keep** | Week / month / year-to-date period choice | Relative periods computed in the Tenant's time zone |
| **Keep** | Lazy loading, selective refresh, dropping stale responses | Same in the web client |
| **Change** | Raw SQL in the database, developer-only | Code widgets in modules, plus Custom Widgets over published Datasets, no SQL (ADR-0003, ADR-0019, ADR-0023) |
| **Change** | Identity from the URL and client parameters | Identity and scope from the session only; widget availability checked on every request |
| **Change** | No refresh time | Every result carries its "as of" time |
| **Change** | pt-BR titles in a 50-character column | Titles in pt-BR, en and es (`defineMessages`, or the configuration for Custom Widgets) |
| **Change** | Hidden on phones; drag-only reordering | One column on phones; reorder by keyboard and buttons too (WCAG 2.5.7) |
| **Drop** | `dsh_pagina`/`dsh_painel` (unused), per-customer `Cfg/widgets/*.sql`, the iframe and Penpal theme bridge, Kendo UI (commercial) | — |

**Migration:**
- Legacy widget selections are not migrated: the widget ids have no counterpart. Users start from their Profile's default, which a Readiness Scan can derive from `DSH_COMPONENTE_PERFIL` counts.
- The `DSH_*` tables are configuration, not business data, and they are not among the tables the platform takes over (ADR-0030), so they are not archived.

## 9. Open points (Domain Expert; 1 and 3 decided by the owner on 2026-11-29)

1. **Holidays in the Hours Target. Decided (owner, 2026-11-29):** Monday to Friday until the holiday calendar exists, which ADR-0042's cut-off rules also need. LegalDesk 12 excludes the office's holidays (`WA:661, 671-673`, `DiaUtilHelper`). The platform has no office holiday calendar yet; the Court Holiday Calendar in the glossary is for Deadlines.
   - Proposal: until it exists, count Monday to Friday. The widget says "sem feriados" in its help, and this goes on record as a temporary Intentional Divergence.
   - Checked: `WA:637-685`; `docs/specs/professionals.md:134`; `docs/specs/time-entries.md` (no calendar).
2. **Billable only or all time?** The legacy target counts all recorded time (`WA:666-668`). Its separate Category-based billable target has no product seed or reader (§2). Proposal: count all time, as the legacy does, and offer billable-only as a Dataset filter.
3. **The late-timesheet window. Decided (owner, 2026-11-29).**
   - The legacy window is the month of yesterday, up to yesterday, and ignores the cut-off (§2). The earlier reading in this file, "ends at the day before the next cut-off and can include future days", was wrong.
   - The decision is the Professional's open cut-off period (ADR-0042) up to yesterday, never future days. Until cut-offs exist, it is the month of yesterday up to yesterday, as in the legacy. See `docs/specs/home-dashboard.md` §4.
4. **Realization and WIP for partners.**
   - The home widgets of LegalDesk 12 have neither. The managerial APEX application computes margins and results by billing and by receipt from the PL/SQL processing (`f111.sql` pages 9 and 96-99, items `P9_METAMARGEM`, `P96_TOTRESULTFAT`).
   - Which realization (worked to billed, billed to collected, or both), and whether WIP is valued at standard rates, must come from the Billing spec. Not guessed here.
