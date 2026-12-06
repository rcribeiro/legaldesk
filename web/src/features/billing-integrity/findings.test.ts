import assert from "node:assert/strict";
import { test } from "node:test";

import { CHECK_CODES, describeDetail, isCheckCode, subjectHref, tabOf } from "./findings.ts";

test("a subject opens its page; a draft invoice has none", () => {
  assert.equal(subjectHref("prebill", "p1"), "/prebills/p1");
  assert.equal(subjectHref("invoice", "i1"), "/invoices/i1");
  assert.equal(subjectHref("series", "s1"), "/invoice-series");
  assert.equal(subjectHref("draft-invoice", "d1"), null);
});

test("an unknown tab reads as open", () => {
  assert.equal(tabOf(null), "open");
  assert.equal(tabOf("all"), "open");
  assert.equal(tabOf("pending"), "pending");
  assert.equal(tabOf("resolved"), "resolved");
});

test("every check code the job writes is known", () => {
  assert.equal(CHECK_CODES.length, 10);
  assert.ok(isCheckCode("invoice-number-gap"));
  assert.ok(!isCheckCode("something-else"));
});

test("totals that differ read as two columns of amounts", () => {
  const parts = describeDetail({
    against: "sections",
    field: "gross",
    stored: { gross: 100.01, discounts: 0, net: 100.01 },
    sum: { gross: 100, discounts: 0, net: 100 },
  });
  assert.deepEqual(parts, [
    {
      kind: "amounts",
      against: "sections",
      field: "gross",
      stored: { gross: 100.01, discounts: 0, net: 100.01 },
      sum: { gross: 100, discounts: 0, net: 100 },
    },
  ]);
});

test("a gap lists its missing ranges with the total, as the check sends it", () => {
  assert.deepEqual(
    describeDetail({
      first: 1002,
      count: 21,
      ranges: [
        [1002, 1002],
        [1010, 1029],
      ],
      truncated: false,
    }),
    [
      {
        kind: "ranges",
        key: "ranges",
        values: [
          [1002, 1002],
          [1010, 1029],
        ],
        total: 21,
        truncated: false,
      },
    ],
  );
  assert.equal(
    (describeDetail({ first: 1, count: 900, ranges: [[1, 2]], truncated: true })[0] as { truncated: boolean })
      .truncated,
    true,
  );
});

test("a flag reads as a coded value", () => {
  assert.deepEqual(describeDetail({ largestIsLegacy: true }), [
    { kind: "code", key: "largestIsLegacy", value: "true" },
  ]);
});

test("entries, payors and single values each get their part", () => {
  assert.deepEqual(describeDetail({ count: 2, entries: ["a", "b"] }), [
    { kind: "ids", key: "entries", values: ["a", "b"], total: 2 },
  ]);
  assert.deepEqual(describeDetail({ payors: [{ payorPosition: 1, count: 2 }] }), [
    { kind: "payors", values: [{ payorPosition: 1, count: 2 }] },
  ]);
  assert.deepEqual(describeDetail({ highestIssued: 1004, largestNumber: 1003, nextNumber: 1005 }), [
    { kind: "number", key: "highestIssued", value: 1004 },
    { kind: "number", key: "largestNumber", value: 1003 },
    { kind: "number", key: "nextNumber", value: 1005 },
  ]);
  assert.deepEqual(describeDetail({ problem: "no-draft", payorPosition: 2 }), [
    { kind: "code", key: "problem", value: "no-draft" },
    { kind: "number", key: "payorPosition", value: 2 },
  ]);
  assert.deepEqual(describeDetail({ field: "net", gross: 10, discounts: 1, net: 8 }), [
    { kind: "code", key: "field", value: "net" },
    { kind: "money", key: "gross", value: 10 },
    { kind: "money", key: "discounts", value: 1 },
    { kind: "money", key: "net", value: 8 },
  ]);
});

test("an unknown key still shows, as text", () => {
  assert.deepEqual(describeDetail({ surprise: { a: 1 } }), [{ kind: "other", key: "surprise", value: '{"a":1}' }]);
  assert.deepEqual(describeDetail(null), []);
});
