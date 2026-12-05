import assert from "node:assert/strict";
import { test } from "node:test";

import { LOCALES } from "../../i18n/locale.ts";
import { bulkIssueMessages, bulkIssueParams, bulkIssueText } from "./bulk-issue-messages.ts";

const placeholders = (text: string) => [...text.matchAll(/\{(\w+)\}/g)].map((x) => x[1]).sort();

// The eyeball test of 2026-12-05 saw "{count}" on screen: every text, in every language, names exactly the values declared for it,
// and rendered with them leaves nothing in braces.
test("every bulk issue text renders with its declared values in pt-BR, en and es, with no placeholder left", () => {
  for (const locale of LOCALES) {
    const m = bulkIssueMessages[locale];
    for (const key of Object.keys(bulkIssueParams) as (keyof typeof bulkIssueParams)[]) {
      const declared = [...bulkIssueParams[key]].sort();
      assert.deepEqual(
        placeholders(m[key]),
        declared,
        `${locale} ${key}: placeholders differ from the declared values`,
      );
      const values = Object.fromEntries(declared.map((name) => [name, `«${name}»`]));
      const text = (bulkIssueText as (m: unknown, key: string, values?: Record<string, string>) => string)(
        m,
        key,
        values,
      );
      assert.doesNotMatch(text, /\{\w+\}/, `${locale} ${key}: "${text}"`);
      for (const name of declared) assert.ok(text.includes(`«${name}»`), `${locale} ${key}: ${name} not shown`);
    }
    assert.deepEqual(
      Object.keys(m).sort(),
      Object.keys(bulkIssueParams).sort(),
      `${locale}: a text without declared values`,
    );
  }
});

test("the queued issue's text names the count it was given", () => {
  assert.equal(
    bulkIssueText(bulkIssueMessages["pt-BR"], "started", { count: "3" }),
    "Emissão na fila para 3 pré-fatura(s). Você pode continuar trabalhando; o resultado aparece aqui.",
  );
});
