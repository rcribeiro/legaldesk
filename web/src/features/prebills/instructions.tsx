import { useState } from "react";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { GridFilter } from "@/components/list/grid-filter";
import { EmptyState, ListError, SkeletonRows } from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { SortButton } from "@/components/list/sort-filter";
import { Badge } from "@/components/ui/badge";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Checkbox, Field, Select, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table } from "@/components/ui/table";
import { cn } from "@/lib/utils";
import { useI18n } from "@/i18n/i18n";

import type { Page } from "./api";
import { useGridQuery } from "./grid-query";
import { instructionMessages, type InstructionMessages } from "./instruction-messages";
import { instructionFailure } from "./instruction-outcome";
import { useGet } from "./use-get";

export type InstructionKind = "Instruction" | "InvoiceText" | "ServicePhrase";
export type InstructionLevel = "Prebill" | "Matter" | "Line" | "Payor" | "Instalment";

/** One instruction or invoice text (docs/specs/prebill-review.md §3.7, `/api/prebills/{id}/instructions`). Never an amount. */
export type PrebillInstruction = {
  id: string;
  level: InstructionLevel;
  kind: InstructionKind;
  matterId: string | null;
  matterCode: string | null;
  lineId: string | null;
  sourceId: string | null;
  payorPosition: number | null;
  /** An instalment line's number ("3/12"), for instalment-level rows. */
  instalmentNumber: string | null;
  text: string;
  createdBy: string;
  createdAt: string;
  editedBy: string | null;
  editedAt: string | null;
  version: number;
};

const KINDS: InstructionKind[] = ["Instruction", "InvoiceText", "ServicePhrase"];
const LEVELS: InstructionLevel[] = ["Prebill", "Matter", "Line", "Payor", "Instalment"];
const MAX = 4000;

/**
 * Instructions and invoice texts of a Pre-bill (*Instruções* tab) or of one section (`matterId`): the list in creation order, 50 a
 * page with *Carregar mais*; adding a billing instruction, the invoice text or the service phrase; editing and deleting them. On a
 * section, the invoice text can be composed from the Narratives or the arrangement's text (previewed in the box, never saved
 * by itself); on the Pre-bill, its invoice text can be copied to the sections. Writing needs `prebills.review-edit` (on a section, or being its open section's reviewer) and a Pre-bill in
 * review; each button says why when it cannot be used.
 */
