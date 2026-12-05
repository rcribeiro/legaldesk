import assert from "node:assert/strict";
import { test } from "node:test";

import { filterLocal, type LocalField, sortLocal } from "./local-query.ts";

type Row = { pos: number; name: string; state: string; net: number | null; edited: boolean; who: string | null };
const rows: Row[] = [
  { pos: 1, name: "São Paulo Ltda", state: "Pending", net: 300, edited: false, who: "p1" },
  { pos: 2, name: "Acme", state: "Concluded", net: null, edited: true, who: null },
  { pos: 3, name: "sao jose", state: "Pending", net: 100, edited: true, who: "p2" },
];
const fields: Record<string, LocalField<Row>> = {
  name: { type: "text", value: (r) => r.name },
  state: { type: "enum", value: (r) => r.state },
  net: { type: "number", value: (r) => r.net },
  edited: { type: "boolean", value: (r) => r.edited },
  who: {
    type: "reference",
    value: (r) => r.who,
    sortValue: (r) => (r.who === "p1" ? "Zé" : r.who === "p2" ? "Ana" : null),
  },
};
const pos = (list: Row[]) => list.map((r) => r.pos);
const byPos = (a: Row, b: Row) => a.pos - b.pos;

test("conditions all hold; text ignores case and accents", () => {
  assert.deepEqual(pos(filterLocal(rows, [{ field: "name", op: "contains", value: "SAO" }], fields)), [1, 3]);
  assert.deepEqual(
    pos(
      filterLocal(
        rows,
        [
          { field: "name", op: "startsWith", value: "são" },
          { field: "edited", op: "eq", value: "true" },
        ],
        fields,
      ),
    ),
    [3],
  );
});

test("sets, ranges and presence", () => {
  assert.deepEqual(pos(filterLocal(rows, [{ field: "state", op: "in", value: "Concluded,Returned" }], fields)), [2]);
  assert.deepEqual(pos(filterLocal(rows, [{ field: "who", op: "notIn", value: "p1" }], fields)), [2, 3]);
  assert.deepEqual(pos(filterLocal(rows, [{ field: "who", op: "empty", value: "" }], fields)), [2]);
  assert.deepEqual(pos(filterLocal(rows, [{ field: "net", op: "between", value: "350,150" }], fields)), [1]);
  assert.deepEqual(pos(filterLocal(rows, [{ field: "net", op: "lt", value: "200" }], fields)), [3]); // null never compares
  assert.deepEqual(pos(filterLocal(rows, [{ field: "unknown", op: "eq", value: "x" }], fields)), [1, 2, 3]);
});

test("sort by keys, nulls last ascending, ties by the list's order", () => {
  assert.deepEqual(pos(sortLocal(rows, [{ field: "net", descending: false }], fields, byPos)), [3, 1, 2]);
  assert.deepEqual(pos(sortLocal(rows, [{ field: "net", descending: true }], fields, byPos)), [2, 1, 3]);
  assert.deepEqual(pos(sortLocal(rows, [{ field: "who", descending: false }], fields, byPos)), [3, 1, 2]); // by name
  assert.deepEqual(
    pos(
      sortLocal(
        rows,
        [
          { field: "state", descending: false },
          { field: "net", descending: true },
        ],
        fields,
        byPos,
      ),
    ),
    [2, 1, 3],
  );
  assert.deepEqual(pos(sortLocal(rows, [], fields, byPos)), [1, 2, 3]);
});
