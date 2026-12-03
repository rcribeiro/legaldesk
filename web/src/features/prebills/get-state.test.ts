import assert from "node:assert/strict";
import { test } from "node:test";

import { answerFor, type GetState } from "./get-state.ts";

test("an answer counts only for the request it answers", () => {
  const filtered: GetState<{ mine: number }> = {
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
  assert.equal(answerFor({ status: "error", httpStatus: 500 }, "/api/prebills"), null);
});
