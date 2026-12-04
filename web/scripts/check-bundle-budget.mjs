// Bundle budgets, checked in `npm run lint` on a build into a temporary folder with the app's Vite config:
// - Entry: the JavaScript every page loads before it renders (the entry chunk and the chunks it imports statically). Pages
//   are lazy per route (App.tsx), so a Feature's code never belongs here. Measured 189.5 kB gzip on 2026-11-30 (435 kB
//   before route splitting). The number only goes down: lower ENTRY_BUDGET when the entry shrinks; raising it needs a
//   reason in the PR (efficiency audit §11, ratchet rule). 2026-12-01: 195.2 → 174.3 kB gzip when the Guided Tours left
//   the entry (the help registry maps pages to guides through the route table; each guide's tour.json loads with its page).
//   2026-12-03: 177.9 → 161.7 kB gzip when the help panel (and its Markdown reader), the tour runner, the export toasts' text
//   and the Profiles screens' messages left the entry; budget lowered to 170 kB, keeping ~8 kB of headroom.
// - Home Dashboard (docs/specs/home-dashboard.md §7): the JavaScript only the Home Dashboard route loads (its lazy chunk
//   with Recharts, and the chunks only it imports) stays at or under 150 kB gzip.
// - Local development only: nothing under src/dev/ (the demo Users' "sign in as" list, App.tsx) and no demo login is in a
//   production build.
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { gzipSync } from "node:zlib";

import { build } from "vite";

const BUDGET = 150 * 1024;
const ENTRY_BUDGET = 170 * 1024;
const outDir = mkdtempSync(join(tmpdir(), "legaldesk-bundle-"));
try {
  const result = await build({ logLevel: "silent", build: { outDir, emptyOutDir: true, write: false } });
  const output = (Array.isArray(result) ? result[0] : result).output.filter((o) => o.type === "chunk");
  const byName = new Map(output.map((c) => [c.fileName, c]));
  const entry = output.find((c) => c.isEntry);
  const eager = new Set();
  const walk = (c) => {
    if (!c || eager.has(c.fileName)) return;
    eager.add(c.fileName);
    c.imports.forEach((i) => walk(byName.get(i)));
  };
  walk(entry);
  const entrySize = [...eager].reduce((sum, f) => sum + gzipSync(byName.get(f).code).length, 0);
  const entryKb = (entrySize / 1024).toFixed(1);
  if (entrySize > ENTRY_BUDGET) {
    console.error(
      `FAIL  The entry JavaScript is ${entryKb} kB gzip, over the ${ENTRY_BUDGET / 1024} kB budget (${[...eager].join(", ")}). ` +
        "Load what only some pages need with the route (React.lazy) or import().",
    );
    process.exit(1);
  }
  console.log(`Entry bundle: ${entryKb} kB gzip of ${ENTRY_BUDGET / 1024} kB.`);

  const board = output.find((c) => c.facadeModuleId?.endsWith("features/home-dashboard/dashboard-board.tsx"));
  if (!board) throw new Error("The Home Dashboard chunk (dashboard-board.tsx) was not found: is it still lazy-loaded?");
  const route = new Set();
  const collect = (c) => {
    if (!c || route.has(c.fileName) || eager.has(c.fileName)) return;
    route.add(c.fileName);
    c.imports.forEach((i) => collect(byName.get(i)));
  };
  collect(board);
  const size = [...route].reduce((sum, f) => sum + gzipSync(byName.get(f).code).length, 0);
  const kb = (size / 1024).toFixed(1);
  if (size > BUDGET) {
    console.error(
      `FAIL  Home Dashboard JavaScript is ${kb} kB gzip, over the 150 kB budget (${[...route].join(", ")}).`,
    );
    process.exit(1);
  }
  console.log(`Home Dashboard bundle: ${kb} kB gzip of 150 kB.`);

  const devOnly = output.filter(
    (c) => c.moduleIds.some((id) => id.includes("/src/dev/")) || /\b(ana\.admin|bruno\.lawyer)\b/.test(c.code),
  );
  if (devOnly.length > 0) {
    console.error(
      `FAIL  The production build has local-development-only code (src/dev/, demo logins) in ${devOnly.map((c) => c.fileName).join(", ")}. ` +
        "Load it only under import.meta.env.DEV.",
    );
    process.exit(1);
  }
  console.log("No local-development-only code in the production build.");
} finally {
  rmSync(outDir, { recursive: true, force: true });
}
