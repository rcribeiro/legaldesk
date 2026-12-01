import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { clock, TIMER_WARN_AFTER_HOURS, type Timer } from "./timer-api";
import { timerMessages } from "./timer-panel-messages";
import type { TimerState } from "./timer-button";

/** The User's Timers in the header menu: start or pause, save as a time entry, delete, and a new one. Loaded on first open. */
export function TimerPanel({
  state,
  elapsed,
  onAct,
  onChanged,
  onSave,
}: {
  state: TimerState | null;
  elapsed: (t: Timer) => number;
  onAct: (path: string, body?: unknown) => Promise<void>;
  onChanged: () => Promise<void>;
  onSave: (t: Timer) => void;
}) {
  const api = useApiClient();
  const { m, format, date } = useI18n(timerMessages);
  const { confirm, dialog } = useConfirm();
  const [title, setTitle] = useState("");
  const [error, setError] = useState<string | null>(null);
  const timers = state?.timers ?? [];
  const name = (t: Timer) => t.title ?? t.narrative?.slice(0, 40) ?? format(m.untitled, { date: date(t.workedOn) });
  const long = (t: Timer) => !!t.runningSince && elapsed(t) > TIMER_WARN_AFTER_HOURS * 3600;

  async function create() {
    setError(null);
    const r = await api.post("/api/timers", { title: title.trim() || null, start: true });
    if (!r.ok) return setError(r.problems.some((p) => p.code === "too-many-timers") ? m.tooMany : r.message);
    setTitle("");
    await onChanged();
  }

  async function remove(t: Timer) {
    const ok = await confirm({
      title: format(m.confirmRemove, { name: name(t) }),
      description: m.removeBody,
      confirmLabel: m.remove,
      destructive: true,
    });
    if (!ok) return;
    await api.del(`/api/timers/${t.id}?version=${t.version}`);
    await onChanged();
  }

  return (
    <div className="flex flex-col gap-2" data-tour="timer-panel">
      <h2 className="font-semibold">{m.timers}</h2>
      {timers.length === 0 && <p className="text-muted-foreground">{m.empty}</p>}
      <ul className="flex flex-col gap-1">
        {timers.map((t) => (
          <li key={t.id} className="flex items-center gap-2 rounded-md border p-2">
            <Button
              size="icon"
              variant={t.runningSince ? "default" : "outline"}
              aria-label={format(t.runningSince ? m.pause : m.start, { name: name(t) })}
              title={format(t.runningSince ? m.pause : m.start, { name: name(t) })}
              onClick={() => void onAct(`/api/timers/${t.id}/${t.runningSince ? "pause" : "start"}`)}
            >
              <Icon name={t.runningSince ? "pause" : "play_arrow"} />
            </Button>
            <span className="min-w-0 flex-1">
              <span className="block truncate">{name(t)}</span>
              <span className="text-xs text-muted-foreground tabular-nums">{clock(elapsed(t))}</span>
              {long(t) && (
                <span role="note" className="block text-xs text-destructive">
                  {format(m.longRun, { hours: String(TIMER_WARN_AFTER_HOURS) })}
                </span>
              )}
            </span>
            <Button size="icon" variant="ghost" aria-label={m.save} title={m.save} onClick={() => onSave(t)}>
              <Icon name="more_time" />
            </Button>
            <Button size="icon" variant="ghost" aria-label={m.remove} title={m.remove} onClick={() => void remove(t)}>
              <Icon name="delete" />
            </Button>
          </li>
        ))}
      </ul>
      <form
        className="flex gap-2"
        onSubmit={(e) => {
          e.preventDefault();
          void create();
        }}
      >
        <Input
          aria-label={m.label}
          placeholder={m.label}
          maxLength={100}
          value={title}
          onChange={(e) => setTitle(e.target.value)}
        />
        <Button type="submit" variant="outline">
          <Icon name="timer" /> {m.newTimer}
        </Button>
      </form>
      {error && (
        <p role="alert" className="text-destructive">
          {error}
        </p>
      )}
      <p className="text-xs text-muted-foreground">{m.shortcuts}</p>
      {dialog}
    </div>
  );
}
