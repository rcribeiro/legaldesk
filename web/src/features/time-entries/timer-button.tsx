import { Popover } from "radix-ui";
import { lazy, Suspense, useCallback, useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router";

import { useApiClient, type ApiResult } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { usePreferences } from "@/shell/preferences-context";

import { clock, elapsedAt, type Timer, type TimerList } from "./timer-api";
import { timerButtonMessages } from "./timer-messages";
import { timerStore, useTimerState, type TimerState } from "./timer-store";

// The menu and the idle dialog load on first use, so the header stays within the entry bundle budget.
const TimerPanel = lazy(() => import("./timer-panel").then((m) => ({ default: m.TimerPanel })));
const IdleDialog = lazy(() => import("./timer-idle-dialog").then((m) => ({ default: m.IdleDialog })));

/** How often the list is read again while the page is visible (the server counts; this catches other tabs and devices). */
const RESYNC_MS = 60_000;
/** Activity is shared with the app's other tabs at most this often. */
const SHARE_MS = 15_000;
/** User Preferences (docs/specs/timesheet-productivity.md §3.1): ask about Idle Time, and after how many minutes. */
export const IDLE_ASK = "timers.idle-ask";
export const IDLE_MINUTES = "timers.idle-minutes";

export type { TimerState };

/** How long a confirmation under the header button stays. */
const NOTICE_MS = 4_000;

/** Typing in a field: the Alt+Shift shortcuts stay out of the way (Alt+Shift+letter types characters on some layouts). */
const typing = (target: EventTarget | null) =>
  target instanceof HTMLElement && (target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName));

/**
 * The header Timer (docs/specs/timesheet-productivity.md §3.1): the running Timer's time, ticking from the server's count, and a
 * menu of the User's Timers. Alt+Shift+T starts or pauses the last Timer (creating one when there is none); Alt+Shift+S saves
 * the running one as a time entry. Idle Time: after the chosen minutes without keyboard, mouse or touch in any of the app's tabs,
 * returning to a running Timer asks what to do with the time away. Shown only to Users with a Professional.
 */
