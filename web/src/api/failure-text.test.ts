import assert from "node:assert/strict";
import { test } from "node:test";

import { failureText, onFields } from "./failure-text.ts";

const words = { conflict: "Alterado por outra pessoa.", attention: "Alguns campos precisam de atenção." };
const describe = (p: { code: string; message: string }) =>
  p.code === "holiday-in-closed-period" ? "Fechado pelo corte." : p.message;

test("a refusal on no field the page shows says why, in the User's language", () => {
  const result = {
    status: 422,
    message: "Some fields need attention.",
    problems: [{ path: "date", code: "holiday-in-closed-period", message: "Closed.", params: { date: "2026-11-04" } }],
  };
  assert.equal(failureText(result, describe, words), "Fechado pelo corte.");
  assert.equal(failureText(result, describe, words, onFields("date")), words.attention);
});

test("problems shown next to their fields keep the generic banner; the others are added; a 409 is a conflict", () => {
  const problems = [
    { path: "name", code: "required", message: "Name it." },
    { path: "coverage[2].fromMonth", code: "x", message: "Overlap." },
    { path: "coverage", code: "y", message: "Uncovered." },
  ];
  const shown = onFields("name", "coverage[");
  assert.equal(
    failureText({ status: 422, message: "", problems }, describe, words, shown),
    `${words.attention} Uncovered.`,
  );
  assert.equal(failureText({ status: 409, message: "", problems: [] }, describe, words), words.conflict);
  assert.equal(failureText({ status: 500, message: "HTTP 500", problems: [] }, describe, words), "HTTP 500");
});
