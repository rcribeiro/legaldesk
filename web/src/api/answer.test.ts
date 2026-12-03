import assert from "node:assert/strict";
import { test } from "node:test";

import { answerFor, type Answered } from "./answer.ts";

test("an answer counts only for the request it answers", () => {
  const filtered: Answered<{ mine: number }> = {
    status: "ok",
    data: { mine: 1 },
    path: "/api/prebills?tab=mine-to-review&clientId=c1",
    version: 0,
  };
  // The filter was cleared: the filtered answer is still on screen while the unfiltered request loads.
  assert.equal(answerFor(filtered, "/api/prebills?tab=mine-to-review"), null);
  assert.deepEqual(answerFor(filtered, "/api/prebills?tab=mine-to-review&clientId=c1"), { mine: 1 });
  // A reload asks the same path again: the answer from before it isn't the reload's.
  assert.equal(answerFor(filtered, "/api/prebills?tab=mine-to-review&clientId=c1", 1), null);
  assert.equal(answerFor({ status: "loading" }, "/api/prebills"), null);
  assert.equal(answerFor({ status: "error" }, "/api/prebills"), null);
});

test("useApi's answers have no version: the path alone (which carries its reload) decides", () => {
  const issues: Answered<{ open: number }> = {
    status: "ok",
    data: { open: 3 },
    path: "/api/billing-issues?state=Open&r=0",
  };
  assert.deepEqual(answerFor(issues, "/api/billing-issues?state=Open&r=0"), { open: 3 });
  assert.equal(answerFor(issues, "/api/billing-issues?r=0"), null);
  assert.equal(answerFor(issues, "/api/billing-issues?state=Open&r=1"), null);
});