export function TimerButton({ enabled }: { enabled: boolean }) {
  const api = useApiClient();
  const navigate = useNavigate();
  const { m, format, time } = useI18n(timerButtonMessages);
  const preferences = usePreferences();
  const state = useTimerState();
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [open, setOpen] = useState(false);
  const [idle, setIdle] = useState<{ timer: Timer; from: string } | null>(null);
  // The browser's clock, shifted to the server's, as of the last tick: the display reads it, never Date.now() while rendering.
  const [nowMs, setNowMs] = useState(0);
  const lastActivity = useRef(0);

  const load = useCallback(async () => {
    const r = await api.get<TimerList>("/api/timers");
    if (!r.ok) return;
    const now = Date.now();
    const offset = Date.parse(r.data.now) - now;
    timerStore.set({ timers: r.data.timers, readAt: now + offset, offset });
    setNowMs(now + offset);
  }, [api]);
  useEffect(() => (enabled ? timerStore.register(load) : undefined), [enabled, load]);
  useEffect(() => {
    if (!notice) return;
    const t = window.setTimeout(() => setNotice(null), NOTICE_MS);
    return () => window.clearTimeout(t);
  }, [notice]);

  const running = state?.timers.find((t) => t.runningSince) ?? null;
  const shown = (t: Timer) => (state ? elapsedAt(t, state.readAt, Math.max(nowMs, state.readAt)) : t.elapsedSeconds);

  // Read on load, when the page comes back and once a minute while it is visible (a Timer started in another tab or device);
  // tick every second only while a Timer runs.
  useEffect(() => {
    if (!enabled) return;
    const back = () => {
      if (document.visibilityState === "visible") void load();
    };
    back();
    document.addEventListener("visibilitychange", back);
    const resync = window.setInterval(back, RESYNC_MS);
    return () => {
      document.removeEventListener("visibilitychange", back);
      window.clearInterval(resync);
    };
  }, [enabled, load]);
  useEffect(() => {
    if (!running) return;
    const offset = state?.offset ?? 0;
    const second = window.setInterval(() => setNowMs(Date.now() + offset), 1000);
    return () => window.clearInterval(second);
  }, [running, state?.offset]);

  /** What a refused action means to the User: changed elsewhere, gone, the limit, or the API's reason. */
  const refusal = useCallback(
    (r: Extract<ApiResult<unknown>, { ok: false }>) =>
      r.status === 409
        ? m.conflict
        : r.status === 404
          ? m.gone
          : r.problems.some((p) => p.code === "too-many-timers")
            ? m.tooMany
            : format(m.failed, { reason: r.problems[0]?.message ?? r.message }),
    [m, format],
  );

  /** One action at a time; every one confirms or explains under the button, and the list is read again either way. */
  const act = useCallback(
    async (path: string, body: unknown = {}, done?: string): Promise<boolean> => {
      if (busy) return false;
      setBusy(true);
      const r = await api.post(path, body);
      await load();
      setBusy(false);
      setNotice(r.ok ? (done ? { kind: "ok", text: done } : null) : { kind: "error", text: refusal(r) });
      return r.ok;
    },
    [api, load, busy, refusal],
  );

  const remove = useCallback(
    async (t: Timer): Promise<boolean> => {
      if (busy) return false;
      setBusy(true);
      const r = await api.del(`/api/timers/${t.id}?version=${t.version}`);
      await load();
      setBusy(false);
      if (!r.ok) setNotice({ kind: "error", text: refusal(r) });
      return r.ok;
    },
    [api, load, busy, refusal],
  );

  // Keyboard shortcuts.
  useEffect(() => {
    if (!enabled) return;
    const onKey = (e: KeyboardEvent) => {
      if (!e.altKey || !e.shiftKey || e.ctrlKey || e.metaKey || e.repeat || typing(e.target)) return;
      const key = e.code;
      if (key !== "KeyT" && key !== "KeyS") return;
      e.preventDefault();
      const timers = state?.timers ?? [];
      const current = timers.find((t) => t.runningSince) ?? null;
      const last = current ?? [...timers].sort((a, b) => b.createdAt.localeCompare(a.createdAt))[0] ?? null;
      if (key === "KeyS") {
        if (last) navigate(`/time-entries/new?timer=${last.id}`);
        return;
      }
      if (current) void act(`/api/timers/${current.id}/pause`, {}, m.paused);
      else if (last) void act(`/api/timers/${last.id}/start`, {}, m.started);
      else void act("/api/timers", { start: true }, m.started);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [enabled, state, act, navigate, m.paused, m.started]);

  // Idle Time: the last activity in any tab of the app; coming back after the threshold with a Timer running asks.
  const ask = preferences.values[IDLE_ASK] !== "false";
  const thresholdMs = Math.min(120, Math.max(5, Number(preferences.values[IDLE_MINUTES]) || 10)) * 60_000;
  useEffect(() => {
    if (!enabled || !ask) return;
    if (lastActivity.current === 0) lastActivity.current = Date.now();
    let channel: BroadcastChannel | null = null;
    try {
      channel = new BroadcastChannel("legaldesk-activity");
      channel.onmessage = (e: MessageEvent<number>) => {
        if (typeof e.data === "number") lastActivity.current = Math.max(lastActivity.current, e.data);
      };
    } catch {
      channel = null; // no BroadcastChannel: this tab's activity only
    }
    let shared = 0;
    const onActivity = () => {
      const now = Date.now();
      const gap = now - lastActivity.current;
      const current = state?.timers.find((t) => t.runningSince);
      if (gap > thresholdMs && current && !idle) {
        const from = Math.max(lastActivity.current, Date.parse(current.runningSince!) - (state?.offset ?? 0));
        setIdle({ timer: current, from: new Date(from + (state?.offset ?? 0)).toISOString() });
      }
      lastActivity.current = now;
      if (now - shared > SHARE_MS) {
        shared = now;
        channel?.postMessage(now);
      }
    };
    const events = ["keydown", "pointerdown", "pointermove", "wheel", "touchstart"] as const;
    events.forEach((e) => window.addEventListener(e, onActivity, { passive: true }));
    return () => {
      events.forEach((e) => window.removeEventListener(e, onActivity));
      channel?.close();
    };
  }, [enabled, ask, thresholdMs, state, idle]);

  if (!enabled) return null;
  // The accessible name says since when, not the ticking time (a screen reader would hear it change every second).
  const label = running ? format(m.running, { since: time(running.runningSince!) }) : m.none;
  return (
    <>
      <Popover.Root open={open} onOpenChange={setOpen}>
        <Popover.Trigger asChild>
          <Button
            variant="header"
            className="h-[50px] gap-1 px-3"
            aria-label={label}
            title={label}
            data-tour="timer-button"
          >
            <Icon name={running ? "timer" : "timer_off"} size="lg" />
            {running && <span className="text-sm tabular-nums">{clock(shown(running))}</span>}
          </Button>
        </Popover.Trigger>
        <Popover.Portal>
          <Popover.Content
            align="end"
            sideOffset={0}
            aria-label={m.timers}
            className="z-50 w-80 rounded-b-lg border bg-card p-3 text-sm text-card-foreground shadow-[var(--ds-elevation-sm)]"
          >
            {open && (
              <Suspense fallback={null}>
                <TimerPanel
                  state={state}
                  elapsed={shown}
                  busy={busy}
                  onAct={act}
                  onRemove={remove}
                  onSave={(t) => {
                    setOpen(false);
                    navigate(`/time-entries/new?timer=${t.id}`);
                  }}
                />
              </Suspense>
            )}
          </Popover.Content>
        </Popover.Portal>
      </Popover.Root>
      <div aria-live="polite" className="pointer-events-none fixed top-[54px] right-4 z-50 max-w-xs">
        {notice && (
          <p
            role={notice.kind === "error" ? "alert" : "status"}
            className={`rounded-md border bg-card px-3 py-2 text-sm shadow-[var(--ds-elevation-sm)] ${notice.kind === "error" ? "text-destructive" : "text-foreground"}`}
          >
            {notice.text}
          </p>
        )}
      </div>
      {idle && (
        <Suspense fallback={null}>
          <IdleDialog
            timer={idle.timer}
            idleFrom={idle.from}
            onAnswer={async (answer) => {
              const id = idle.timer.id;
              setIdle(null);
              if (answer === "discard")
                await act(`/api/timers/${id}/discard-idle`, { idleFrom: idle.from }, m.idleDiscarded);
              if (answer === "split") await act(`/api/timers/${id}/split-idle`, { idleFrom: idle.from }, m.idleSplit);
            }}
          />
        </Suspense>
      )}
    </>
  );
}
