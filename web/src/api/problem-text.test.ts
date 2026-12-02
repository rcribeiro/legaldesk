import assert from "node:assert/strict";
import { test } from "node:test";

import { problemText } from "./problem-text.ts";

const date = (iso: string) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}/${iso.slice(0, 4)}`;

test("a problem's message fills its placeholders from its params, formatting dates and instants", () => {
  const messages = { "holiday-in-closed-period": "Fechado até {date}.", "x-at": "Em {at}." };
  assert.equal(
    problemText({ code: "holiday-in-closed-period", message: "en", params: { date: "2026-11-30" } }, messages, date),
    "Fechado até 30/11/2026.",
  );
  assert.equal(
    problemText({ code: "x-at", message: "en", params: { at: "2026-12-02T12:00:00-03:00" } }, messages, date),
    "Em 02/12/2026 12:00.",
  );
  assert.equal(problemText({ code: "unknown", message: "The API's text." }, messages, date), "The API's text.");
  assert.equal(problemText({ code: "x-at", message: "en" }, messages, date), "Em {at}.");
  assert.equal(
    problemText(
      { code: "x-at", message: "en", params: { at: "2026-12-01T00:00:00-03:00" } },
      messages,
      date,
      "fim do dia",
    ),
    "Em 30/11/2026, fim do dia.",
  );
});

test("an ISO month is written month/year", () => {
  assert.equal(
    problemText({ code: "m", message: "en", params: { from: "2026-07" } }, { m: "Desde {from}." }, date),
    "Desde 07/2026.",
  );
});
