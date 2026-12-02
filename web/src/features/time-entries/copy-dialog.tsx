import { useState } from "react";

import { useApiClient, type ApiResult } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Checkbox, Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { matterCode, type TimeEntry } from "./api";
import { copyMessages } from "./copy-messages";
import { addDays, formatDuration } from "./duration";

const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/;

/** One copy as the API answers it (docs/specs/timesheet-productivity.md §3.2): saved, or refused with its problems. */
export type CopyItem = {
  sourceId: string;
  workedOn: string;
  ok: boolean;
  /** The Matter, when copied to Matters. */
  matterId?: string | null;
  entryId: string | null;
  problems: { path: string; code: string; message: string; params?: Record<string, string> | null }[];
};
export type CopyBatch = { items: CopyItem[]; created: number };

/**
 * "Copiar para outros dias…": one date (the existing duplicate) or every business day of a range, optionally only some
 * weekdays or weekends and holidays too. The server decides which days are business days (the Professional's Office calendar),
 * saves each copy on its own and answers per day; the refused ones go to {@link CopyResults}.
 */
export function CopyEntryDialog({
  entry,
  today,
  onClose,
  onDone,
}: {
  entry: TimeEntry;
  today: string;
  onClose: () => void;
  onDone: (batch: CopyBatch) => void;
}) {
  const api = useApiClient();
  const { m, format, date } = useI18n(copyMessages);
  const { m: pm } = useI18n(problemMessages);
  const [mode, setMode] = useState<"one" | "range">("one");
  const [day, setDay] = useState(today);
  // Never a range that ends before it starts, nor one holding only the entry's own day: the week after an older entry (not
  // past today), or the six days before today for an entry of today.
  const past = entry.workedOn < today;
  const firstDay = past ? addDays(entry.workedOn, 1) : addDays(today, -6);
  const lastDay = past ? (addDays(entry.workedOn, 7) < today ? addDays(entry.workedOn, 7) : today) : addDays(today, -1);
  const [from, setFrom] = useState(firstDay);
  const [to, setTo] = useState(lastDay < firstDay ? firstDay : lastDay);
  const [weekdays, setWeekdays] = useState<number[]>([]);
  const [nonBusiness, setNonBusiness] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // One key per dialog: a retried or repeated request answers the days already copied instead of copying them again.
  const [idempotencyKey] = useState(() => crypto.randomUUID());
  const names = m.weekdayNames.split(",");

  const failure = (r: Extract<ApiResult<unknown>, { ok: false }>) =>
    r.problems.length ? r.problems.map((p) => problemText(p, pm, date, pm.endOfDay)).join(" ") : r.message;

  async function submit() {
    setError(null);
    // Time is recorded only up to today (the server refuses future days too): said here, before anything is sent.
    if ((mode === "one" ? day : to) > today) return setError(m.noFuture);
    setBusy(true);
    if (mode === "one") {
      const r = await api.post<TimeEntry>(`/api/time-entries/${entry.id}/duplicate`, { workedOn: day });
      setBusy(false);
      if (!r.ok) return setError(failure(r));
      return onDone({
        items: [{ sourceId: entry.id, workedOn: day, ok: true, entryId: r.data.id, problems: [] }],
        created: 1,
      });
    }
    const r = await api.post<CopyBatch>(
      `/api/time-entries/${entry.id}/repeat`,
      { from, to, weekdays, includeNonBusinessDays: nonBusiness },
      { "Idempotency-Key": idempotencyKey },
    );
    setBusy(false);
    if (!r.ok) return setError(failure(r));
    onDone(r.data);
  }

  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={m.copyTitle}
      description={format(m.copyDescription, {
        matter: matterCode(entry.matter),
        time: formatDuration(entry.minutes),
        date: date(entry.workedOn),
      })}
      closeLabel={m.close}
      tour="copy-dialog"
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {m.cancel}
          </Button>
          <Button disabled={busy} onClick={() => void submit()}>
            <Icon name="content_copy" /> {m.copy}
          </Button>
        </>
      }
    >
      <fieldset className="flex flex-wrap gap-4" role="radiogroup">
        <label className="flex items-center gap-2 text-sm">
          <input type="radio" name="copy-mode" checked={mode === "one"} onChange={() => setMode("one")} /> {m.oneDay}
        </label>
        <label className="flex items-center gap-2 text-sm">
          <input type="radio" name="copy-mode" checked={mode === "range"} onChange={() => setMode("range")} />{" "}
          {m.severalDays}
        </label>
      </fieldset>
      {mode === "one" ? (
        <Field id="copy-day" label={m.day}>
          <Input
            type="date"
            value={day}
            max={today}
            onChange={(e) => ISO_DATE.test(e.target.value) && setDay(e.target.value)}
          />
        </Field>
      ) : (
        <>
          <div className="flex flex-wrap gap-3">
            <Field id="copy-from" label={m.from}>
              <Input
                type="date"
                value={from}
                max={to}
                onChange={(e) => ISO_DATE.test(e.target.value) && setFrom(e.target.value)}
              />
            </Field>
            <Field id="copy-to" label={m.to}>
              <Input
                type="date"
                value={to}
                min={from}
                max={today}
                onChange={(e) => ISO_DATE.test(e.target.value) && setTo(e.target.value)}
              />
            </Field>
          </div>
          <fieldset className="flex flex-col gap-1">
            <legend className="text-sm font-semibold">{m.weekdays}</legend>
            <div className="flex flex-wrap gap-3">
              {names.map((name, i) => (
                <label key={name} className="flex items-center gap-1 text-sm">
                  <Checkbox
                    checked={weekdays.includes(i + 1)}
                    onChange={(e) =>
                      setWeekdays((all) => (e.target.checked ? [...all, i + 1] : all.filter((d) => d !== i + 1)))
                    }
                  />
                  {name}
                </label>
              ))}
            </div>
            <p className="text-xs text-muted-foreground">{m.weekdaysHint}</p>
          </fieldset>
          <label className="flex items-center gap-2 text-sm">
            <Checkbox checked={nonBusiness} onChange={(e) => setNonBusiness(e.target.checked)} />
            {m.includeNonBusinessDays}
          </label>
          <p className="text-xs text-muted-foreground">{m.businessDaysHint}</p>
        </>
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </Dialog>
  );
}

