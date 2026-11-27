# React + TypeScript + shadcn/ui for the front end

The web front end is React + TypeScript + Vite with shadcn/ui (Radix + Tailwind), themed from the TOTVS design system in Figma. We rejected continuing with Vue 3 (LegalDesk's current front end) because it is tied to a paid Kendo licence and AI agents, not the team, will write most of the UI. We also rejected Angular + PO UI (TOTVS's own component library): it gives a stronger out-of-the-box TOTVS identity, but looks like a corporate ERP rather than the modern Conta Azul-style experience we want. If TOTVS brand guidelines turn out to make PO UI mandatory, this decision must be revisited.

## Consequences

- The Figma library **juriTIs DS Core** (independent of PO UI) is the single design source of truth. Its variables are exported automatically into the shadcn/Tailwind theme.
- Agents may only use components and tokens that exist there. A missing component is a design task, not an agent improvisation.
- Before screens are built, the DS is extended: brand-colour fix, info colour, dark mode, chart palette, combobox, command palette, drawer, empty states, and a modernisation pass.
