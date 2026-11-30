# Design System fidelity: juriTIs DS Core and the LegalDesk 12 family

The product owner's feedback (2026-11-29): the app "doesn't look like LegalDesk", the header and menu scrolled away with the content, and the menu could be neither searched nor collapsed. This file records what we compared against, what differed, what changed, and what remains. Update it when a shared component's look changes.

## Sources

- **juriTIs DS Core** (Figma library, read with the Figma MCP on 2026-11-29):
  - template page "Workarea" (frames `faturamento`, `jurídico`, `Model`);
  - "Form, grid and page-detail" (`grid-template`, `page-detail`);
  - pattern "menu" (`menu-global-legaldesk`, its documentation frame and its item states);
  - the variables used by those frames.
- **LegalDesk 12** web client, `/mnt/e/Projetos/_trunk/LegalDesk/Web` (Durandal + Kendo; styles in `Content/less/*.less`):
  - `Views/Shared/_Layout.cshtml` and `_Header.cshtml`;
  - `Views/Home/_MenuSearch.cshtml` and `Scripts/modules/menu.global.js`;
  - `header.less`, `menu.less`, `app.less`, `grid.less`, `formulario.less`, `common.less`, `variables.less`.

LegalDesk 12 and the DS agree on the family look. The DS is the newer of the two and is where they differ, it wins (ADR-0006).

## What the family looks like

| Element | juriTIs DS Core | LegalDesk 12 | We do now |
|---|---|---|---|
| Header | 50 px, `background/brand-base` #274059, white icons. Left to right: apps grid button, "TOTVS LEGALDESK" logo; at the right: timer, Perfil select (brand-tint), accessibility, mail with counter, avatar | Fixed, 36 px, #274057. Apps button toggles the menu; TOTVS + LegalDesk logo. At the right: favourites, timer, Perfil combo (220 px), notifications, LD Assist, accessibility, user menu (`header.less:3068-3100`, `_Header.cshtml:14-320`) | **Fixed 50 px brand header** (`bg-header`). Apps button toggles the menu, "LEGALDESK" wordmark. At the right: "+ Novo", the **Perfil switcher** (Active Profile, ADR-0036), Help, account menu (language, theme, sign out) |
| Menu | `menu-global-legaldesk`: 300 px expanded, **50 px collapsed rail**. Background `background/tertiary` #E3E6E8. Search at the top. 50 px area rows (icon cell 50 px, label, chevron) as an accordion; sub-items indented. Hover and expanded rows use `background/brand-emphasis` with `foreground/emphasis` text. Accessibility: `aria-expanded`, `aria-current=page`, 44 px targets | Off-canvas drawer, 280 px, #E3E6E8. Search box at the top that filters live, ignoring case and accents (`menu.global.js:598-700`). 50 px groups, 40 px items, accordion. No collapsed rail | **Always-visible menu, 280 px, or a 50 px icon rail** (remembered per User, on the server). Accordion areas with remembered open/closed state. **Search at the top**, focused by Ctrl+K or "/", accent-insensitive, Enter opens the first result. Below 768 px it becomes a drawer |
| Content area | White (`background/primary`); home dashboard on `background/secondary` #F9FAFA. Page title is `Heading/h1`: 20 px semibold, letter-spacing 0.2 | Off-white #F8F9FB; title 18 px, brand colour | **Only the content scrolls.** White content, full width (no centred 6xl column), 24 px gutters; every page `h1` is DS `Heading/h1` |
| Typography | Open Sans; `Body/md` 14 px / 1.5; labels `Body/sm sbold` 12 px with letter-spacing | Open Sans 13-14 px, sentence case | Open Sans 14 px body (unchanged); field labels 12 px semibold with letter-spacing (as the DS) |
| Buttons | 34 px, `radius/sm` 4 px. Primary brand-base. Toolbar icon buttons are square 34 px: primary dark, secondary on brand-emphasis | 34 px, radius 4 px, primary #274057, secondary light blue with blue border | Primary unchanged (already DS). **Outline is now the DS "secondary outlined"**: brand border and text instead of a grey border. New **`secondary`** (brand-emphasis fill), **`icon`** (34 px square) and **`header`** variants |
| Grids | Header band `background/tertiary`, 14 px semibold labels, about 40 px rows, white body, status as a brand-emphasis pill, pager at the bottom | Header off-white, 12 px normal; rows 26-28 px; zebra #E3E6E8; selected row brand | **`Table`/`Th`/`Td`**: tertiary header band, 14 px semibold labels, 40 px rows, hover tint, 4 px radius |
| Cards and panels | Square-ish (4 px), 1 px `border/secondary`, header band, no heavy shadow | Kendo panels with 42 px headers | **`Card`**: 4 px radius, no shadow, 16 px padding |
| Menus and lists | Hover `background/brand-emphasis` | Hover #A6BFD7 | Dropdown items highlight in brand-emphasis |
| Help | — | LD Assist panel and per-field "Ajuda" icon; **no product tour** | Guided Tours, help panel and field help (ADR-0013); see "Assisted first use" in `docs/ux/reference-patterns.md` |