/**
 * The answer of a copy: how many were created and the refused ones, each with why and a date field to try again (the retry
 * list, docs/specs/timesheet-productivity.md §3). Trying again duplicates the same source to the chosen date.
 */
export function CopyResults({
  batch,
  onChanged,
  onClose,
}: {
  batch: CopyBatch;
  onChanged: () => void;
  onClose: () => void;
}) {
  const api = useApiClient();
  const { m, format, date, count } = useI18n(copyMessages);
  const { m: pm } = useI18n(problemMessages);
  // Future days are refused by the rule, not by a problem the User can fix: counted, not offered for retry.
  const future = (i: CopyItem) => !i.ok && i.problems.length > 0 && i.problems.every((p) => p.code === "future-date");
  const refused = batch.items.filter((i) => !i.ok && !future(i));
  const skipped = batch.items.filter(future).length;
  const [days, setDays] = useState<Record<number, string>>({});
  const [answers, setAnswers] = useState<Record<number, { ok: boolean; text: string }>>({});
  const [busy, setBusy] = useState<Record<number, boolean>>({});

  async function retry(index: number, item: CopyItem) {
    if (busy[index]) return;
    setBusy((all) => ({ ...all, [index]: true }));
    const workedOn = days[index] ?? item.workedOn;
    const r = await api.post<TimeEntry>(`/api/time-entries/${item.sourceId}/duplicate`, { workedOn });
    setAnswers((all) => ({
      ...all,
      [index]: r.ok
        ? { ok: true, text: m.retried }
        : {
            ok: false,
            text: r.problems.length
              ? r.problems.map((p) => problemText(p, pm, date, pm.endOfDay)).join(" ")
              : r.message,
          },
    }));
    setBusy((all) => ({ ...all, [index]: false }));
    if (r.ok) onChanged();
  }

  return (
    <section
      role="status"
      data-tour="copy-results"
      className="flex flex-col gap-2 rounded-lg border bg-muted p-3 text-sm"
    >
      <div className="flex items-center gap-2">
        <Icon name="content_copy" />
        <h2 className="mr-auto font-semibold">{m.resultTitle}</h2>
        <Button variant="ghost" size="icon" aria-label={m.close} title={m.close} onClick={onClose}>
          <Icon name="close" />
        </Button>
      </div>
      {batch.created > 0 ? (
        <p className="text-success">{format(m.created, { count: count(batch.created) })}</p>
      ) : (
        <p>{m.noneCreated}</p>
      )}
      {skipped > 0 && <p>{format(m.futureSkipped, { count: count(skipped) })}</p>}
      {refused.length > 0 && (
        <>
          <p>{m.refusedIntro}</p>
          <ul className="flex flex-col gap-2">
            {refused.map((item, i) => (
              <li key={`${item.sourceId}-${item.workedOn}`} className="flex flex-wrap items-end gap-2 border-t pt-2">
                <span className="min-w-40">
                  <span className="font-semibold tabular-nums">{date(item.workedOn)}</span>
                  <span className="block text-destructive">
                    {item.problems.map((p) => problemText(p, pm, date, pm.endOfDay)).join(" ")}
                  </span>
                </span>
                {answers[i]?.ok ? (
                  <span className="text-success">{answers[i].text}</span>
                ) : (
                  <>
                    <Field id={`retry-${i}`} label={format(m.retryDay, { date: date(item.workedOn) })}>
                      <Input
                        type="date"
                        value={days[i] ?? item.workedOn}
                        onChange={(e) =>
                          ISO_DATE.test(e.target.value) && setDays((all) => ({ ...all, [i]: e.target.value }))
                        }
                      />
                    </Field>
                    <Button size="sm" variant="outline" disabled={!!busy[i]} onClick={() => void retry(i, item)}>
                      <Icon name="refresh" size="sm" /> {m.retry}
                    </Button>
                    {answers[i] && <span className="text-destructive">{answers[i].text}</span>}
                  </>
                )}
              </li>
            ))}
          </ul>
        </>
      )}
    </section>
  );
}
