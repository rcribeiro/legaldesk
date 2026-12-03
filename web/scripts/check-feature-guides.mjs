// Feature Guide check (ADR-0013): keeps each Feature's help, tours and links tied to its code.
// Runs in `npm run lint` (so `make lint`) and in CI's "Feature Guides" job, through scripts/check-feature-guides.sh.
//
// Pages come from the route table (src/routes.ts), which App.tsx renders. The check fails when:
//  - a Feature has no guide in pt-BR, en and es, or no tour.json;
//  - a page belongs to no Feature (or two), or a Feature lists a route that is not in the table, or a route its module
//    doesn't live in (the help panel maps pages to guides through the route table);
//  - a page has no Guided Tour;
//  - a tour step's data-tour anchor is not in the code of every page it is expected on (the page's module and what it
//    imports, plus the app shell); comments don't count;
//  - a step misses a language, or a guide links to a route that doesn't exist or to a #heading not in that guide;
//  - the three languages of a guide don't have the same sections;
//  - a page's guide section (tour.json "sections") names a page the Feature doesn't own or a heading missing in a language;
//  - a Feature with more than one page has no "sections" entry for one of them (the help panel would open at the top of
//    the guide, titled with the Feature, not the page);
//  - a guide has Markdown the help panel's renderer doesn't support (src/help/markdown.ts `unsupported`: leftover table
//    pipes, unpaired * or _, raw HTML, ...), so a User never sees raw Markdown.
import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, relative } from "node:path";

import { links, parseMarkdown, slug, unsupported } from "../src/help/markdown.ts";
import { matchesRoute } from "../src/help/routes.ts";
import { PAGES } from "../src/routes.ts";

const web = new URL("..", import.meta.url).pathname;
const src = join(web, "src");
const featuresDir = join(src, "features");
const LANGUAGES = ["pt-BR", "en", "es"];
const SHELL_ENTRY = join(src, "shell", "app-shell.tsx");

const failures = [];
const fail = (where, message) => failures.push(`${relative(web, where)}: ${message}`);

