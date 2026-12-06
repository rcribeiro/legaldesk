import assert from "node:assert/strict";
import { test } from "node:test";

import { issueWait, type IssueWait } from "./issue-wait.ts";

const at = "2026-12-05T16:11:35Z";
const warning = (w: IssueWait | null) => (w?.status === "queued" ? w.warning : undefined);

test("a queued issue says since when, and warns when no worker visits the queue or it waits long", () => {
  assert.deepEqual(issueWait("Running", at, null), { status: "running" });
  assert.equal(issueWait("Done", at, null), null);
  const up = { now: "2026-12-05T16:12:00Z", seenAt: "2026-12-05T16:11:50Z", responding: true };
  assert.deepEqual(issueWait("Queued", at, up), { status: "queued", since: at, warning: null, seenAt: up.seenAt });
  const silent = { now: "2026-12-05T16:12:00Z", seenAt: "2026-12-05T09:04:00Z", responding: false };
  assert.equal(warning(issueWait("Queued", at, silent)), "silent");
  const late = { now: "2026-12-05T16:14:00Z", seenAt: "2026-12-05T16:13:55Z", responding: true };
  assert.equal(warning(issueWait("Queued", at, late)), "busy");
});
