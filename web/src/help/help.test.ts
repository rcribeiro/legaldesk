import assert from "node:assert/strict";
import { test } from "node:test";

import { links, parseMarkdown, section, slug } from "./markdown.ts";
import { bestRoute, matchesRoute } from "./routes.ts";

test("a route pattern matches its URLs, and the most specific pattern wins", () => {
  assert.equal(matchesRoute("/professionals/:id", "/professionals/3f2a"), true);
  assert.equal(matchesRoute("/professionals/:id", "/professionals"), false);
  const patterns = ["/professionals", "/professionals/new", "/professionals/categories", "/professionals/:id"];
  assert.equal(bestRoute(patterns, "/professionals/categories"), "/professionals/categories");
  assert.equal(bestRoute(patterns, "/professionals/9b1c?tab=history"), "/professionals/:id");
  assert.equal(bestRoute(patterns, "/matters"), undefined);
});

test("guides parse into headings with anchors, lists and inline marks", () => {
  const blocks = parseMarkdown(
    "# Profissionais\n\nVeja **Categorias** em [Categorias](/professionals/categories).\n\n## Antes de começar\n\n1. Um\n2. Dois\n\n- a\n- b *c*",
  );
  assert.deepEqual(
    blocks.map((b) => b.kind),
    ["heading", "paragraph", "heading", "list", "list"],
  );
  assert.equal(blocks[2]!.kind === "heading" && blocks[2]!.id, "antes-de-comecar");
  assert.deepEqual(links(blocks), ["/professionals/categories"]);
  assert.equal(slug("Classification changes take effect by month"), "classification-changes-take-effect-by-month");
});

test("a page's section runs from its heading to the next one of the same level, subsections included", () => {
  const blocks = parseMarkdown("# Guia\n\nIntro.\n\n## Lista\n\nA.\n\n### Filtros\n\nB.\n\n## Detalhe\n\nC.");
  assert.deepEqual(
    section(blocks, "lista").map((b) => (b.kind === "heading" ? b.text : b.kind)),
    ["Lista", "paragraph", "Filtros", "paragraph"],
  );
  assert.equal(section(blocks, "detalhe").length, 2);
  assert.deepEqual(section(blocks, "nada"), []);
});