export function InstructionsPanel({
  prebillId,
  inReview,
  matterId,
  sectionReviewer = false,
}: {
  prebillId: string;
  inReview: boolean;
  matterId?: string;
  /** The User is this open section's reviewer: they write its instructions without `prebills.review-edit` (prebill-review §3.7). */
  sectionReviewer?: boolean;
}) {
  const api = useApiClient();
  const { can } = useAccess();
  const { m, format, dateTime, count } = useI18n(instructionMessages);
  const { confirm, dialog } = useConfirm();
  const [version, setVersion] = useState(0);
  const [banner, setBanner] = useState<{ error: boolean; text: string } | null>(null);
  const base = `/api/prebills/${prebillId}/instructions`;
  // The tab (not a section's panel) sorts and filters on the server (ux-v2 §6 "Other grids", step 8c); the state is in the address.
  const view = useGridQuery("i");
  const arranged = !matterId && view.active;
  // Only a filter condition can leave the list empty for want of a match: a sort alone keeps the "write the first one" state.
  const filtered = arranged && view.conditions.length > 0;
  const path = matterId ? `${base}?matterId=${matterId}` : arranged ? `${base}?${view.api}` : base;
  const list = useInstructionPages(path, version);
  const fields: FilterField[] = [
    {
      key: "level",
      label: m.level,
      type: "enum",
      options: LEVELS.map((l) => ({ value: l, label: m[`levelName.${l}`] })),
    },
    { key: "kind", label: m.kind, type: "enum", options: KINDS.map((k) => ({ value: k, label: m[`kind.${k}`] })) },
    { key: "text", label: m.filterText, type: "text" },
    { key: "by", label: m.filterBy, type: "text" },
  ];
  const sortColumns = [
    { field: "at", label: m.filterAt },
    { field: "kind", label: m.kind },
    { field: "level", label: m.level },
    { field: "by", label: m.filterBy },
  ];
  const mayWrite = can("prebills.review-edit") || (matterId !== undefined && sectionReviewer);
  const writable = mayWrite && inReview;
  const reason = !mayWrite ? m.noPermission : !inReview ? m.closed : undefined;
  const [kind, setKind] = useState<InstructionKind>("Instruction");
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [saving, setSaving] = useState(false);
  const [editing, setEditing] = useState<{ id: string; text: string } | null>(null);
  const [overwrite, setOverwrite] = useState(false);
  const reload = () => setVersion((v) => v + 1);
  // Whether the Pre-bill has its own invoice text, asked of the server (one row at most), not of the pages loaded so far.
  const prebillText = useGet<Page<PrebillInstruction>>(
    matterId ? null : `${base}?level=Prebill&kind=InvoiceText&pageSize=1`,
    version,
  );
  const hasPrebillText = prebillText.status === "ok" && prebillText.data.items.length > 0;

  function fail(r: { status: number; code?: string; problems: { code: string }[] }) {
    const why = instructionFailure(r.status, r.code, r.problems, matterId !== undefined);
    setBanner({ error: true, text: m[`failure.${why}`] });
    reload();
  }

  async function add() {
    setBusy(true);
    const body = matterId ? { level: "Matter", matterId, kind, text } : { level: "Prebill", kind, text };
    const r = await api.post<PrebillInstruction[]>(base, body, { "Idempotency-Key": crypto.randomUUID() });
    setBusy(false);
    if (!r.ok) return fail(r);
    setText("");
    setBanner({ error: false, text: m.saved });
    reload();
  }

  async function save(item: PrebillInstruction, value: string) {
    setSaving(true);
    const r = await api.put<PrebillInstruction>(`${base}/${item.id}`, { version: item.version, text: value });
    setSaving(false);
    if (!r.ok) return fail(r);
    setEditing(null);
    setBanner({ error: false, text: m.saved });
    reload();
  }

  async function remove(item: PrebillInstruction) {
    if (
      !(await confirm({ title: m.removeTitle, description: m.removeBody, confirmLabel: m.remove, destructive: true }))
    )
      return;
    const r = await api.del(`${base}/${item.id}?version=${item.version}`);
    if (!r.ok) return fail(r);
    setBanner({ error: false, text: m.removed });
    reload();
  }

  async function compose(source: "Narratives" | "Arrangement") {
    const r = await api.post<{ text: string; lines: number; truncated: boolean }>(`${base}/compose`, {
      matterId,
      source,
    });
    if (!r.ok) return fail(r);
    setKind("InvoiceText");
    setText(r.data.text);
    setBanner({
      error: false,
      text:
        r.data.text === ""
          ? m.composedEmpty
          : source === "Arrangement"
            ? m.composedArrangement
            : format(r.data.truncated ? m.composedTruncated : m.composed, { n: count(r.data.lines) }),
    });
  }

  async function replicate() {
    const ok = await confirm({
      title: m.replicateTitle,
      description: overwrite ? `${m.replicateBody} ${m.replicateOverwrite}.` : m.replicateBody,
      confirmLabel: m.replicate,
    });
    if (!ok) return;
    const r = await api.post<{ created: number; replaced: number; kept: number }>(`${base}/replicate`, {
      kind: "InvoiceText",
      overwrite,
    });
    if (!r.ok) return fail(r);
    setBanner({
      error: false,
      text: format(m.replicated, {
        created: count(r.data.created),
        replaced: count(r.data.replaced),
        kept: count(r.data.kept),
      }),
    });
    reload();
  }

  const trimmed = text.trim();
  return (
    <section
      className={cn("flex flex-col", matterId ? "gap-2" : "gap-3")}
      aria-labelledby={`instructions-${matterId ?? "prebill"}`}
      data-tour="instructions"
    >
      {/* A section's instructions live in the detail panel's Caso tab: its headings and notes there are the panel's (§2.4). */}
      {matterId ? (
        <h3 id={`instructions-${matterId}`} className="text-xs font-semibold text-muted-foreground uppercase">
          {m.sectionTitle}
        </h3>
      ) : (
        <h2 id="instructions-prebill" className="text-base font-semibold">
          {m.title}
        </h2>
      )}
      <p className={cn("text-muted-foreground", matterId ? "text-xs" : "text-sm")}>{m.intro}</p>
      {matterId && <p className="text-xs text-muted-foreground">{m.sectionIntro}</p>}
      {banner && <Banner error={banner.error}>{banner.text}</Banner>}

      <form
        className="flex flex-col gap-2 rounded-sm border p-3"
        data-tour="instructions-add"
        onSubmit={(e) => {
          e.preventDefault();
          if (writable && trimmed.length > 0 && trimmed.length <= MAX && !busy) void add();
        }}
      >
        <div className="flex flex-wrap gap-3">
          <Field
            id={`instruction-kind-${matterId ?? "prebill"}`}
            label={m.kind}
            className="sm:w-96"
            help={format(m[`help.${kind}`], { target: matterId ? m["target.matter"] : m["target.prebill"] })}
          >
            <Select
              data-tour="instructions-kind"
              value={kind}
              disabled={!writable}
              onChange={(e) => setKind(e.target.value as InstructionKind)}
            >
              {KINDS.map((k) => (
                <option key={k} value={k}>
                  {m[`kind.${k}`]}
                </option>
              ))}
            </Select>
          </Field>
          {matterId && (
            <div className="flex flex-wrap items-start gap-2 sm:mt-5">
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={!writable}
                title={reason}
                onClick={() => void compose("Narratives")}
                data-tour="instructions-compose"
              >
                <Icon name="auto_fix_high" size="sm" /> {m.compose}
              </Button>
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={!writable}
                title={reason}
                onClick={() => void compose("Arrangement")}
              >
                {m.composeArrangement}
              </Button>
            </div>
          )}
        </div>
        <Field
          id={`instruction-text-${matterId ?? "prebill"}`}
          label={m.text}
          help={`${m.textHelp} ${format(m.textCount, { n: count(trimmed.length) })}`}
        >
          <Textarea
            value={text}
            maxLength={MAX}
            rows={4}
            disabled={!writable}
            onChange={(e) => setText(e.target.value)}
            data-testid="instruction-text"
            data-tour="instructions-text"
          />
        </Field>
        <div className="flex flex-wrap items-center gap-2">
          <span title={reason ?? (trimmed.length === 0 ? m.writeFirst : undefined)}>
            <Button
              type="submit"
              size="sm"
              disabled={!writable || busy || trimmed.length === 0}
              aria-describedby={writable && trimmed.length === 0 ? "instruction-add-why" : undefined}
            >
              {m.add}
            </Button>
          </span>
          {!writable && reason && <span className="text-xs text-muted-foreground">{reason}</span>}
          {writable && trimmed.length === 0 && (
            <span id="instruction-add-why" className="text-xs text-muted-foreground">
              {m.writeFirst}
            </span>
          )}
        </div>
      </form>

      {!matterId && (
        <div className="flex flex-wrap items-center gap-3" data-tour="instructions-replicate">
          <Button
            variant="outline"
            size="sm"
            disabled={!writable || !hasPrebillText}
            title={reason ?? (!hasPrebillText ? m.replicateNeedsText : undefined)}
            onClick={() => void replicate()}
          >
            <Icon name="content_copy" size="sm" /> {m.replicate}
          </Button>
          <label className="flex items-center gap-2 text-sm">
            <Checkbox checked={overwrite} disabled={!writable} onChange={(e) => setOverwrite(e.target.checked)} />
            {m.replicateOverwrite}
          </label>
          {writable && !hasPrebillText && <span className="text-xs text-muted-foreground">{m.replicateNeedsText}</span>}
        </div>
      )}

      {!matterId && (
        <div className="flex flex-wrap items-center gap-x-4 gap-y-1" data-tour="instructions-view">
          <div
            role="group"
            aria-label={m.sortLabel}
            className="flex flex-wrap items-center gap-x-2 text-xs text-muted-foreground"
            data-testid="instructions-sort"
          >
            <span aria-hidden>{m.sortLabel}:</span>
            {sortColumns.map((col) => (
              <SortButton
                key={col.field}
                field={col.field}
                label={col.label}
                sort={view.sort}
                onSort={view.setSort}
                className="font-normal"
              />
            ))}
          </div>
          <GridFilter fields={fields} conditions={view.conditions} onChange={view.setConditions} />
        </div>
      )}
      {list.error &&
        (arranged ? (
          // A sort or filter the server refuses (400) or a list the User may not read (403) gets its own words and a way out.
          <ListError message={`HTTP ${list.errorStatus ?? 0}`} onClear={view.clear} />
        ) : (
          <p className="text-sm text-destructive">{m.loadError}</p>
        ))}
      {list.loading && list.items.length === 0 ? (
        <Table>
          <tbody>
            <SkeletonRows columns={2} />
          </tbody>
        </Table>
      ) : list.items.length === 0 && !list.error && filtered ? (
        <EmptyState icon="filter_alt_off" title={m.emptyFilter} />
      ) : list.items.length === 0 && !list.error ? (
        <EmptyState
          icon="sticky_note_2"
          title={m.empty}
          body={writable ? m.emptyNext : `${reason ?? ""}. ${m.emptyReadOnly}`}
        />
      ) : (
        <ul className="flex flex-col gap-2" data-testid="instructions-list" data-tour="instructions-list">
          {list.items.map((item) => (
            <li key={item.id} className="flex flex-col gap-1 rounded-sm border p-3">
              <div className="flex flex-wrap items-center gap-2">
                <Badge tone={item.kind === "Instruction" ? "neutral" : "success"}>{m[`kind.${item.kind}`]}</Badge>
                <span className="text-xs text-muted-foreground">{levelText(m, format, item)}</span>
                <span className="ml-auto flex gap-1">
                  <Button
                    variant="ghost"
                    size="sm"
                    disabled={!writable}
                    title={reason}
                    aria-label={`${m.edit}: ${m[`kind.${item.kind}`]}`}
                    onClick={() => setEditing({ id: item.id, text: item.text })}
                  >
                    <Icon name="edit" size="sm" />
                  </Button>
                  <Button
                    variant="ghost"
                    size="sm"
                    disabled={!writable}
                    title={reason}
                    aria-label={`${m.remove}: ${m[`kind.${item.kind}`]}`}
                    onClick={() => void remove(item)}
                  >
                    <Icon name="delete" size="sm" />
                  </Button>
                </span>
              </div>
              {editing?.id === item.id ? (
                <form
                  className="flex flex-col gap-2"
                  onSubmit={(e) => {
                    e.preventDefault();
                    if (editing.text.trim().length > 0 && !saving) void save(item, editing.text);
                  }}
                >
                  <Textarea
                    aria-label={m.text}
                    value={editing.text}
                    maxLength={MAX}
                    rows={4}
                    aria-describedby={`instruction-edit-count-${item.id}`}
                    onChange={(e) => setEditing({ id: item.id, text: e.target.value })}
                  />
                  <p id={`instruction-edit-count-${item.id}`} className="text-xs text-muted-foreground">
                    {format(m.textCount, { n: count(editing.text.trim().length) })}
                  </p>
                  <div className="flex gap-2">
                    <span title={editing.text.trim().length === 0 ? m.writeFirst : undefined}>
                      <Button
                        type="submit"
                        size="sm"
                        disabled={saving || editing.text.trim().length === 0}
                        aria-busy={saving}
                        aria-describedby={
                          editing.text.trim().length === 0 ? `instruction-edit-why-${item.id}` : undefined
                        }
                      >
                        {m.save}
                      </Button>
                    </span>
                    <Button type="button" variant="outline" size="sm" onClick={() => setEditing(null)}>
                      {m.cancel}
                    </Button>
                    {editing.text.trim().length === 0 && (
                      <span
                        id={`instruction-edit-why-${item.id}`}
                        className="self-center text-xs text-muted-foreground"
                      >
                        {m.writeFirst}
                      </span>
                    )}
                  </div>
                </form>
              ) : (
                <p className="text-sm whitespace-pre-wrap">{item.text}</p>
              )}
              <p className="text-xs text-muted-foreground">
                {format(m.by, { who: item.createdBy, when: dateTime(item.createdAt) })}
                {item.editedBy &&
                  item.editedAt &&
                  ` · ${format(m.editedBy, { who: item.editedBy, when: dateTime(item.editedAt) })}`}
              </p>
            </li>
          ))}
        </ul>
      )}
      {list.hasMore && (
        <Button variant="outline" size="sm" className="self-start" disabled={list.loading} onClick={list.more}>
          {m.more}
        </Button>
      )}
      {dialog}
    </section>
  );
}

