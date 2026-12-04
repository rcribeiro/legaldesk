import assert from "node:assert/strict";
import { test } from "node:test";

import { forgetMyProfessional, loadMyProfessional, MY_PROFESSIONAL_FAILED } from "./my-professional.ts";

type Answer = { ok: true; data: unknown } | { ok: false; status: number; message: string; problems: [] };
const getter = (answers: Answer[]) => {
  let calls = 0;
  const get = (<T>() => Promise.resolve(answers[Math.min(calls++, answers.length - 1)] as never as T)) as never;
  return { get, calls: () => calls };
};
const fail = (status: number): Answer => ({ ok: false, status, message: "", problems: [] });

test("a 404 is 'no Professional', kept for the next page", async () => {
  forgetMyProfessional();
  const api = getter([fail(404)]);
  assert.equal(await loadMyProfessional(api.get, "demo", "a"), null);
  assert.equal(await loadMyProfessional(api.get, "demo", "a"), null);
  assert.equal(api.calls(), 1);
});

test("a network error or 5xx is a failure, never 'no Professional', and is asked again", async () => {
  for (const status of [0, 500, 503]) {
    forgetMyProfessional();
    const api = getter([fail(status), { ok: true, data: { id: "p1" } }]);
    assert.equal(await loadMyProfessional(api.get, "demo", "b"), MY_PROFESSIONAL_FAILED);
    assert.deepEqual(await loadMyProfessional(api.get, "demo", "b"), { id: "p1" });
    assert.equal(api.calls(), 2);
  }
});
