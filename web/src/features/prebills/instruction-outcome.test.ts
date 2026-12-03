import assert from "node:assert/strict";
import { test } from "node:test";

import { instructionFailure } from "./instruction-outcome.ts";

test("a second invoice text is named by where it is, and each 409 code says why", () => {
  assert.equal(instructionFailure(409, "text-exists", [], true), "existsMatter");
  assert.equal(instructionFailure(409, "text-exists", [], false), "existsPrebill");
  assert.equal(instructionFailure(409, "prebill-not-in-review", [], false), "notInReview");
  assert.equal(instructionFailure(409, "busy", [], true), "busy");
  assert.equal(instructionFailure(409, "stale", [], true), "stale");
  assert.equal(instructionFailure(409, undefined, [], true), "stale");
  assert.equal(instructionFailure(422, undefined, [{ code: "too-many-instructions" }], true), "tooMany");
  assert.equal(instructionFailure(500, undefined, [], true), "error");
});
