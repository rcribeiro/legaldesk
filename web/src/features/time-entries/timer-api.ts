/** A Timer as /api/timers answers it (docs/specs/timesheet-productivity.md §3.1). */
export type Timer = {
  id: string;
  version: number;
  professionalId: string;
  matterId: string | null;
  activityTypeId: string | null;
  narrative: string | null;
  note: string | null;
  title: string | null;
  workedOn: string;
  /** Seconds counted up to the list's `now`. */
  elapsedSeconds: number;
  runningSince: string | null;
  createdAt: string;
};

export type TimerList = { now: string; timers: Timer[] };

/** A running Timer shows a warning after this many hours (the server never stops one). */
export const TIMER_WARN_AFTER_HOURS = 10;

/** The most a Timer counts: a day. */
export const MAX_SECONDS = 86_400;

/** Seconds counted at the browser's `nowMs`, from a list read when the server said `listNow` and the browser `readAtMs`. */
export function elapsedAt(timer: Timer, readAtMs: number, nowMs: number): number {
  const extra = timer.runningSince ? Math.max(0, Math.floor((nowMs - readAtMs) / 1000)) : 0;
  return Math.min(MAX_SECONDS, timer.elapsedSeconds + extra);
}

/** h:mm:ss for the header (the entry rounds to whole minutes and then to the Billing Increment). */
export function clock(seconds: number): string {
  const s = Math.max(0, Math.floor(seconds));
  return `${Math.floor(s / 3600)}:${String(Math.floor((s % 3600) / 60)).padStart(2, "0")}:${String(s % 60).padStart(2, "0")}`;
}

/** Whole minutes for the entry: a started minute counts, as the server's save does. */
export const minutesOf = (seconds: number) => Math.ceil(seconds / 60);
