import assert from "node:assert/strict";
import { test } from "node:test";

import { isSafeHref, links, parseInline, parseMarkdown, section, slug, unsupported } from "./markdown.ts";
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

test("a GFM table parses into header cells, alignment and rows, with inline marks and links in its cells", () => {
  const blocks = parseMarkdown(
    [
      "Os tipos:",
      "",
      "| Corte | Quando o período fecha | Dias |",
      "| ----- | :--------------------- | ---: |",
      "| **Mensal** | Cada mês, _depois_ do último dia. | 2 |",
      "| Semanal | Veja [Feriados](/firm-holidays); a \\| b |",
      "",
      "Depois.",
    ].join("\n"),
  );
  assert.deepEqual(
    blocks.map((b) => b.kind),
    ["paragraph", "table", "paragraph"],
  );
  const table = blocks[1]!;
  assert.ok(table.kind === "table");
  assert.deepEqual(
    table.header.map((cell) => cell.map((i) => i.text).join("")),
    ["Corte", "Quando o período fecha", "Dias"],
  );
  assert.deepEqual(table.align, [undefined, "left", "right"]);
  assert.equal(table.rows.length, 2);
  assert.deepEqual(table.rows[0]![0], [{ kind: "strong", text: "Mensal" }]);
  assert.deepEqual(table.rows[0]![1]![1], { kind: "em", text: "depois" });
  // A short row gets empty cells; an escaped pipe stays in its cell.
  assert.deepEqual(table.rows[1]![2], []);
  assert.equal(table.rows[1]![1]!.at(-1)!.text, "; a | b");
  assert.deepEqual(links(blocks), ["/firm-holidays"]);
  assert.deepEqual(unsupported(blocks), []);
});

test("_italic_ with underscores is emphasis, but not inside words such as snake_case", () => {
  assert.deepEqual(parseInline("fecha _30/11, fim do dia_."), [
    { kind: "text", text: "fecha " },
    { kind: "em", text: "30/11, fim do dia" },
    { kind: "text", text: "." },
  ]);
  assert.deepEqual(parseInline("a coluna `hours_off`"), [
    { kind: "text", text: "a coluna " },
    { kind: "code", text: "hours_off" },
  ]);
  assert.deepEqual(parseInline("snake_case_name"), [{ kind: "text", text: "snake_case_name" }]);
});

test("Markdown the renderer doesn't support is reported, so the guide check fails before a User sees it", () => {
  const found = (source: string) => unsupported(parseMarkdown(source));
  assert.equal(found("| a | b |\n| c | d |").length > 0, true, "a table without its |---| row");
  assert.equal(found("Texto <b>negrito</b>.").length > 0, true, "raw HTML");
  assert.equal(found("um **aberto sem fechar").length > 0, true, "unpaired bold");
  assert.equal(found("coluna hours_off").length > 0, true, "an underscore outside code");
  assert.equal(found("#### Nível 4").length > 0, true, "a heading the renderer doesn't have");
  assert.equal(found("Veja [isto](javascript:alert(1)).").length > 0, true, "a link that shows as text");
  assert.deepEqual(found("# T\n\n**a** *b* _c_ `d` [e](/clients) [f](https://example.org) [g](#t)."), []);
  assert.equal(isSafeHref("//evil.example"), false);
  assert.equal(isSafeHref("/clients"), true);
});

test("one-letter _italics_ end at their own underscore", () => {
  assert.deepEqual(parseInline("_a_ ou _b_"), [
    { kind: "em", text: "a" },
    { kind: "text", text: " ou " },
    { kind: "em", text: "b" },
  ]);
});

test("links inside bold or italic are found and reported, since bold shows its text as is", () => {
  const blocks = parseMarkdown("Em **Faturamento › [Lotes](/prebill-batches)** ficam os lotes.");
  assert.deepEqual(links(blocks), ["/prebill-batches"]);
  assert.equal(unsupported(blocks).length, 1);
  assert.deepEqual(unsupported(parseMarkdown("Em **Faturamento** › [Lotes](/prebill-batches).")), []);
});

test("a table row with more cells than its header is reported", () => {
  const blocks = parseMarkdown("| a | b |\n| --- | --- |\n| 1 | 2 | 3 |");
  assert.equal(blocks[0]!.kind === "table" && blocks[0]!.rows[0]!.length, 2);
  assert.equal(unsupported(blocks).length, 1);
});

test("only app paths, #headings, https and mailto are links", () => {
  for (const href of ["/clients", "#ferias", "https://www.planalto.gov.br", "mailto:x@example.org"])
    assert.equal(isSafeHref(href), true, href);
  for (const href of ["//evil.example", "/\\evil.example", "javascript:alert(1)", "http://example.org", "data:x"])
    assert.equal(isSafeHref(href), false, href);
});
