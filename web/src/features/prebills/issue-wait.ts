/**
 * What the screens say about an issue that hasn't ended (docs/specs/invoices.md §3.4.5, eyeball test of 2026-12-05): *Na fila desde
 * 16:11* while no worker took it, *Emitindo* only once one did, and a warning when it waits because nobody visits the queue (the
 * worker's heartbeat is old: ask the administrator) or for longer than {@link BUSY_AFTER_MS} while the worker is up (busy). Times are
 * the server's, so a browser's wrong clock changes nothing.
 */
export type WorkerSeen = { now: string; seenAt: string | null; responding: boolean };

export type IssueWait =
  { status: "running" } | { status: "queued"; since: string; warning: null | "silent" | "busy"; seenAt: string | null };

/** A queued issue this old, with the worker up, is said to wait for a free slot. */
export const BUSY_AFTER_MS = 2 * 60_000;

export function issueWait(state: string, queuedAt: string, worker: WorkerSeen | null | undefined): IssueWait | null {
  if (state === "Running") return { status: "running" };
  if (state !== "Queued") return null;
  const warning = !worker
    ? null
    : !worker.responding
      ? "silent"
      : Date.parse(worker.now) - Date.parse(queuedAt) > BUSY_AFTER_MS
        ? "busy"
        : null;
  return { status: "queued", since: queuedAt, warning, seenAt: worker?.seenAt ?? null };
}
