# React + TypeScript + shadcn/ui for the front end

> **Note (2026-12-05):** a mention of another product as a UX reference was removed from this ADR. The decision is unchanged; the interaction patterns are now described as LegalDesk's own in `docs/ux/reference-patterns.md`.

The web front end is React + TypeScript + Vite with shadcn/ui (Radix + Tailwind), themed from the juriTIs DS Core design system in Figma, carrying the LegalDesk / juriTIs identity (ADR-0021). We rejected continuing with Vue 3 (LegalDesk 12's current front end) because it is tied to a paid Kendo licence and AI agents, not the team, will write most of the UI. We also rejected Angular + PO UI (TOTVS's own component library): it carries TOTVS's identity rather than LegalDesk's, and looks like a corporate ERP rather than the modern, simple experience we want.

## Consequences

- The Figma library **juriTIs DS Core** (independent of PO UI) is the single design source of truth. Its variables are exported automatically into the shadcn/Tailwind theme.
- Agents may only use components and tokens that exist there. A missing component is a design task, not an agent improvisation.
- Before screens are built, the DS is extended: brand-colour fix, info colour, dark mode, chart palette, combobox, command palette, drawer, empty states, and a modernisation pass.
