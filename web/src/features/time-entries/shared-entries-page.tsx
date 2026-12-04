import { useState } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { EmptyState, ListError, SkeletonRows, StatusTabs } from "@/components/list/list-controls";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Checkbox, Field, Input, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { PageUnavailable } from "@/components/page-unavailable";
import { useMyProfessional } from "@/shell/use-my-professional";
import { useApi } from "@/useApi";

import { matterCode } from "./api";
import { formatDuration, parseDuration } from "./duration";
import { MAX_BULK, SHARED_STATUSES, type SharedEntry, type SharedInbox, type SharedStatus } from "./shared-api";
import { sharedMessages } from "./shared-messages";

type Problemish = {
  problems: { code: string; message: string; params?: Record<string, string> | null }[];
  message: string;
};

/**
 * Tempo › Lançamentos vinculados (docs/specs/timesheet-productivity.md §3.10): the time entries colleagues shared with the User,
 * by status with counts, newest first, a page at a time. Pending ones are accepted as they are (one or many), changed and
 * accepted, or rejected with a reason.
 */
export function SharedEntriesPage() {
  const { m } = useI18n(sharedMessages);
  const [status, setStatus] = useState<SharedStatus>("Pending");
  const [refresh, setRefresh] = useState(0);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  // The inbox is the signed-in User's Professional's: a User who is none is told so, never shown a 404.
  const me = useMyProfessional();
  const first = useApi<SharedInbox>(
    me && me !== "failed" ? `/api/shared-entries?status=${status}&pageSize=50&r=${refresh}` : null,
  );
  const label: Record<SharedStatus, string> = {
    Pending: m.pending,
    Accepted: m.accepted,
    Rejected: m.rejected,
    Withdrawn: m.withdrawn,
  };
  const counts = first.status === "ok" ? first.data.counts : {};

  if (me === null) return <PageUnavailable reason="no-professional" />;
  // A failed question is a failure, never "not a Professional".
  if (me === "failed") return <PageUnavailable reason="failed" />;

  return (
    <section className="flex flex-col gap-4" aria-labelledby="shared-heading">
      <h1 id="shared-heading" className="text-xl font-semibold">
        {m.title}
      </h1>
      <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}
      <StatusTabs
        tabs={SHARED_STATUSES.map((s) => ({ value: s, label: label[s], count: counts[s] ?? 0 }))}
        value={status}
        onChange={(v) => {
          setBanner(null);
          setStatus(v as SharedStatus);
        }}
      />
      {first.status === "error" && (
        <ListError message={first.message} problems={first.problems} onClear={() => setRefresh((x) => x + 1)} />
      )}
      {first.status === "loading" && (
        <Table>
          <tbody>
            <SkeletonRows columns={6} />
          </tbody>
        </Table>
      )}
      {first.status === "ok" &&
        (first.data.items.length === 0 ? (
          <EmptyState icon="link" title={m.empty} body={m.emptyBody} />
        ) : (
          <InboxList
            key={`${status}-${refresh}`}
            first={first.data}
            status={status}
            onAnswered={(text, kind = "ok") => {
              setBanner({ kind, text });
              setRefresh((x) => x + 1);
            }}
          />
        ))}
    </section>
  );
}