/** Source without comments, so a commented-out anchor doesn't count. */
function codeOf(file) {
  return readFileSync(file, "utf8")
    .replace(/\/\*[\s\S]*?\*\//g, "")
    .replace(/(^|[^:"'`\\])\/\/.*$/gm, "$1")
    .replace(/\{\s*\/\*[\s\S]*?\*\/\s*\}/g, "");
}

function resolveImport(from, spec) {
  const base = spec.startsWith("@/")
    ? join(src, spec.slice(2))
    : spec.startsWith(".")
      ? join(dirname(from), spec)
      : null;
  if (!base) return null;
  for (const candidate of [base, `${base}.tsx`, `${base}.ts`, join(base, "index.tsx"), join(base, "index.ts")]) {
    if (existsSync(candidate) && statSync(candidate).isFile() && /\.tsx?$/.test(candidate)) return candidate;
  }
  return null;
}

/** A module and everything it imports inside src/, as one string of code. */
const reachableCache = new Map();
function reachable(entry) {
  if (reachableCache.has(entry)) return reachableCache.get(entry);
  const seen = new Set();
  const stack = [entry];
  while (stack.length) {
    const file = stack.pop();
    if (seen.has(file)) continue;
    seen.add(file);
    for (const m of readFileSync(file, "utf8").matchAll(
      /\bfrom\s+["']([^"']+)["']|\bimport\(\s*["']([^"']+)["']\s*\)/g,
    )) {
      const next = resolveImport(file, m[1] ?? m[2]);
      if (next && !next.endsWith(".test.ts")) stack.push(next);
    }
  }
  const code = [...seen].map(codeOf).join("\n");
  reachableCache.set(entry, code);
  return code;
}

const escape = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
/** The anchor is set literally (data-tour="x", tour="x", tour: "x"), or computed (data-tour={...}) from a literal "x". */
function hasAnchor(code, anchor) {
  const a = escape(anchor);
  if (new RegExp(`\\b[\\w-]*[tT]our\\s*[=:]\\s*\\{?\\s*(["'\`])${a}\\1`).test(code)) return true;
  return /data-tour=\{(?!\s*["'`])/.test(code) && new RegExp(`(["'\`])${a}\\1`).test(code);
}

const routes = Object.keys(PAGES);
for (const [route, module] of Object.entries(PAGES)) {
  if (!resolveImport(join(src, "x"), `@/${module}`))
    fail(join(src, "routes.ts"), `${route}: module ${module} not found`);
}
const shellCode = reachable(SHELL_ENTRY);
const pageCode = (route) => `${reachable(resolveImport(join(src, "x"), `@/${PAGES[route]}`))}\n${shellCode}`;
const owner = new Map();

for (const feature of readdirSync(featuresDir).filter((f) => statSync(join(featuresDir, f)).isDirectory())) {
  const guideDir = join(featuresDir, feature, "guide");
  for (const file of [...LANGUAGES.map((l) => `${l}.md`), "tour.json"]) {
    const path = join(guideDir, file);
    if (!existsSync(path) || statSync(path).size === 0)
      fail(path, "missing (every Feature ships with its Feature Guide)");
  }
  const tourPath = join(guideDir, "tour.json");
  if (!existsSync(tourPath)) continue;

  let tours;
  try {
    tours = JSON.parse(readFileSync(tourPath, "utf8"));
  } catch (error) {
    fail(tourPath, `not valid JSON (${error.message})`);
    continue;
  }
  if (tours.feature !== feature) fail(tourPath, `"feature" must be "${feature}"`);
  if (!Array.isArray(tours.pages) || tours.pages.length === 0) fail(tourPath, `"pages" must list the Feature's routes`);
  if (!Array.isArray(tours.tours)) fail(tourPath, `"tours" must be a list`);

  for (const page of tours.pages ?? []) {
    if (!routes.includes(page)) fail(tourPath, `page ${page} is not in the route table (src/routes.ts)`);
    if (owner.has(page)) fail(tourPath, `page ${page} is also claimed by ${owner.get(page)}`);
    // The help panel finds a page's guide from the route table (src/help/registry.ts), so a page is its own Feature's.
    if (PAGES[page] && !PAGES[page].startsWith(`features/${feature}/`))
      fail(tourPath, `page ${page} is rendered by ${PAGES[page]}: list it in that Feature's guide`);
    owner.set(page, feature);
    if (!(tours.tours ?? []).some((t) => t.routes?.includes(page))) fail(tourPath, `page ${page} has no Guided Tour`);
  }

  const ids = new Set();
  for (const tour of tours.tours ?? []) {
    if (!tour.id || ids.has(tour.id)) fail(tourPath, `tour id "${tour.id}" is missing or repeated`);
    ids.add(tour.id);
    for (const route of tour.routes ?? []) {
      if (!tours.pages?.includes(route))
        fail(tourPath, `tour "${tour.id}" starts on ${route}, which is not in "pages"`);
    }
    if (!tour.steps?.length) fail(tourPath, `tour "${tour.id}" has no steps`);
    for (const [i, step] of (tour.steps ?? []).entries()) {
      const where = `tour "${tour.id}" step ${i + 1}`;
      for (const route of step.only ?? []) {
        if (!tour.routes?.includes(route))
          fail(tourPath, `${where}: "only" lists ${route}, which is not one of the tour's routes`);
      }
      const anchor = /^\[data-tour='([\w-]+)'\]$/.exec(step.target ?? "")?.[1];
      if (!anchor) {
        fail(tourPath, `${where}: target must be [data-tour='name'], got ${JSON.stringify(step.target)}`);
      } else {
        for (const route of (step.only ?? tour.routes ?? []).filter((r) => routes.includes(r))) {
          if (!hasAnchor(pageCode(route), anchor)) {
            fail(tourPath, `${where}: no element has data-tour="${anchor}" on ${route} (${PAGES[route]} or the shell)`);
          }
        }
      }
      for (const language of LANGUAGES) {
        if (!step.title?.[language] || !step.body?.[language]) fail(tourPath, `${where}: missing ${language} text`);
      }
    }
  }

  for (const page of Object.keys(tours.sections ?? {})) {
    if (!tours.pages?.includes(page)) fail(tourPath, `"sections" names ${page}, which is not in "pages"`);
  }
  // A guide about several pages opens at the section about the page the User is on (src/help/help-panel.tsx).
  if ((tours.pages ?? []).length > 1) {
    for (const page of tours.pages) {
      if (!tours.sections?.[page])
        fail(
          tourPath,
          `page ${page} has no guide section: add it to "sections" (the heading's anchor in each language)`,
        );
    }
  }

  const sections = {};
  for (const language of LANGUAGES) {
    const path = join(guideDir, `${language}.md`);
    if (!existsSync(path)) continue;
    const blocks = parseMarkdown(readFileSync(path, "utf8"));
    for (const problem of unsupported(blocks)) fail(path, `shows raw Markdown: ${problem}`);
    const anchors = new Set(blocks.filter((b) => b.kind === "heading").map((b) => b.id));
    // The help panel opens a page's guide at its section: the heading must exist in every language.
    for (const [page, byLanguage] of Object.entries(tours.sections ?? {})) {
      const id = byLanguage?.[language];
      if (!id) fail(tourPath, `"sections" ${page}: missing ${language}`);
      else if (!anchors.has(id)) fail(tourPath, `"sections" ${page}: no heading #${id} in ${language}.md`);
    }
    sections[language] = blocks.filter((b) => b.kind === "heading").length;
    for (const href of links(blocks)) {
      if (/^(https?:|mailto:)/.test(href)) continue;
      const [path_, hash] = href.split("#");
      if (path_ && !(path_.startsWith("/") && routes.some((r) => matchesRoute(r, path_)))) {
        fail(path, `links to ${href}, which is not a route in src/routes.ts`);
      }
      if (!path_ && hash && !anchors.has(slug(hash))) fail(path, `links to #${hash}, which is not a heading here`);
    }
  }
  if (new Set(Object.values(sections)).size > 1) {
    fail(guideDir, `the languages have different numbers of sections (${JSON.stringify(sections)})`);
  }
}

for (const route of routes) {
  if (!owner.has(route))
    fail(join(src, "routes.ts"), `route ${route} belongs to no Feature: add it to a guide's tour.json "pages"`);
}

if (failures.length) {
  for (const f of failures) console.error(`FAIL  ${f}`);
  console.error(
    `Feature Guide check failed: ${failures.length} problem(s). Help, tours and links must follow the code (ADR-0013).`,
  );
  process.exit(1);
}
console.log(`Feature Guide check: ${owner.size} pages, every guide, tour anchor and link matches the code. OK.`);
