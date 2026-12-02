import { useState } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Checkbox, Field } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { professionalLabel, type ProfessionalOption, type TimeEntry } from "./api";
import { ProfessionalPicker } from "./professional-picker";
import { COLLEAGUE_SEARCH, type SharedEntry } from "./shared-api";
import { sharedMessages } from "./shared-messages";

/**
 * "Vincular a colegas…" (docs/specs/timesheet-productivity.md §3.10; LegalDesk 12 "Timesheet vinculado"): offers the entry to
 * colleagues, who are notified and answer in Lançamentos vinculados. Lists the entry's offers, and undoes a pending one.
 */
export function ShareDialog({
  entry,
  onClose,
  onShared,
}: {
  entry: TimeEntry;
  onClose: () => void;
  onShared: (text: string) => void;
}) {
  const api = useApiClient();
  const { m, format, date } = useI18n(sharedMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const offers = useApi<SharedEntry[]>(`/api/time-entries/${entry.id}/shares?r=${refresh}`);
  const [chosen, setChosen] = useState<ProfessionalOption[]>([]);
  const [syncTime, setSyncTime] = useState(true);
  const [syncNarrative, setSyncNarrative] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const describe = (r: {
    problems: { code: string; message: string; params?: Record<string, string> | null }[];
    message: string;
  }) => (r.problems.length ? r.problems.map((p) => problemText(p, pm, date, pm.endOfDay)).join(" ") : r.message);

  async function offer() {
    if (busy || chosen.length === 0) return;
    setBusy(true);
    setError(null);
    const r = await api.post<SharedEntry[]>(`/api/time-entries/${entry.id}/shares`, {
      colleagues: chosen.map((p) => ({ professionalId: p.id, syncTime, syncNarrative })),
    });
    setBusy(false);
    if (!r.ok) return setError(describe(r));
    onShared(format(m.sharedDone, { count: String(chosen.length) }));
  }

  async function withdraw(o: SharedEntry) {
    const r = await api.del(`/api/time-entries/${entry.id}/shares/${o.colleagueProfessionalId}`);
    if (!r.ok) return setError(describe(r));
    setRefresh((x) => x + 1);
  }

  const live =
    offers.status === "ok" ? offers.data.filter((o) => o.status === "Pending" || o.status === "Accepted") : [];
  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={m.shareTitle}
      description={m.shareDescription}
      closeLabel={m.close}
      tour="share-dialog"
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {m.cancel}
          </Button>
          <Button disabled={busy || chosen.length === 0} onClick={() => void offer()}>
            <Icon name="group_add" /> {m.offer}
          </Button>
        </>
      }
    >
      <Field id="share-colleague" label={m.colleague}>
        <ProfessionalPicker
          value={null}
          placeholder={m.colleagueSearch}
          searchPath={COLLEAGUE_SEARCH}
          onChange={(p) => {
            if (p && p.id !== entry.professional.id && !chosen.some((c) => c.id === p.id)) setChosen([...chosen, p]);
          }}
        />
      </Field>
      {chosen.length > 0 && (
        <ul className="flex flex-wrap gap-2" aria-label={m.colleague}>
          {chosen.map((p) => (
            <li key={p.id} className="flex items-center gap-1 rounded-full border px-3 py-1 text-sm">
              {professionalLabel(p)}
              <button
                type="button"
                aria-label={format(m.remove, { who: p.initials })}
                className="text-muted-foreground hover:text-foreground"
                onClick={() => setChosen(chosen.filter((c) => c.id !== p.id))}
              >
                <Icon name="close" size="sm" />
              </button>
            </li>
          ))}
        </ul>
      )}
      <div className="flex flex-col gap-1 text-sm">
        <label className="flex items-center gap-2">
          <Checkbox checked={syncTime} onChange={(e) => setSyncTime(e.target.checked)} />
          {m.syncTime}
        </label>
        <label className="flex items-center gap-2">
          <Checkbox checked={syncNarrative} onChange={(e) => setSyncNarrative(e.target.checked)} />
          {m.syncNarrative}
        </label>
        <p className="text-xs text-muted-foreground">{m.syncHelp}</p>
      </div>
      <section aria-label={m.offered} className="flex flex-col gap-1 text-sm">
        <h3 className="font-semibold">{m.offered}</h3>
        {live.length === 0 ? (
          <p className="text-muted-foreground">{m.noneYet}</p>
        ) : (
          <ul className="flex flex-col gap-1">
            {live.map((o) => (
              <li key={o.id} className="flex items-center gap-2">
                <span className="font-semibold">{o.colleagueInitials}</span>
                <span className="text-muted-foreground">{o.status === "Pending" ? m.pending : m.accepted}</span>
                {o.status === "Pending" && (
                  <Button variant="ghost" size="sm" className="ml-auto" onClick={() => void withdraw(o)}>
                    <Icon name="link_off" size="sm" /> {m.withdraw}
                  </Button>
                )}
              </li>
            ))}
          </ul>
        )}
      </section>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </Dialog>
  );
}
