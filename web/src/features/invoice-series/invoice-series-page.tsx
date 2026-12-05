import { useState } from "react";
import { useSearchParams } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { EmptyState, ListError, RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Dialog } from "@/components/ui/dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { entryLabel, type ReferenceEntry, type ReferenceEntryPage } from "@/features/reference-lists/reference-lists";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { invoiceSeriesMessages } from "./messages";

const DOCUMENTS = ["Invoice", "Draft"] as const;
const KINDS = ["Standard", "ForeignCurrency", "ExpensesOnly", "FeesOnly"] as const;
type SeriesDocument = (typeof DOCUMENTS)[number];
type SeriesKind = (typeof KINDS)[number];

type ReservedRange = {
  id: string;
  from: number;
  to: number;
  reason: string | null;
  migrated: boolean;
  removable: boolean;
};
type Series = {
  id: string;
  version: number;
  officeId: string;
  officeName: string;
  officeActive: boolean;
  document: SeriesDocument;
  kind: SeriesKind;
  firstNumber: number;
  nextNumber: number;
  lastNumber: number | null;
  highestIssued: number | null;
  minimumNext: number;
  prefix: string | null;
  active: boolean;
  migrated: boolean;
  /** Its range overlaps another invoice series of its office (a Pre-load against a series added here). */
  overlaps: boolean;
  reserved: ReservedRange[];
};
type HistoryRow = { id: string; occurredAt: string; changedBy: string; action: string; detail: string | null };

type NewDraft = {
  officeId: string;
  document: SeriesDocument;
  kind: SeriesKind;
  firstNumber: string;
  lastNumber: string;
  prefix: string;
};
const EMPTY: NewDraft = {
  officeId: "",
  document: "Invoice",
  kind: "Standard",
  firstNumber: "1",
  lastNumber: "",
  prefix: "",
};

/** A whole number typed in a field, or null when blank or not a positive integer. */
const whole = (text: string) => (/^\d{1,10}$/.test(text.trim()) ? Number(text.trim()) : null);

/**
 * Administração › Séries de faturas (docs/specs/invoices.md §3.3, §3.15): every Invoice Numbering Series of the Tenant in one
 * dense table (≤ 200 rows, so no pager and one scroll), with the next number, the last issued, the ceiling and the reserved
 * ranges in view; editing in a dialog, never leaving the list.
 */
