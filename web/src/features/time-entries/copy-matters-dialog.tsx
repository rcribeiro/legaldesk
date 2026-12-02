import { useState } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Checkbox, Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { NO_CODES, type EntryCodeValues } from "@/features/ebilling/api";
import { useI18n } from "@/i18n/i18n";

import { matterCode, type PickedMatter, type TimeEntry } from "./api";
import type { CopyBatch } from "./copy-dialog";
import { copyMessages } from "./copy-messages";
import { formatDuration, parseDuration, roundUp } from "./duration";
import { EbillingFields } from "./ebilling-fields";
import { MatterPicker } from "./matter-picker";

/** At most this many Matters at once (TimeEntryBatches.MaxMatters on the server). */
const MAX_MATTERS = 50;

type Row = {
  key: number;
  matter: PickedMatter | null;
  time: string;
  narrative: string;
  codes: EntryCodeValues;
  error?: string;
};

/**
 * "Copiar para outros casos…" (docs/specs/timesheet-productivity.md §3.4; LegalDesk 12 "Replicar"): one entry to several Matters,
 * each row with its own time, narrative and the Matter's e-billing codes. The dialog is its own retry list: copied rows leave it,
 * refused ones stay with the reason, to fix and copy again.
 */
export function CopyMattersDialog({
  entry,
  incrementMinutes,
  onClose,
  onCopied,
}: {
  entry: TimeEntry;
  incrementMinutes: number;
  onClose: () => void;
  onCopied: (batch: CopyBatch) => void;
}) {
  const api = useApiClient();
  const { m, format, date } = useI18n(copyMessages);
  const { m: pm } = useI18n(problemMessages);
  const [rows, setRows] = useState<Row[]>([
    { key: 0, matter: null, time: formatDuration(entry.minutes), narrative: "", codes: NO_CODES },
  ]);
  const [next, setNext] = useState(1);
  const [split, setSplit] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // Matters this dialog already copied to: a retry of the refused rows keeps each row's share of the original split.
  const [copied, setCopied] = useState(0);
  // One key per dialog: a retried or repeated request answers the copies already saved instead of copying again.
  const [idempotencyKey] = useState(() => crypto.randomUUID());
  // Split evenly: the entry's time over the Matters to copy to (chosen rows plus those already copied), each rounded up to the
  // Billing Increment (so the total may grow a little). Empty rows don't count.
  const parts = copied + Math.max(1, rows.filter((r) => r.matter).length);
  const share = roundUp(Math.ceil(entry.minutes / parts), incrementMinutes);
  const change = (key: number, patch: Partial<Row>) =>
    setRows((all) => all.map((r) => (r.key === key ? { ...r, ...patch, error: undefined } : r)));

  async function submit() {
    setError(null);
    const chosen = rows.filter((r) => r.matter);
    if (chosen.length === 0) return setError(m.mattersRequired);
    setBusy(true);
    const r = await api.post<CopyBatch>(
      `/api/time-entries/${entry.id}/copy-to-matters`,
      {
        items: chosen.map((row) => ({
          matterId: row.matter!.id,
          minutes: split ? share : (parseDuration(row.time) ?? undefined),
          narrative: row.narrative.trim() || undefined,
          ebilling: row.codes.phase || row.codes.task || row.codes.activity ? row.codes : undefined,
        })),
      },
      { "Idempotency-Key": idempotencyKey },
    );
    setBusy(false);
    if (!r.ok)
      return setError(
        r.problems.length ? r.problems.map((p) => problemText(p, pm, date, pm.endOfDay)).join(" ") : r.message,
      );
    const byMatter = new Map(r.data.items.map((i) => [i.matterId, i]));
    const left = chosen
      .filter((row) => !byMatter.get(row.matter!.id)?.ok)
      .map((row) => ({
        ...row,
        error: (byMatter.get(row.matter!.id)?.problems ?? [])
          .map((p) => problemText(p, pm, date, pm.endOfDay))
          .join(" "),
      }));
    onCopied(r.data);
    setCopied((n) => n + chosen.length - left.length);
    if (left.length === 0) return onClose();
    setRows(left);
    setError(m.mattersStay);
  }

  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={m.mattersTitle}
      description={format(m.mattersDescription, {
        time: formatDuration(entry.minutes),
        date: date(entry.workedOn),
        activity: entry.activityType.name,
      })}
      closeLabel={m.close}
      tour="copy-matters-dialog"
      className="max-w-3xl"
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
      <label className="flex items-center gap-2 text-sm">
        <Checkbox checked={split} onChange={(e) => setSplit(e.target.checked)} />
        {m.splitTime}
      </label>
      {split && (
        <p className="text-xs text-muted-foreground">
          {format(m.splitHint, {
            original: formatDuration(entry.minutes),
            time: formatDuration(share),
            total: formatDuration(share * parts),
          })}
          {copied > 0 && <> {format(m.splitCopiedHint, { count: String(copied) })}</>}
        </p>
      )}
      <ol className="flex flex-col gap-3">
        {rows.map((row, i) => (
          <li key={row.key} className="grid gap-2 rounded-md border p-3 sm:grid-cols-6">
            <Field
              id={`copy-matter-${row.key}`}
              label={`${i + 1}. ${m.rowMatter}`}
              className="sm:col-span-3"
              error={row.error}
            >
              <MatterPicker
                value={row.matter}
                forTime={{ professionalId: entry.professional.id, workedOn: entry.workedOn }}
                onChange={(matter) => change(row.key, { matter, codes: NO_CODES })}
              />
            </Field>
            <Field id={`copy-time-${row.key}`} label={m.rowTime} className="sm:col-span-1">
              <Input
                value={split ? formatDuration(share) : row.time}
                disabled={split}
                onChange={(e) => change(row.key, { time: e.target.value })}
              />
            </Field>
            <div className="flex items-end justify-end sm:col-span-2">
              <Button
                variant="ghost"
                size="sm"
                disabled={rows.length === 1}
                onClick={() => setRows((all) => all.filter((r) => r.key !== row.key))}
              >
                <Icon name="close" size="sm" />{" "}
                {format(m.removeMatter, { matter: row.matter ? matterCode(row.matter) : String(i + 1) })}
              </Button>
            </div>
            <Field
              id={`copy-narrative-${row.key}`}
              label={m.rowNarrative}
              help={m.rowNarrativeHint}
              className="sm:col-span-6"
            >
              <Input
                value={row.narrative}
                maxLength={4000}
                onChange={(e) => change(row.key, { narrative: e.target.value })}
              />
            </Field>
            <EbillingFields
              matterId={row.matter?.id ?? null}
              value={row.codes}
              onChange={(codes) => change(row.key, { codes })}
              errors={{}}
            />
          </li>
        ))}
      </ol>
      <div>
        <Button
          variant="outline"
          size="sm"
          disabled={rows.length >= MAX_MATTERS}
          onClick={() => {
            setRows((all) => [
              ...all,
              { key: next, matter: null, time: formatDuration(entry.minutes), narrative: "", codes: NO_CODES },
            ]);
            setNext((n) => n + 1);
          }}
        >
          <Icon name="add" size="sm" /> {m.addMatter}
        </Button>
      </div>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </Dialog>
  );
}
