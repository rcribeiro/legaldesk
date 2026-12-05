# UX prototypes

Clickable HTML mockups the product owner reviewed before the UX v2 Specs were written. Each is one self-contained file (its CSS and JavaScript inline, no network calls) with **fictional data** generated in the page. They are design references, not the product: where a mockup and its Spec differ, the Spec wins.

They were first shared as claude.ai pages on 2026-12-03 and moved here on 2026-12-05 so the team keeps them in one place.

| Prototype | What it shows | Led to |
| --- | --- | --- |
| [Revisão da pré-fatura v2](prebill-review-v2.html) | The Pre-bill review workspace: the Matter navigator, one grid per Matter section with LegalDesk 12 density, inline edits, bulk actions with preview, advanced filters, saved filters, invoice order, the reviewer flow and keyboard shortcuts (`?`). A persona switch (top right) shows the lawyer, the reviewing partner and the Faturista; one section has 31,512 lines to show virtual scrolling | [`docs/specs/prebill-review-ux-v2.md`](../../specs/prebill-review-ux-v2.md) (approved 2026-12-03); also the Revisão por caso screen in [`ux-v2-other-screens.md`](../../specs/ux-v2-other-screens.md) |
| [Timesheet v2](timesheet-v2.html) | Recording time week by week in one dense grid: a new-entry row per day, typed durations (`1,5`, `1h30`), a timer, inline edits, approved entries locked | [`docs/specs/ux-v2-other-screens.md`](../../specs/ux-v2-other-screens.md), Timesheet |
| [Formulário compacto v2](compact-form-v2.html) | The compact record form, shown on a Matter: sections with a jump list (`Alt+1…9`), one scroll, save with `Ctrl+S`, unsaved-change guard | [`docs/specs/ux-v2-other-screens.md`](../../specs/ux-v2-other-screens.md), record forms |

## How to open one

GitHub shows an HTML file as source, not as a page. To use a prototype:

- **Download and open it:** on the file's GitHub page, choose *Download raw file*, then open the `.html` file in a browser. Or, in a clone of the repository, open `docs/ux/prototypes/<file>.html` directly (double-click, or `xdg-open` / `open` / `start`).
- **Preview without downloading:** paste the file's *Raw* URL into an HTML preview service that renders raw files from GitHub. This works only while the repository is public, and the page then runs on that third-party site.

Everything runs in the browser: no sign-in, no server, nothing is saved. Reloading the page starts over.

## Adding a prototype

Save it as one self-contained `.html` file with fictional data only (no real names, documents or amounts from a customer), add a row above with the Spec it led to, and link it from that Spec.