function InboxList({
  first,
  status,
  onAnswered,
}: {
  first: SharedInbox;
  status: SharedStatus;
  onAnswered: (text: string, kind?: "ok" | "error") => void;
}) {
  const api = useApiClient();
  const { m, format, date } = useI18n(sharedMessages);
  const { m: pm } = useI18n(problemMessages);
  const [more, setMore] = useState<SharedEntry[]>([]);
  const [next, setNext] = useState(first.next);
  const [selected, setSelected] = useState<string[]>([]);
  const [rowErrors, setRowErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const [editing, setEditing] = useState<SharedEntry | null>(null);
  const [rejecting, setRejecting] = useState<SharedEntry | null>(null);
  const items = [...first.items, ...more];
  const pending = status === "Pending";
  const describe = (r: Problemish) =>
    r.problems.length ? r.problems.map((p) => problemText(p, pm, date, pm.endOfDay)).join(" ") : r.message;

  async function loadMore() {
    if (!next) return;
    const r = await api.get<SharedInbox>(
      `/api/shared-entries?status=${status}&pageSize=50&after=${encodeURIComponent(next)}`,
    );
    if (!r.ok) return;
    setMore((x) => [...x, ...r.data.items]);
    setNext(r.data.next);
  }

  async function accept(o: SharedEntry, edits?: { minutes?: number; narrative?: string }) {
    setBusy(true);
    const r = await api.post<SharedEntry>(`/api/shared-entries/${o.id}/accept`, { version: o.version, edits });
    setBusy(false);
    if (!r.ok) return setRowErrors((e) => ({ ...e, [o.id]: describe(r) }));
    setEditing(null);
    onAnswered(m.acceptedDone);
  }

  async function acceptSelected() {
    const chosen = items.filter((o) => selected.includes(o.id)).slice(0, MAX_BULK);
    setBusy(true);
    const r = await api.post<{ id: string; ok: boolean; code: string | null }[]>("/api/shared-entries/accept", {
      items: chosen.map((o) => ({ id: o.id, version: o.version })),
    });
    setBusy(false);
    if (!r.ok) return onAnswered(describe(r), "error");
    const failed = r.data.filter((a) => !a.ok);
    if (failed.length === 0) return onAnswered(format(m.acceptedMany, { ok: String(r.data.length), failed: "0" }));
    setRowErrors(
      Object.fromEntries(failed.map((a) => [a.id, a.code ? ((pm as Record<string, string>)[a.code] ?? a.code) : ""])),
    );
    setSelected(failed.map((a) => a.id));
    onAnswered(
      format(m.acceptedMany, { ok: String(r.data.length - failed.length), failed: String(failed.length) }),
      "error",
    );
  }

  async function reject(o: SharedEntry, note: string) {
    setBusy(true);
    const r = await api.post<SharedEntry>(`/api/shared-entries/${o.id}/reject`, {
      version: o.version,
      note: note.trim() || null,
    });
    setBusy(false);
    if (!r.ok) return setRowErrors((e) => ({ ...e, [o.id]: describe(r) }));
    setRejecting(null);
    onAnswered(m.rejectedDone);
  }

  const answerable = items.filter((o) => o.source);
  return (
    <div className="flex flex-col gap-3" data-tour="shared-list">
      {pending && (
        <div className="flex flex-wrap items-center gap-2">
          <Button
            data-tour="accept-selected"
            disabled={busy || selected.length === 0}
            onClick={() => void acceptSelected()}
          >
            <Icon name="done_all" /> {format(m.acceptSelected, { count: String(Math.min(selected.length, MAX_BULK)) })}
          </Button>
        </div>
      )}
      <Table>
        <thead>
          <tr>
            {pending && (
              <Th>
                <Checkbox
                  aria-label={m.selectAll}
                  checked={answerable.length > 0 && selected.length === answerable.length}
                  onChange={(e) => setSelected(e.target.checked ? answerable.slice(0, MAX_BULK).map((o) => o.id) : [])}
                />
              </Th>
            )}
            <Th>{m.day}</Th>
            <Th>{m.offeredBy}</Th>
            <Th>{m.matter}</Th>
            <Th>{m.activity}</Th>
            <Th className="text-right">{m.time}</Th>
            <Th>{m.narrative}</Th>
            {pending && <Th>{m.accept}</Th>}
          </tr>
        </thead>
        <tbody>
          {items.map((o) => {
            const s = o.source;
            const what = s ? `${date(s.workedOn)} ${matterCode(s.matter)}` : o.id;
            return (
              <tr key={o.id} className="align-top hover:bg-muted">
                {pending && (
                  <Td>
                    <Checkbox
                      aria-label={format(m.select, { what })}
                      disabled={!s}
                      checked={selected.includes(o.id)}
                      onChange={(e) =>
                        setSelected((x) => (e.target.checked ? [...x, o.id] : x.filter((id) => id !== o.id)))
                      }
                    />
                  </Td>
                )}
                <Td className="tabular-nums">{s ? date(s.workedOn) : "—"}</Td>
                <Td>{s?.professional.initials ?? o.offeredBy}</Td>
                <Td>{s ? matterCode(s.matter) : <span className="text-muted-foreground">{m.sourceGone}</span>}</Td>
                <Td>{s?.activityType.name}</Td>
                <Td className="text-right tabular-nums">{s ? formatDuration(s.minutes) : ""}</Td>
                <Td className="max-w-md">
                  {s?.narrative}
                  {o.rejectionNote && <span className="block text-xs text-muted-foreground">{o.rejectionNote}</span>}
                  {o.answeredBy && o.answeredAt && (
                    <span className="block text-xs text-muted-foreground">
                      {format(m.answeredBy, { who: o.answeredBy, date: date(o.answeredAt.slice(0, 10)) })}
                    </span>
                  )}
                  {rowErrors[o.id] && (
                    <span role="alert" className="block text-xs text-destructive">
                      {rowErrors[o.id]}
                    </span>
                  )}
                </Td>
                {pending && (
                  <Td>
                    <div className="flex flex-wrap gap-1">
                      <Button size="sm" disabled={busy || !s} onClick={() => void accept(o)}>
                        <Icon name="check" size="sm" /> {m.accept}
                      </Button>
                      <Button size="sm" variant="outline" disabled={busy || !s} onClick={() => setEditing(o)}>
                        <Icon name="edit" size="sm" /> {m.acceptEdited}
                      </Button>
                      <Button size="sm" variant="ghost" disabled={busy} onClick={() => setRejecting(o)}>
                        <Icon name="block" size="sm" /> {m.reject}
                      </Button>
                    </div>
                  </Td>
                )}
              </tr>
            );
          })}
        </tbody>
      </Table>
      {next && (
        <div>
          <Button variant="outline" onClick={() => void loadMore()}>
            <Icon name="expand_more" /> {m.loadMore}
          </Button>
        </div>
      )}
      {editing && (
        <EditDialog
          offer={editing}
          busy={busy}
          error={rowErrors[editing.id]}
          onClose={() => setEditing(null)}
          onAccept={(edits) => void accept(editing, edits)}
        />
      )}
      {rejecting && (
        <RejectDialog
          busy={busy}
          error={rowErrors[rejecting.id]}
          onClose={() => setRejecting(null)}
          onReject={(note) => void reject(rejecting, note)}
        />
      )}
    </div>
  );
}

function EditDialog({
  offer,
  busy,
  error,
  onClose,
  onAccept,
}: {
  offer: SharedEntry;
  busy: boolean;
  error?: string;
  onClose: () => void;
  onAccept: (edits: { minutes?: number; narrative?: string }) => void;
}) {
  const { m } = useI18n(sharedMessages);
  const [time, setTime] = useState(formatDuration(offer.source?.minutes ?? 0));
  const [narrative, setNarrative] = useState(offer.source?.narrative ?? "");
  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={m.editTitle}
      description={m.editHelp}
      closeLabel={m.close}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {m.cancel}
          </Button>
          <Button
            disabled={busy}
            onClick={() =>
              onAccept({ minutes: parseDuration(time) ?? undefined, narrative: narrative.trim() || undefined })
            }
          >
            <Icon name="check" /> {m.accept}
          </Button>
        </>
      }
    >
      <Field id="shared-edit-time" label={m.time}>
        <Input value={time} onChange={(e) => setTime(e.target.value)} />
      </Field>
      <Field id="shared-edit-narrative" label={m.narrative}>
        <Textarea value={narrative} maxLength={4000} rows={4} onChange={(e) => setNarrative(e.target.value)} />
      </Field>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </Dialog>
  );
}

function RejectDialog({
  busy,
  error,
  onClose,
  onReject,
}: {
  busy: boolean;
  error?: string;
  onClose: () => void;
  onReject: (note: string) => void;
}) {
  const { m } = useI18n(sharedMessages);
  const [note, setNote] = useState("");
  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={m.rejectTitle}
      closeLabel={m.close}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {m.cancel}
          </Button>
          <Button variant="destructive" disabled={busy} onClick={() => onReject(note)}>
            <Icon name="block" /> {m.rejectDo}
          </Button>
        </>
      }
    >
      <Field id="shared-reject-note" label={m.rejectNote}>
        <Textarea value={note} maxLength={2000} rows={3} onChange={(e) => setNote(e.target.value)} />
      </Field>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </Dialog>
  );
}
