import assert from "node:assert/strict";
import { test } from "node:test";

import { INTL_LOCALE } from "../../i18n/locale.ts";
import { dateOrder, dateText, parseDate, shiftDate } from "./date-text.ts";

test("each language writes dates in its own order", () => {
  assert.equal(dateOrder(INTL_LOCALE["pt-BR"]), "dmy");
  assert.equal(dateOrder(INTL_LOCALE.es), "dmy");
  assert.equal(dateOrder(INTL_LOCALE.en), "mdy");
  assert.equal(dateOrder("en-GB"), "dmy");
});

test("an ambiguous date is read in the User's order", () => {
  // pt-BR and es: day first; en: month first.
  assert.equal(parseDate("03/04/2026", "dmy"), "2026-04-03");
  assert.equal(parseDate("03/04/2026", "mdy"), "2026-03-04");
  assert.equal(dateText("2026-04-03", "dmy"), "03/04/2026");
  assert.equal(dateText("2026-03-04", "mdy"), "03/04/2026");
});

test("a date is typed with any separator, without one, or pasted as ISO", () => {
  for (const order of ["dmy", "mdy"] as const) {
    assert.equal(parseDate("2026-04-03", order), "2026-04-03");
    assert.equal(parseDate(" 2026-4-3 ", order), "2026-04-03");
  }
  assert.equal(parseDate("3/4/2026", "dmy"), "2026-04-03");
  assert.equal(parseDate("03.04.2026", "dmy"), "2026-04-03");
  assert.equal(parseDate("03-04-2026", "dmy"), "2026-04-03");
  assert.equal(parseDate("03 04 2026", "dmy"), "2026-04-03");
  assert.equal(parseDate("03042026", "dmy"), "2026-04-03");
  assert.equal(parseDate("03042026", "mdy"), "2026-03-04");
  assert.equal(parseDate("31/12/2026", "dmy"), "2026-12-31");
  assert.equal(parseDate("12/31/2026", "mdy"), "2026-12-31");
});

test("a date that does not exist, or is half typed, is not a date", () => {
  assert.equal(parseDate("31/12/2026", "mdy"), null); // month 31
  assert.equal(parseDate("12/31/2026", "dmy"), null);
  assert.equal(parseDate("30/02/2026", "dmy"), null);
  assert.equal(parseDate("29/02/2026", "dmy"), null);
  assert.equal(parseDate("29/02/2028", "dmy"), "2028-02-29"); // leap year
  assert.equal(parseDate("03/04", "dmy"), null);
  assert.equal(parseDate("03/04/26", "dmy"), null);
  assert.equal(parseDate("03/04/202", "dmy"), null);
  assert.equal(parseDate("00/04/2026", "dmy"), null);
  assert.equal(parseDate("03/04/1899", "dmy"), null);
  assert.equal(parseDate("abril", "dmy"), null);
  assert.equal(parseDate("", "dmy"), null);
  assert.equal(dateText("", "dmy"), "");
});

test("the calendar moves by days and months", () => {
  assert.equal(shiftDate("2026-12-31", { days: 1 }), "2027-01-01");
  assert.equal(shiftDate("2026-03-01", { days: -1 }), "2026-02-28");
  assert.equal(shiftDate("2026-01-31", { months: 1 }), "2026-02-28");
  assert.equal(shiftDate("2026-01-15", { months: -1 }), "2025-12-15");
});
