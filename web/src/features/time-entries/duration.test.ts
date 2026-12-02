import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";

import {
  addDays,
  billableMinutes,
  decimalAsClock,
  formatDecimalHours,
  formatDuration,
  fromDecimalHours,
  MAX_MINUTES,
  minutesToSave,
  parseDuration,
  productiveMinutes,
  roundUp,
  toDecimalHours,
  weekStart,
} from "./duration.ts";

// tests/conformance/durations.json: the same cases the .NET Durations run (ADR-0044).
const conformance = JSON.parse(
  readFileSync(new URL("../../../../tests/conformance/durations.json", import.meta.url), "utf8"),
) as {
  roundUp: { minutes: number; increment: number; expected: number }[];
  invalidIncrements: number[];
  billableMinutes: { minutes: number; increment: number; expected: number | null }[];
  productiveMinutes: { minutes: number; increment: number; worked: number; expected: number | null }[];
  toDecimalHours: { minutes: number; expected: string }[];
  fromDecimalHours: { hours: string; expected: number }[];
};

for (const c of conformance.roundUp) {
  test(`conformance: roundUp ${c.minutes} to ${c.increment}`, () =>
    assert.equal(roundUp(c.minutes, c.increment), c.expected));
}
for (const increment of conformance.invalidIncrements) {
  test(`conformance: increment ${increment} is refused`, () => assert.throws(() => roundUp(10, increment), RangeError));
}
for (const c of conformance.billableMinutes) {
  test(`conformance: billable time ${c.minutes} with ${c.increment}`, () =>
    assert.equal(billableMinutes(c.minutes, c.increment), c.expected));
}
for (const c of conformance.productiveMinutes) {
  test(`conformance: productive time ${c.minutes} with ${c.increment} of ${c.worked}`, () =>
    assert.equal(productiveMinutes(c.minutes, c.increment, c.worked), c.expected));
}
test("billable time is whole minutes only", () => {
  assert.equal(billableMinutes(1.5, 10), null);
  assert.equal(billableMinutes(Number.NaN, 10), null);
});
for (const c of conformance.toDecimalHours) {
  test(`conformance: ${c.minutes} minutes in decimal hours`, () => assert.equal(toDecimalHours(c.minutes), c.expected));
}
for (const c of conformance.fromDecimalHours) {
  test(`conformance: ${c.hours} hours in minutes`, () => assert.equal(fromDecimalHours(c.hours), c.expected));
}

test("decimal hours in the User's language", () => {
  assert.equal(formatDecimalHours(90, "pt-BR"), "1,50");
  assert.equal(formatDecimalHours(90, "en-US"), "1.50");
  assert.equal(formatDecimalHours(123457, "pt-BR"), "2.057,62");
  assert.equal(formatDecimalHours(-10, "en-US"), "-0.17");
});

test("fractional hours typed are exact", () => {
  assert.equal(parseDuration("0,333"), 20);
  assert.equal(parseDuration("1,05"), 63);
});

test("hours and minutes", () => {
  assert.equal(parseDuration("1:30"), 90);
  assert.equal(parseDuration("01:30"), 90);
  assert.equal(parseDuration("0:45"), 45);
  assert.equal(parseDuration("24:00"), MAX_MINUTES);
  assert.equal(parseDuration("10:05"), 605);
});

test("minutes must be below 60 in h:mm", () => {
  assert.equal(parseDuration("1:75"), null);
  assert.equal(parseDuration("1:60"), null);
  assert.equal(parseDuration("1:5"), null);
  assert.equal(parseDuration("1:"), null);
  assert.equal(parseDuration(":30"), null);
});

test("fractional hours with a comma or a point", () => {
  assert.equal(parseDuration("1,5"), 90);
  assert.equal(parseDuration("1.5"), 90);
  assert.equal(parseDuration("1,25"), 75);
  assert.equal(parseDuration("0,1"), 6);
  assert.equal(parseDuration(",5"), 30);
  assert.equal(parseDuration("1,5h"), 90);
});

