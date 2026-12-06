#!/usr/bin/env node
// Keeps the entry documents (README.md, docs/README.md, docs/ONBOARDING.md, docs/LOCAL-DEV.md) true. Runs in make lint
// and in CI's Feature Guides job (which also runs on docs-only PRs). A PR that changes the Makefile, compose.yaml,
// ports, the toolchain or the folder layout updates those documents in the same PR; this check is what enforces it.
//
//   1. every `make <target>` in a code span or code block of those documents exists in the Makefile;
//   2. every localhost port or ":port" in them and in CLAUDE.md's services table is published by compose.yaml;
//   3. every relative link resolves, including #anchors into Markdown files;
//   4. every file under docs/ is linked from the hub (docs/README.md), or sits in a folder whose README.md or INDEX.md
//      the hub links, or in a generated folder, or is in the allowlist below.
import { existsSync, readFileSync, readdirSync, statSync } from "node:fs";
import { dirname, join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const read = (p) => readFileSync(join(root, p), "utf8");
const DOCS = ["README.md", "docs/README.md", "docs/ONBOARDING.md", "docs/LOCAL-DEV.md"];
// Folders whose pages are generated or indexed by a generated page (make docs-index, make db-diagram).
const GENERATED = ["docs/adr/", "docs/specs/", "docs/architecture/database/"];
// Files that need no link from the hub. Say why.
const ALLOWLIST = new Set([]);

const errors = [];
const fail = (file, msg) => errors.push(`${file}: ${msg}`);

// 1. make targets
const makefile = read("Makefile");
const targets = new Set();
for (const m of makefile.matchAll(/^([a-zA-Z][\w-]*(?:\s+[a-zA-Z][\w-]*)*)\s*:(?!=)/gm)) for (const t of m[1].split(/\s+/)) targets.add(t);
function codeSpans(text) {
  const out = [];
  for (const m of text.matchAll(/```[\s\S]*?```/g)) out.push(m[0]);
  for (const m of text.replace(/```[\s\S]*?```/g, "").matchAll(/`([^`\n]+)`/g)) out.push(m[1]);
  return out;
}
for (const f of DOCS) {
  for (const span of codeSpans(read(f))) {
    for (const m of span.matchAll(/(?:^|&&|;)[ \t]*make((?:[ \t]+[a-z][a-z0-9-]*)+)/gm)) {
      for (const t of m[1].trim().split(/\s+/)) if (!targets.has(t)) fail(f, `\`make ${t}\` is not a target in the Makefile`);
    }
  }
}

// 2. ports
const compose = read("compose.yaml");
const ports = new Set();
for (const m of compose.matchAll(/^\s*(?:ports:\s*\[)?\s*-?\s*"?(\d{2,5}):\d{2,5}"?/gm)) ports.add(m[1]);
for (const m of compose.matchAll(/"(\d{2,5}):\d{2,5}"/g)) ports.add(m[1]);
// Ports of tools that are not compose services: Tilt's dashboard (Tiltfile).
if (existsSync(join(root, "Tiltfile"))) ports.add("10350");
const portDocs = [...DOCS, "CLAUDE.md"];
for (const f of portDocs) {
  const text = read(f).replace(/```[\s\S]*?```/g, (b) => b);
  for (const m of text.matchAll(/localhost:(\d{2,5})/g)) if (!ports.has(m[1])) fail(f, `localhost:${m[1]} is not a port compose.yaml publishes`);
  if (f === "CLAUDE.md") {
    for (const line of text.split("\n").filter((l) => /^\|.*\|/.test(l)))
      for (const m of line.matchAll(/(?<![\w.])(?:\(filer\)|:)(\d{4,5})\b/g)) if (!ports.has(m[1])) fail(f, `services table: :${m[1]} is not published by compose.yaml`);
  }
}
for (const p of ["5173", "5080", "8180", "8025", "5432"]) if (!ports.has(p)) fail("compose.yaml", `expected port ${p} no longer published: update README, CLAUDE.md and ONBOARDING`);

// 3. links
const slug = (h) =>
  h.toLowerCase().replace(/`/g, "").replace(/[^\p{L}\p{N}\s_-]/gu, "").trim().replace(/\s/g, "-");
const anchorsOf = (p) => {
  const set = new Set();
  let inCode = false;
  for (const line of readFileSync(p, "utf8").split("\n")) {
    if (line.startsWith("```")) inCode = !inCode;
    const m = !inCode && line.match(/^#{1,6}\s+(.*?)\s*#*$/);
    if (m) set.add(slug(m[1].replace(/\[([^\]]*)\]\([^)]*\)/g, "$1")));
  }
  return set;
};
function links(f) {
  const text = read(f).replace(/```[\s\S]*?```/g, "");
  return [...text.matchAll(/\[[^\]]*\]\(([^)\s]+)(?:\s+"[^"]*")?\)/g)].map((m) => m[1]).filter((l) => !/^(https?:|mailto:)/.test(l));
}
const hubLinked = new Set();
for (const f of DOCS) {
  for (const l of links(f)) {
    const [path, anchor] = l.split("#");
    const target = path ? resolve(root, dirname(f), decodeURI(path)) : resolve(root, f);
    if (!existsSync(target)) {
      fail(f, `broken link ${l}`);
      continue;
    }
    if (f === "docs/README.md") hubLinked.add(relative(root, target));
    if (anchor && target.endsWith(".md") && !anchorsOf(target).has(anchor)) fail(f, `no heading for anchor in ${l}`);
  }
}

// 4. every docs/ file reachable from the hub
const walk = (d) => readdirSync(join(root, d)).filter((n) => !n.startsWith(".") && n !== "node_modules").flatMap((n) => {
  const p = `${d}/${n}`;
  return statSync(join(root, p)).isDirectory() ? walk(p) : [p];
});
for (const file of walk("docs")) {
  if (GENERATED.some((g) => file.startsWith(g)) || ALLOWLIST.has(file) || hubLinked.has(file) || file === "docs/README.md") continue;
  const dir = dirname(file);
  if (["README.md", "INDEX.md"].some((i) => hubLinked.has(`${dir}/${i}`)) && file !== `${dir}/README.md`) continue;
  fail(file, "not linked from docs/README.md (link it there, or add it to ALLOWLIST in scripts/check-docs.mjs with a reason)");
}

if (errors.length) {
  console.error(errors.map((e) => `  ${e}`).join("\n"));
  console.error(`\ncheck-docs: ${errors.length} problem(s). README.md, docs/README.md, ONBOARDING and LOCAL-DEV must match the Makefile, compose.yaml and the folder layout.`);
  process.exit(1);
}
console.log(`check-docs: ok (${targets.size} make targets, ${ports.size} ports, ${hubLinked.size} hub links)`);
