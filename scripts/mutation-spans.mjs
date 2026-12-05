// Stryker `mutate` exclusions for whole members (docs/testing/mutation.md, "Left out of the score"). Stryker.NET takes a span as
// character offsets (`!**/File.cs{start..end}`), which drift with every edit above the member, so the span is computed here from the
// current source. Usage: node scripts/mutation-spans.mjs <project dir> <exclude file>; prints one pattern per line, and exits 1 when a
// declaration is missing or ambiguous (a rename must not silently put the member back in, or leave the wrong code out).
import { readFileSync } from "node:fs";
import { join } from "node:path";

const [projectDir, excludeFile] = process.argv.slice(2);
let failed = false;
for (const line of readFileSync(excludeFile, "utf8").split("\n")) {
  if (!line.trim() || line.startsWith("#")) continue;
  const [file, declaration] = line.split("\t");
  // Roslyn's positions don't count a byte order mark; JavaScript and .NET both count UTF-16 code units.
  const source = readFileSync(join(projectDir, file), "utf8").replace(/^﻿/, "");
  const start = source.indexOf(declaration);
  if (start < 0 || source.indexOf(declaration, start + 1) >= 0) {
    console.error(`mutation-spans: ${file}: "${declaration}" ${start < 0 ? "not found" : "found more than once"}`);
    failed = true;
    continue;
  }

  // The body: from the first brace after the declaration to its match (no braces in the excluded members' strings or comments).
  let depth = 0;
  let end = -1;
  for (let i = source.indexOf("{", start); i < source.length; i++) {
    if (source[i] === "{") depth++;
    else if (source[i] === "}" && --depth === 0) {
      end = i + 1;
      break;
    }
  }

  if (end < 0) {
    console.error(`mutation-spans: ${file}: no end for "${declaration}"`);
    failed = true;
    continue;
  }

  console.log(`!**/${file}{${start}..${end}}`);
}

process.exit(failed ? 1 : 0);