test("hours with h, optionally followed by minutes", () => {
  assert.equal(parseDuration("1h30"), 90);
  assert.equal(parseDuration("1h"), 60);
  assert.equal(parseDuration("1h30m"), 90);
  assert.equal(parseDuration("2h05min"), 125);
  assert.equal(parseDuration("1h75"), null);
});

test("minutes with m or min", () => {
  assert.equal(parseDuration("90m"), 90);
  assert.equal(parseDuration("90min"), 90);
  assert.equal(parseDuration("45m"), 45);
});

test("a bare whole number means hours, as in LegalDesk 12", () => {
  assert.equal(parseDuration("2"), 120);
  assert.equal(parseDuration("08"), 480);
});

test("spaces and letter case are ignored", () => {
  assert.equal(parseDuration("  1 : 30 "), 90);
  assert.equal(parseDuration("1H 30M"), 90);
  assert.equal(parseDuration("90 MIN"), 90);
});

test("empty, invalid, zero and negative values are refused", () => {
  for (const text of ["", "   ", "abc", "-1", "-1:30", "0", "0:00", "0m", "1:30:00", "1,5,0", "h", "m", "1x"]) {
    assert.equal(parseDuration(text), null, text);
  }
});

test("values above a day are parsed; the caller checks the limit", () => {
  assert.equal(parseDuration("25:00"), 1500);
});

test("rounds up to the increment", () => {
  assert.equal(roundUp(61, 10), 70);
  assert.equal(roundUp(60, 10), 60);
  assert.equal(roundUp(1, 10), 10);
  assert.equal(roundUp(7, 6), 12);
  assert.equal(roundUp(7, 1), 7);
  assert.throws(() => roundUp(7, 0), RangeError);
});

test("formats minutes as h:mm", () => {
  assert.equal(formatDuration(90), "1:30");
  assert.equal(formatDuration(5), "0:05");
  assert.equal(formatDuration(600), "10:00");
  assert.equal(formatDuration(0), "0:00");
  assert.equal(formatDuration(1440), "24:00");
});

test("weeks start on Monday", () => {
  assert.equal(weekStart("2026-11-29"), "2026-11-23"); // Sunday
  assert.equal(weekStart("2026-11-23"), "2026-11-23"); // Monday
  assert.equal(weekStart("2026-11-25"), "2026-11-23");
  assert.equal(weekStart("2027-01-01"), "2026-12-28");
});

test("adds days across months and years", () => {
  assert.equal(addDays("2026-11-30", 1), "2026-12-01");
  assert.equal(addDays("2026-12-28", 6), "2027-01-03");
  assert.equal(addDays("2026-03-01", -1), "2026-02-28");
});

test("two-digit fractions that look like minutes are pointed out", () => {
  assert.equal(decimalAsClock("1,05"), "1:05");
  assert.equal(decimalAsClock("02.30"), "2:30");
  assert.equal(decimalAsClock("1,5"), null);
  assert.equal(decimalAsClock("1,75"), null);
  assert.equal(decimalAsClock("1:05"), null);
});

test("an edited entry keeps its stored minutes while its time isn't retyped", () => {
  assert.equal(minutesToSave("1:05", 65, 10), 65); // a migrated 65-minute entry, narrative edited
  assert.equal(minutesToSave("1:10", 70, 15), 70); // saved under 10-minute increments, now 15
  assert.equal(minutesToSave("1:06", 65, 10), 70); // retyped: rounded up
  assert.equal(minutesToSave("1:05", null, 10), 70); // a new entry
  assert.equal(minutesToSave("abc", 65, 10), null);
});

test("no negative zero in decimal hours", () => {
  assert.equal(toDecimalHours(-0), "0.00");
  assert.equal(toDecimalHours(-0.4), "0.00");
});