export function InvoiceSeriesPage() {
  const api = useApiClient();
  const { m, format, dateTime } = useI18n(invoiceSeriesMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const { confirm, dialog } = useConfirm();
  const [refresh, setRefresh] = useState(0);
  const list = useApi<Series[]>(`/api/invoice-series?r=${refresh}`);
  const offices = useApi<ReferenceEntryPage>("/api/reference-lists/offices?pageSize=100&sort=name&active=true");
  const { locale } = useI18n(invoiceSeriesMessages);
  const [creating, setCreating] = useState<NewDraft | null>(null);
  const [editing, setEditing] = useState<{ series: Series; next: string; last: string; prefix: string } | null>(null);
  const [reserving, setReserving] = useState<Series | null>(null);
  const [range, setRange] = useState({ from: "", to: "", reason: "" });
  const [history, setHistory] = useState<{ series: Series; rows: HistoryRow[]; more: boolean } | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ error: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  // Opened from a Pre-bill whose office has no series (?office=&document=, docs/specs/invoices.md §3.4.5): only that office's series,
  // and when it lacks an active one of the document, the new series form filled in for it.
  const [params, setParams] = useSearchParams();
  const officeFilter = params.get("office");
  const documentFilter: SeriesDocument = params.get("document") === "Draft" ? "Draft" : "Invoice";
  // The office is read on its own: the picker's first 100 active offices may not include it.
  const filteredEntry = useApi<ReferenceEntry>(officeFilter ? `/api/reference-lists/offices/${officeFilter}` : null);
  const filteredOffice = filteredEntry.status === "ok" && filteredEntry.data.active ? filteredEntry.data : undefined;
  const listed = offices.status === "ok" ? offices.data.items : [];
  const officeOptions =
    filteredOffice && !listed.some((o) => o.id === filteredOffice.id) ? [...listed, filteredOffice] : listed;
  const officeName = filteredEntry.status === "ok" ? entryLabel(filteredEntry.data, locale) : "…";
  const missing =
    !!officeFilter &&
    list.status === "ok" &&
    !list.data.some(
      (x) =>
        x.officeId === officeFilter &&
        x.active &&
        x.document === documentFilter &&
        (documentFilter === "Draft" || x.kind === "Standard"),
    );
  const [prefilled, setPrefilled] = useState<string | null>(null);
  // Adjusted while rendering (React's pattern for state that follows other state): once per office and document.
  const prefillKey = `${officeFilter}|${documentFilter}`;
  if (missing && filteredOffice && prefilled !== prefillKey) {
    setPrefilled(prefillKey);
    setErrors({});
    setCreating({ ...EMPTY, officeId: filteredOffice.id, document: documentFilter });
  }
  const rows = list.status === "ok" ? list.data.filter((x) => !officeFilter || x.officeId === officeFilter) : [];
  const kindLabel = (s: Pick<Series, "document" | "kind">) =>
    s.document === "Draft" ? m["document.Draft"] : `${m["document.Invoice"]} · ${m[`kind.${s.kind}`]}`;
  const show = (n: number | null, prefix?: string | null) => (n === null ? "—" : `${prefix ?? ""}${n}`);

  const message = (p: ApiProblem) => {
    const key = `problem.${p.code}` as keyof typeof m;
    if (key in m) return format(m[key], p.params ?? {});
    return p.code in pm ? pm[p.code as keyof typeof pm] : p.message;
  };

  /** Shows the outcome: field errors next to the fields, a banner either way. Returns the saved series on success. */
  async function outcome(call: Promise<Awaited<ReturnType<typeof api.post<Series>>>>, done: string) {
    setBusy(true);
    setBanner(null);
    const result = await call;
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setBanner({
        error: true,
        text: result.problems.length ? result.problems.map(message).join(" ") : result.message,
      });
      return null;
    }

    setErrors({});
    setBanner({ error: false, text: done });
    setRefresh((r) => r + 1);
    return result.data;
  }

  async function create(e: React.FormEvent) {
    e.preventDefault();
    if (!creating) return;
    const missing: Record<string, string> = {};
    if (!creating.officeId) missing.officeId = pm.required;
    if (whole(creating.firstNumber) === null) missing.firstNumber = pm.required;
    if (Object.keys(missing).length) return setErrors(missing);
    const saved = await outcome(
      api.post<Series>("/api/invoice-series", {
        officeId: creating.officeId,
        document: creating.document,
        kind: creating.document === "Draft" ? "Standard" : creating.kind,
        firstNumber: whole(creating.firstNumber),
        lastNumber: whole(creating.lastNumber),
        prefix: creating.prefix.trim() || null,
      }),
      m.seriesSaved,
    );
    if (saved) setCreating(null);
  }

  async function saveEdit(e: React.FormEvent) {
    e.preventDefault();
    if (!editing) return;
    const s = editing.series;
    const saved = await outcome(
      api.put<Series>(`/api/invoice-series/${s.id}`, {
        version: s.version,
        nextNumber: whole(editing.next) ?? s.nextNumber,
        lastNumber: whole(editing.last),
        prefix: editing.prefix.trim() || null,
        active: s.active,
      }),
      m.seriesSaved,
    );
    if (saved) setEditing(null);
  }

  async function toggle(s: Series) {
    // Only Standard (and the draft series) refuses when inactive; the other kinds hand their invoices to Standard.
    const fallsBack = s.document === "Invoice" && s.kind !== "Standard";
    if (
      s.active &&
      !(await confirm({
        title: m.deactivateTitle,
        description: fallsBack ? m.deactivateBodyFallback : m.deactivateBody,
        confirmLabel: m.deactivate,
        destructive: true,
      }))
    )
      return;
    await outcome(
      api.put<Series>(`/api/invoice-series/${s.id}`, {
        version: s.version,
        nextNumber: s.nextNumber,
        lastNumber: s.lastNumber,
        prefix: s.prefix,
        active: !s.active,
      }),
      s.active ? (fallsBack ? m.seriesDeactivatedFallback : m.seriesDeactivated) : m.seriesActivated,
    );
  }

  async function addRange(e: React.FormEvent) {
    e.preventDefault();
    if (!reserving) return;
    const missing: Record<string, string> = {};
    if (whole(range.from) === null) missing.from = pm.required;
    if (whole(range.to) === null) missing.to = pm.required;
    if (Object.keys(missing).length) return setErrors(missing);
    const saved = await outcome(
      api.post<Series>(`/api/invoice-series/${reserving.id}/reserved`, {
        version: reserving.version,
        from: whole(range.from),
        to: whole(range.to),
        reason: range.reason.trim() || null,
      }),
      m.rangeAdded,
    );
    if (saved) {
      setReserving(saved);
      setRange({ from: "", to: "", reason: "" });
    }
  }

  async function removeRange(r: ReservedRange) {
    if (!reserving) return;
    const saved = await outcome(
      api.del<Series>(`/api/invoice-series/${reserving.id}/reserved/${r.id}?version=${reserving.version}`),
      m.rangeRemoved,
    );
    if (saved) setReserving(saved);
  }

  async function openHistory(s: Series, before?: string) {
    const result = await api.get<{ rows: HistoryRow[]; more: boolean }>(
      `/api/invoice-series/${s.id}/history${before ? `?before=${before}` : ""}`,
    );
    if (!result.ok) return setBanner({ error: true, text: result.message });
    setHistory((h) => ({
      series: s,
      rows: before && h ? [...h.rows, ...result.data.rows] : result.data.rows,
      more: result.data.more,
    }));
  }

  const startCreate = () => {
    setErrors({});
    setCreating({ ...EMPTY, officeId: officeOptions.length === 1 ? (officeOptions[0]?.id ?? "") : "" });
  };
  const noOffices = offices.status === "ok" && officeOptions.length === 0;
  const newButton = (
    <Button
      onClick={startCreate}
      disabled={noOffices}
      title={noOffices ? m.noOffices : undefined}
      data-tour="new-invoice-series"
    >
      <Icon name="add" /> {m.newSeries}
    </Button>
  );

  return (
    <section className="flex flex-col gap-3" aria-labelledby="invoice-series-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="invoice-series-heading" className="mr-auto text-xl font-semibold">
          {m.title}
        </h1>
        {newButton}
      </div>
      <p className="text-sm text-muted-foreground">{m.intro}</p>
      {noOffices && <Banner error={false}>{m.noOffices}</Banner>}
      {officeFilter && (
        <div
          className="flex flex-wrap items-center gap-2 text-sm"
          data-testid="invoice-series-office-filter"
          data-tour="invoice-series-office-filter"
        >
          <span className="inline-flex items-center gap-1 rounded-full border px-3 py-1 text-xs">
            {format(m.officeFilter, { office: officeName })}
            <button
              type="button"
              aria-label={m.clearOfficeFilter}
              title={m.clearOfficeFilter}
              className="ml-1 rounded-full hover:bg-muted"
              onClick={() => setParams(new URLSearchParams(), { replace: true })}
            >
              <Icon name="close" size="sm" />
            </button>
          </span>
          {list.status === "ok" && (
            <span role="status" className={missing ? "text-[var(--ds-foreground-warning)]" : "text-muted-foreground"}>
              {format(missing ? m.officeMissing : m.officeHas, {
                office: officeName,
                document: m[`document.${documentFilter}`].toLowerCase(),
              })}
            </span>
          )}
        </div>
      )}
      {banner && <Banner error={banner.error}>{banner.text}</Banner>}

      {creating && (
        <form
          className="grid gap-3 rounded-lg border p-3 sm:grid-cols-3 lg:grid-cols-6"
          noValidate
          onSubmit={create}
          data-tour="invoice-series-form"
        >
          <Field id="series-office" label={m.office} required error={errors.officeId} className="lg:col-span-2">
            <Select value={creating.officeId} onChange={(e) => setCreating({ ...creating, officeId: e.target.value })}>
              <option value="" />
              {officeOptions.map((o) => (
                <option key={o.id} value={o.id}>
                  {entryLabel(o, locale)}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="series-document" label={m.document} required>
            <Select
              value={creating.document}
              onChange={(e) => setCreating({ ...creating, document: e.target.value as SeriesDocument })}
            >
              {DOCUMENTS.map((d) => (
                <option key={d} value={d}>
                  {m[`document.${d}`]}
                </option>
              ))}
            </Select>
          </Field>
          <Field
            id="series-kind"
            label={m.kind}
            required
            error={errors.kind}
            help={creating.document === "Draft" ? m.draftKindHelp : m.kindHelp}
            className="lg:col-span-3"
          >
            <Select
              value={creating.document === "Draft" ? "Standard" : creating.kind}
              disabled={creating.document === "Draft"}
              onChange={(e) => setCreating({ ...creating, kind: e.target.value as SeriesKind })}
            >
              {KINDS.map((k) => (
                <option key={k} value={k}>
                  {m[`kind.${k}`]}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="series-first" label={m.firstNumber} required error={errors.firstNumber} help={m.firstNumberHelp}>
            <Input
              inputMode="numeric"
              value={creating.firstNumber}
              onChange={(e) => setCreating({ ...creating, firstNumber: e.target.value })}
            />
          </Field>
          <Field
            id="series-last"
            label={m.lastNumber}
            error={errors.lastNumber}
            help={m.lastNumberHelp}
            className="lg:col-span-2"
          >
            <Input
              inputMode="numeric"
              value={creating.lastNumber}
              onChange={(e) => setCreating({ ...creating, lastNumber: e.target.value })}
            />
          </Field>
          <Field
            id="series-prefix"
            label={m.prefix}
            error={errors.prefix}
            help={m.prefixHelp}
            className="lg:col-span-2"
          >
            <Input
              maxLength={10}
              value={creating.prefix}
              onChange={(e) => setCreating({ ...creating, prefix: e.target.value })}
            />
          </Field>
          <div className="flex items-end gap-2">
            <Button type="submit" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            <Button type="button" variant="ghost" onClick={() => setCreating(null)}>
              {m.cancel}
            </Button>
          </div>
        </form>
      )}

      {list.status === "error" && (
        <ListError message={list.message} problems={list.problems} onClear={() => setRefresh((r) => r + 1)} />
      )}
      {list.status === "ok" && rows.length === 0 && !creating ? (
        <EmptyState icon="pin" title={m.emptyTitle} body={m.emptyBody} action={newButton} />
      ) : (
        <Table data-tour="invoice-series-list" className="text-sm">
          <thead>
            <tr>
              <Th>{m.office}</Th>
              <Th>{m.kind}</Th>
              <Th className="text-right" data-tour="invoice-series-next">
                {m.nextNumber}
              </Th>
              <Th className="text-right">{m.highestIssued}</Th>
              <Th className="text-right">{m.lastNumber}</Th>
              <Th data-tour="invoice-series-reserved">{m.reserved}</Th>
              <Th>{m.status}</Th>
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {list.status === "error" ? null : list.status !== "ok" ? (
              <SkeletonRows columns={8} />
            ) : (
              rows.map((s) => (
                <tr key={s.id} className={s.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                  <Td className="py-1.5 font-semibold">{s.officeName}</Td>
                  <Td className="py-1.5">
                    {kindLabel(s)}
                    {s.migrated && (
                      <Icon
                        name="history"
                        size="sm"
                        className="ml-1 align-middle text-muted-foreground"
                        label={m.migrated}
                      />
                    )}
                    {s.overlaps && (
                      <span className="ml-2" title={m.overlapsHelp}>
                        <Badge tone="danger">{m.overlaps}</Badge>
                      </span>
                    )}
                  </Td>
                  <Td className="py-1.5 text-right font-mono font-semibold">{show(s.nextNumber, s.prefix)}</Td>
                  <Td className="py-1.5 text-right font-mono">{show(s.highestIssued, s.prefix)}</Td>
                  <Td className="py-1.5 text-right font-mono">{show(s.lastNumber)}</Td>
                  <Td className="py-1.5 font-mono text-xs">
                    {s.reserved.length === 0 ? m.reservedNone : s.reserved.map((r) => `${r.from}–${r.to}`).join(", ")}
                  </Td>
                  <Td className="py-1.5">
                    <Badge tone={s.active ? "success" : "neutral"}>{s.active ? m.active : m.inactive}</Badge>
                  </Td>
                  <Td className="py-1.5 text-right">
                    <DropdownMenu>
                      <RowActionsTrigger />
                      <DropdownMenuContent>
                        <DropdownMenuItem
                          onSelect={() => {
                            setErrors({});
                            setBanner(null);
                            setEditing({
                              series: s,
                              next: String(s.nextNumber),
                              last: s.lastNumber === null ? "" : String(s.lastNumber),
                              prefix: s.prefix ?? "",
                            });
                          }}
                        >
                          <Icon name="edit" size="sm" /> {m.edit}
                        </DropdownMenuItem>
                        <DropdownMenuItem
                          onSelect={() => {
                            setErrors({});
                            setBanner(null);
                            setRange({ from: "", to: "", reason: "" });
                            setReserving(s);
                          }}
                        >
                          <Icon name="block" size="sm" /> {m.reserve}
                        </DropdownMenuItem>
                        <DropdownMenuItem onSelect={() => void openHistory(s)}>
                          <Icon name="history" size="sm" /> {m.history}
                        </DropdownMenuItem>
                        <DropdownMenuItem onSelect={() => void toggle(s)}>
                          <Icon name={s.active ? "toggle_off" : "toggle_on"} size="sm" />{" "}
                          {s.active ? m.deactivate : m.activate}
                        </DropdownMenuItem>
                      </DropdownMenuContent>
                    </DropdownMenu>
                  </Td>
                </tr>
              ))
            )}
          </tbody>
        </Table>
      )}

      <Dialog
        open={editing !== null}
        onOpenChange={(open) => !open && setEditing(null)}
        title={m.editTitle}
        description={editing ? `${editing.series.officeName} · ${kindLabel(editing.series)}` : undefined}
        closeLabel={m.close}
        tour="invoice-series-edit"
        footer={
          <>
            <Button variant="ghost" onClick={() => setEditing(null)}>
              {m.cancel}
            </Button>
            <Button type="submit" form="invoice-series-edit-form" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
          </>
        }
      >
        {/* The page behind a dialog is hidden from screen readers and covered: the outcome shows here too. */}
        {editing && banner && <Banner error={banner.error}>{banner.text}</Banner>}
        {editing && (
          <form id="invoice-series-edit-form" className="grid gap-3 sm:grid-cols-2" noValidate onSubmit={saveEdit}>
            <Field
              id="series-next"
              label={m.nextNumber}
              error={errors.nextNumber}
              help={format(m.nextNumberHelp, {
                min: String(Math.max(editing.series.minimumNext, editing.series.nextNumber)),
              })}
            >
              <Input
                inputMode="numeric"
                value={editing.next}
                onChange={(e) => setEditing({ ...editing, next: e.target.value })}
              />
            </Field>
            <Field id="series-edit-last" label={m.lastNumber} error={errors.lastNumber} help={m.lastNumberHelp}>
              <Input
                inputMode="numeric"
                value={editing.last}
                onChange={(e) => setEditing({ ...editing, last: e.target.value })}
              />
            </Field>
            <Field id="series-edit-prefix" label={m.prefix} error={errors.prefix} help={m.prefixHelp}>
              <Input
                maxLength={10}
                value={editing.prefix}
                onChange={(e) => setEditing({ ...editing, prefix: e.target.value })}
              />
            </Field>
          </form>
        )}
      </Dialog>

      <Dialog
        open={reserving !== null}
        onOpenChange={(open) => !open && setReserving(null)}
        title={m.reserveTitle}
        description={reserving ? `${reserving.officeName} · ${kindLabel(reserving)}` : undefined}
        closeLabel={m.close}
        tour="invoice-series-ranges"
        footer={
          <Button variant="ghost" onClick={() => setReserving(null)}>
            {m.close}
          </Button>
        }
      >
        {reserving && (
          <div className="flex flex-col gap-3">
            <p className="text-sm text-muted-foreground">{m.reserveIntro}</p>
            {banner && <Banner error={banner.error}>{banner.text}</Banner>}
            {reserving.reserved.length > 0 && (
              <ul className="flex flex-col divide-y rounded-md border text-sm">
                {reserving.reserved.map((r) => (
                  <li key={r.id} className="flex items-center gap-2 px-3 py-1.5">
                    <span className="font-mono">
                      {r.from}–{r.to}
                    </span>
                    <span className="mr-auto truncate text-muted-foreground">{r.reason}</span>
                    <Button
                      variant="ghost"
                      size="sm"
                      disabled={!r.removable || busy}
                      title={r.removable ? m.removeRange : r.migrated ? m.rangeMigrated : m.rangePassed}
                      aria-label={`${m.removeRange} ${r.from}–${r.to}`}
                      onClick={() => void removeRange(r)}
                    >
                      <Icon name="delete" size="sm" />
                    </Button>
                    {!r.removable && (
                      <span className="text-xs text-muted-foreground">
                        {r.migrated ? m.rangeMigrated : m.rangePassed}
                      </span>
                    )}
                  </li>
                ))}
              </ul>
            )}
            <form className="grid gap-3 sm:grid-cols-4" noValidate onSubmit={addRange}>
              <Field id="range-from" label={m.from} required error={errors.from}>
                <Input
                  inputMode="numeric"
                  value={range.from}
                  onChange={(e) => setRange({ ...range, from: e.target.value })}
                />
              </Field>
              <Field id="range-to" label={m.to} required error={errors.to}>
                <Input
                  inputMode="numeric"
                  value={range.to}
                  onChange={(e) => setRange({ ...range, to: e.target.value })}
                />
              </Field>
              <Field
                id="range-reason"
                label={m.reason}
                error={errors.reason}
                help={m.reasonHelp}
                className="sm:col-span-2"
              >
                <Input
                  maxLength={200}
                  value={range.reason}
                  onChange={(e) => setRange({ ...range, reason: e.target.value })}
                />
              </Field>
              <div className="sm:col-span-4">
                <Button type="submit" disabled={busy}>
                  <Icon name="add" /> {m.addRange}
                </Button>
              </div>
            </form>
          </div>
        )}
      </Dialog>

      <Dialog
        open={history !== null}
        onOpenChange={(open) => !open && setHistory(null)}
        title={m.historyTitle}
        description={history ? `${history.series.officeName} · ${kindLabel(history.series)}` : undefined}
        closeLabel={m.close}
        className="max-w-3xl"
        footer={
          <Button variant="ghost" onClick={() => setHistory(null)}>
            {m.close}
          </Button>
        }
      >
        {history &&
          (history.rows.length === 0 ? (
            <p className="text-sm text-muted-foreground">{m.historyEmpty}</p>
          ) : (
            <div className="flex flex-col gap-2">
              <Table className="text-sm">
                <thead>
                  <tr>
                    <Th>{m.when}</Th>
                    <Th>{m.who}</Th>
                    <Th>{m.what}</Th>
                  </tr>
                </thead>
                <tbody>
                  {history.rows.map((h) => (
                    <tr key={h.id}>
                      <Td className="py-1 whitespace-nowrap">{dateTime(h.occurredAt)}</Td>
                      <Td className="py-1">{h.changedBy}</Td>
                      <Td className="py-1">
                        {(m as Record<string, string>)[`action.${h.action}`] ?? h.action}
                        {h.detail && <span className="ml-2 font-mono text-xs text-muted-foreground">{h.detail}</span>}
                      </Td>
                    </tr>
                  ))}
                </tbody>
              </Table>
              {history.more && (
                <Button variant="ghost" onClick={() => void openHistory(history.series, history.rows.at(-1)?.id)}>
                  {m.loadMore}
                </Button>
              )}
            </div>
          ))}
      </Dialog>
      {dialog}
    </section>
  );
}