function levelText(
  m: InstructionMessages,
  format: (t: string, v: Record<string, string>) => string,
  item: PrebillInstruction,
) {
  switch (item.level) {
    case "Matter":
      return format(m["level.Matter"], { code: item.matterCode ?? "" });
    case "Payor":
      return format(m["level.Payor"], { n: String(item.payorPosition ?? "") });
    case "Line":
      return item.matterCode
        ? `${format(m["level.Matter"], { code: item.matterCode })} · ${m["level.Line"]}`
        : m["level.Line"];
    case "Instalment": {
      const instalment = format(m["level.Instalment"], { n: item.instalmentNumber ?? "" }).trim();
      return item.matterCode ? `${format(m["level.Matter"], { code: item.matterCode })} · ${instalment}` : instalment;
    }
    default:
      return m["level.Prebill"];
  }
}

/**
 * The instructions of `path`, first page again whenever `version` changes (after a save), more pages appended on *Carregar mais*.
 * Bounded: 50 a page, at most 5,000 per Pre-bill.
 */
function useInstructionPages(path: string, saved: number) {
  const api = useApiClient();
  const first = useGet<Page<PrebillInstruction>>(path, saved);
  // The pages read after the first belong to this path and save: a new sort or filter starts again from its first page.
  const version = `${saved}|${path}`;
  const [more, setMore] = useState<{ version: string; pages: Page<PrebillInstruction>[] }>({ version, pages: [] });
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState<{ version: string; status: number } | null>(null); // a failed "more" of this path
  const moreFailed = failed?.version === version ? failed.status : null;
  const pages = first.status === "ok" ? [first.data, ...(more.version === version ? more.pages : [])] : [];
  const last = pages.at(-1);
  return {
    items: pages.flatMap((p) => p.items),
    loading: busy || first.status === "loading",
    error: first.status === "error" || moreFailed !== null,
    /** The HTTP status of the failure (0: no answer), so a refused sort or filter (400) can be told apart. */
    errorStatus: first.status === "error" ? first.httpStatus : moreFailed,
    hasMore: last?.next != null,
    more: () => {
      const after = last?.next;
      if (!after || busy) return;
      setBusy(true);
      void api
        .get<Page<PrebillInstruction>>(`${path}${path.includes("?") ? "&" : "?"}after=${encodeURIComponent(after)}`)
        .then((r) => {
          setBusy(false);
          if (r.ok) setMore((m) => ({ version, pages: [...(m.version === version ? m.pages : []), r.data] }));
          else setFailed({ version, status: r.status });
        });
    },
  };
}
