import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";

import { calendarOf, defaultDays, dueDate, type PaymentTerms } from "./payment-terms.ts";

// tests/conformance/due-dates.json: the same cases the .NET PaymentTerms.DueDate runs (docs/specs/invoices.md §3.5).
const conformance = JSON.parse(
  readFileSync(new URL("../../../../tests/conformance/due-dates.json", import.meta.url), "utf8"),
) as {
  cases: {
    name: string;
    issue: string;
    terms: PaymentTerms | null;
    defaultDays: number;
    holidays: string[];
    moveToBusinessDay?: boolean;
    expected: string;
  }[];
  defaultDays: {
    name: string;
    foreignCurrency: boolean;
    clientNational: number | null;
    clientForeign: number | null;
    tenantNational: number;
    tenantForeign: number;
    expected: number;
  }[];
};

for (const c of conformance.cases) {
  test(`due date: ${c.name}`, () => {
    assert.equal(
      dueDate(c.issue, c.terms, c.defaultDays, calendarOf(c.holidays), c.moveToBusinessDay ?? false),
      c.expected,
    );
  });
}

for (const c of conformance.defaultDays) {
  test(`default days: ${c.name}`, () => {
    assert.equal(
      defaultDays(c.foreignCurrency, c.clientNational, c.clientForeign, c.tenantNational, c.tenantForeign),
      c.expected,
    );
  });
}
