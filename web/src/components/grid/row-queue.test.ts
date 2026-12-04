import assert from "node:assert/strict";
import { test } from "node:test";

import { RowQueue } from "./row-queue.ts";

const later = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

test("a row's writes run one after the other, in the order committed, even when one fails", async () => {
  const queue = new RowQueue();
  const log: string[] = [];
  const first = queue.run("a", async () => {
    await later(20);
    log.push("a1");
    throw new Error("refused");
  });
  const second = queue.run("a", async () => {
    log.push("a2");
    return 2;
  });
  const other = queue.run("b", async () => {
    log.push("b1");
    return 1;
  });
  assert.equal(queue.busy("a"), true);
  await assert.rejects(first);
  assert.equal(await second, 2);
  assert.equal(await other, 1);
  assert.deepEqual(log, ["b1", "a1", "a2"]);
  await later(0);
  assert.equal(queue.busy("a"), false);
});
