import assert from "node:assert/strict";
import { test } from "node:test";

import { historyLines, type HistoryWords } from "./history.ts";

const words: HistoryWords = {
  fields: { name: "Nome", narrative: "Redação", payors: "Pagadores", invoiceLanguage: "Idioma do relatório" },
  kinds: { Fees: "Honorários", Expenses: "Despesas" },
  languages: { en: "Inglês", "pt-BR": "Português" },
  empty: "(vazio)",
  coverage: "{kind} – caso {matter}: {before} → {after}",
  openFrom: "a partir de {from}",
  range: "{from} a {to}",
  none: "sem cobertura",
  more: "+{count} alterações",
};
const format = { percent: (n: number) => `${n.toFixed(2).replace(".", ",")}%` };

test("a structured history row is worded in the User's language, with Matter Codes, months and percentages", () => {
  const detail = JSON.stringify({
    v: 1,
    items: [
      { field: "name", before: "63/1 – Ação de cobrança", after: "Contencioso Horizonte 2026" },
      { field: "narrative", before: "", after: "Honorários" },
      { field: "invoiceLanguage", before: "pt-BR", after: "en" },
      {
        field: "payors",
        before: [{ name: "Construtora", share: "100.00", po: null }],
        after: [
          { name: "Construtora", share: "60.00", po: null },
          { name: "Incorporadora", share: "40.00", po: "PO-9" },
        ],
      },
      { field: "coverage", matter: "63/2", kind: "Fees", before: null, after: { from: "2026-11", to: null } },
      {
        field: "coverage",
        matter: "63/2",
        kind: "Expenses",
        before: { from: "2026-05", to: null },
        after: { from: "2026-05", to: "2026-10" },
      },
    ],
    more: 2,
  });
  assert.deepEqual(historyLines(detail, words, format), [
    "Nome: 63/1 – Ação de cobrança → Contencioso Horizonte 2026",
    "Redação: (vazio) → Honorários",
    "Idioma do relatório: Português → Inglês",
    "Pagadores: Construtora 100,00% → Construtora 60,00%; Incorporadora 40,00% (PO PO-9)",
    "Honorários – caso 63/2: sem cobertura → a partir de 11/2026",
    "Despesas – caso 63/2: a partir de 05/2026 → 05/2026 a 10/2026",
    "+2 alterações",
  ]);
});

test("rows written before the structured format are shown as they are", () => {
  assert.equal(historyLines("name: A → B", words, format), null);
  assert.deepEqual(historyLines(null, words, format), []);
});

test("a damaged structured row falls back to its text", () => {
  assert.equal(historyLines('{"v":1,"items":[{"field":"payors","before":[null],"after":[]}]}', words, format), null);
});
