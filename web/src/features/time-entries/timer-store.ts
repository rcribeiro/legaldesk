import { useSyncExternalStore } from "react";

import type { Timer } from "./timer-api";

export type TimerState = {
  timers: Timer[];
  /** When the list was read, in the browser's clock shifted to the server's. */
  readAt: number;
  /** Server time minus browser time. */
  offset: number;
};

/**
 * The signed-in User's Timers, one copy for the whole app (the header and the Timesheet agree): the header Timer reads the list
 * and registers how to read it again, any page that changes a Timer (saving one as an entry) calls `reload`. Browser memory only,
 * for this tab's session: a handful of Timers (at most 20 per User).
 */
let current: TimerState | null = null;
let loader: (() => Promise<void>) | null = null;
const listeners = new Set<() => void>();

export const timerStore = {
  get: (): TimerState | null => current,
  set(state: TimerState | null) {
    current = state;
    listeners.forEach((l) => l());
  },
  subscribe(listener: () => void) {
    listeners.add(listener);
    return () => void listeners.delete(listener);
  },
  /** Reads the list again (no-op until the header Timer has registered its reader). */
  reload: async () => {
    await loader?.();
  },
  register(load: () => Promise<void>) {
    loader = load;
    return () => {
      if (loader === load) loader = null;
    };
  },
};

export function useTimerState(): TimerState | null {
  return useSyncExternalStore(timerStore.subscribe, timerStore.get);
}