## Decisions

- **Menu width 280 px, not the DS's 300 px.** 300 px is drawn on a 1920 px frame. On the 1366-1440 px laptops our users have, 280 px (LegalDesk 12's width) leaves more room for grids.
- **Wordmark "LegalDesk" only, no TOTVS logo.** Legal Desk owns the product (ADR-0021); a reseller's logo is configuration, not code. When the brand team supplies an SVG logo, it replaces the text in `shell/app-shell.tsx`.
- **Language and theme live in the account menu, not loose in the header.** This matches LegalDesk 12's user dropdown and keeps the dark header to icons.
- **Menu search filters the menu; it does not find records.** Finding Clients and Matters by number is the command palette (P3, `reference-patterns.md`).
- **Kept from shadcn:** Radix primitives (menus, dialogs, popovers) and the component APIs, so feature code didn't change. Only classes and tokens moved toward the DS.
- **Dark theme:** the header uses `primary/shade` (#101A23) and the menu the raised neutral, so it keeps the same hierarchy. The DS has no dark mode yet (`tokens.css`).
- **Raw hex values in the dark block of `tokens.css`:**
  - `--header` #101A23 is DS `primary/shade` (no `--ds-*` variable exposes it in dark).
  - `--header-hover` #22364B is the dark brand-emphasis step.
  - `--secondary-hover` #2A4460 is a new step between those two. It is the lightest that keeps `primary/x-contrast` text at 4.5:1.
  - The designer should adopt these three as DS dark-mode variables; until then they are noted here and checked by `check-contrast.mjs`.
- **Sign-in pages (Keycloak) follow the DS too** (ADR-0050): the same 50 px brand header with the wordmark, the `--surface` page with one 4 px-radius card, Open Sans, DS buttons, inputs and links, light and dark from the system. Their tokens are generated from `tokens.css`, so changing a token here changes them.
- **Focus rings:** `--ring` (#171A1C, light theme) is checked against every surface it can sit on. On the brand header the ring is the header's own foreground (white), since #171A1C on #274059 is only 1.6:1.

All new token pairs are checked for WCAG 2.2 AA in both themes by `web/scripts/check-contrast.mjs` (`make lint`): header text, menu text, menu hover and active, surfaces, grid header, links, brand outline.

## What remains

- **Grid features from the DS `grid-template`:** grouping, the column menu, column filters, the "Detalhes" row button and a right-side detail panel. Today we have a simpler table with the "Ações" menu.
- **Page header band:** the DS draws the title row as its own white band with a back chevron and a right-aligned toolbar of 34 px icon buttons. Pages still lay out their own titles and buttons. A shared `PageHeader` in `components/list` is the next step, adopted page by page.
- **Header items without a feature yet:** timer, notifications, accessibility menu, favourites.
- **Read-only detail ("page-detail") layout:** labels above values in two columns, with an edit pencil per section. Today our editors are always forms.
- **Focus style on inputs:** LegalDesk 12 shows a 4 px brand bar at the left. We keep the DS / WCAG focus ring.
- **Sentence-case labels everywhere:** our messages are already written that way; nothing transforms case.
