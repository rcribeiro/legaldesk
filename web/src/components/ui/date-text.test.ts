import assert from "node:assert/strict";
import { test } from "node:test";

import { INTL_LOCALE } from "../../i18n/locale.ts";
import {
  calendarMove,
  capitalizeFirst,
  clampDate,
  dateOrder,
  dateText,
  monthTitle,
  parseDate,
  shiftDate,
  weekStart,
} from "./date-text.ts";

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

test("the week starts where the language's locale says, as the typed order does", () => {
  assert.equal(weekStart("en-US"), 0);
  assert.equal(weekStart("pt-BR"), 0);
  assert.equal(weekStart("en-GB"), 1); // an en app on a British browser: dd/mm and Monday
  assert.equal(dateOrder("en-GB"), "dmy");
  assert.equal(weekStart("es-AR"), 1);
});

test("the calendar's focus starts and stays on a day that can be chosen", () => {
  // A typed day before min (a closed period) opens on min.
  assert.equal(clampDate("2026-03-10", "2026-04-01"), "2026-04-01");
  assert.equal(clampDate("2026-05-10", undefined, "2026-04-30"), "2026-04-30");
  assert.equal(clampDate("2026-04-10", "2026-04-01", "2026-04-30"), "2026-04-10");
  // Moves: a day, a week, a month, the week's ends (Sunday-first and Monday-first).
  assert.equal(calendarMove("2026-04-15", "ArrowRight", 0), "2026-04-16");
  assert.equal(calendarMove("2026-04-15", "ArrowUp", 0), "2026-04-08");
  assert.equal(calendarMove("2026-04-15", "PageDown", 0), "2026-05-15");
  assert.equal(calendarMove("2026-04-15", "Home", 0), "2026-04-12"); // Wednesday → Sunday
  assert.equal(calendarMove("2026-04-15", "Home", 1), "2026-04-13"); // → Monday
  assert.equal(calendarMove("2026-04-15", "End", 1), "2026-04-19");
  // Never past min or max.
  assert.equal(calendarMove("2026-04-01", "ArrowLeft", 0, "2026-04-01"), "2026-04-01");
  assert.equal(calendarMove("2026-04-03", "ArrowUp", 0, "2026-04-01"), "2026-04-01");
  assert.equal(calendarMove("2026-04-03", "PageUp", 0, "2026-04-01"), "2026-04-01");
  assert.equal(calendarMove("2026-04-29", "PageDown", 0, undefined, "2026-04-30"), "2026-04-30");
  assert.equal(calendarMove("2026-04-29", "End", 0, undefined, "2026-04-30"), "2026-04-30");
  assert.equal(calendarMove("2026-04-15", "Enter", 0), null);
});

test("the calendar title capitalises only the month", () => {
  assert.equal(monthTitle(INTL_LOCALE["pt-BR"], 2026, 11), "Novembro de 2026");
  assert.equal(monthTitle(INTL_LOCALE.en, 2026, 11), "November 2026");
  assert.equal(monthTitle(INTL_LOCALE.es, 2026, 11), "Noviembre de 2026");
});

test("capitalizeFirst leaves the other words alone", () => {
  assert.equal(capitalizeFirst("dezembro de 2026", INTL_LOCALE["pt-BR"]), "Dezembro de 2026");
});
