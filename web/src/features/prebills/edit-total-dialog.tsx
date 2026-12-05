import { useEffect, useRef, useState } from "react";

import { useApiClient, type ApiResult } from "@/api/http";
import { useAccess } from "@/auth/access";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Dialog } from "@/components/ui/dialog";
import { Field, Input, Textarea } from "@/components/ui/form";
import { Table, Td, Th } from "@/components/ui/table";
import { parseDecimalInput } from "@/features/billing-arrangements/decimal-input";
import { formatDuration } from "@/features/time-entries/duration";
import { useI18n } from "@/i18n/i18n";

import {
  currentTotalBody,
  directionWhyNot,
  editTotalBody,
  editTotalCode,
  firstOf,
  introOf,
  PROTECTED_REASONS,
  refusedLines,
  residueOf,
  validTarget,
  type EditTotalCurrent,
  type EditTotalResult,
  type EditTotalScope,
} from "./edit-total";
import { editTotalMessages, type EditTotalMessages } from "./edit-total-messages";

/** At most this many changed and protected lines are shown; the rest are counted ("e mais N"). */
const ROWS_SHOWN = 20;
/** Sections listed under "Líquido depois" (ux-v2 §5.3: the first 4, then "e mais N"). */
const SECTIONS_SHOWN = 4;
/** The preview runs by itself this long after the User stops typing. */
const PREVIEW_DELAY_MS = 600;
const JUSTIFICATION_MAX = 2000;

/** The applied act, for the page's confirmation (with Desfazer) and its refresh. */
export type EditTotalApplied = { result: EditTotalResult; text: string };

/**
 * *Editar total* (docs/specs/prebill-review.md §3.5, §3.8.6; prebill-review-ux-v2 §4.3, §5.3): the target value in the Pre-bill
 * currency, *Calcular* (also by itself a moment after typing, never two at once), and the server's preview: the total reached and the
 * residue, the adjusted lines (time and value before → after), the lines left alone with their reason, the sections' net after
 * (or *recalculando*) and the justification when the firm asks for it. *Aplicar* is enabled only for a fresh preview of the typed
 * target, and sends back the section versions that preview read; another reviewer saving meanwhile (409 `stale`) runs the preview
 * again and says why. The page shows the confirmation with Desfazer.
 */
export function EditTotalDialog({
  prebillId,
  currency,
  scope,
  title,
  netBefore,
  onClose,
  onApplied,
}: {
  prebillId: string;
  currency: string;
  scope: EditTotalScope;
  title: string;
  /** The Pre-bill's net now: when the preview leaves it unchanged, Aplicar asks first (§3.5 rule 7). */
  netBefore: number | null;
  onClose: () => void;
  onApplied: (applied: EditTotalApplied) => void;
}) {
  const api = useApiClient();
  const { can } = useAccess();
  const { m, format, money, date, locale, count } = useI18n(editTotalMessages);
  const { confirm, dialog: confirmDialog } = useConfirm();
  const [text, setText] = useState("");
  const [justification, setJustification] = useState("");
  const [preview, setPreview] = useState<EditTotalResult | null>(null);
  const [calculating, setCalculating] = useState(false);
  const [applying, setApplying] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // One preview in flight at most: a target typed meanwhile waits and runs when the answer comes.
  const inFlight = useRef(false);
  const queued = useRef<number | null>(null);
  const latestTarget = useRef<number | null>(null);
  // The current total, shown as the dialog opens (owner, 2026-12-05): the server's figure for every scope, the preview's grossBefore
  // (the browser never adds amounts up); above 500 lines it says why Edit Total can't take the scope.
  const [fetched, setFetched] = useState<number | "loading" | "failed" | { tooMany: number }>("loading");
  useEffect(() => {
    const controller = new AbortController();
    void api
      .post<EditTotalCurrent>(
        `/api/prebills/${prebillId}/edit-total/current`,
        currentTotalBody(scope),
        undefined,
        controller.signal,
      )
      .then((r) => {
        if (controller.signal.aborted) return;
        if (!r.ok) setFetched("failed");
        else if (r.data.tooMany) setFetched({ tooMany: r.data.lines });
        else setFetched(r.data.gross ?? "failed");
      });
    return () => controller.abort();
    // eslint-disable-next-line react-hooks/exhaustive-deps -- read once, as the dialog opens
  }, []);

  const parsed = parseDecimalInput(text, locale);
  const target = validTarget(parsed !== null && Number.isNaN(parsed) ? null : parsed);
  const invalid = text.trim() !== "" && target === null;
  latestTarget.current = target;
  const fresh = preview !== null && target !== null && preview.target === target;
  const amount = (value: number) => money(value, currency);

  function errorText(r: Extract<ApiResult<unknown>, { ok: false }>): string {
    const code = editTotalCode(r);
    if (code === "edit-total-refused") {
      const lines = refusedLines(r.body);
      return format(m["error.edit-total-refused"], { n: String(lines.length), first: lines[0]?.message ?? "" });
    }
    if (code) return m[`error.${code}` as keyof EditTotalMessages];
    if (r.status === 403) return m["error.amounts-not-permitted"];
    return m["error.generic"];
  }

  async function runPreview(value: number, why: string | null = null) {
    if (inFlight.current) {
      queued.current = value;
      return;
    }
    inFlight.current = true;
    setCalculating(true);
    const r = await api.post<EditTotalResult>(
      `/api/prebills/${prebillId}/edit-total`,
      editTotalBody(scope, value, { preview: true }),
    );
    inFlight.current = false;
    const next = queued.current;
    queued.current = null;
    // Only the answer for what is typed now counts; a newer target runs at once.
    if (next !== null && next !== value) {
      void runPreview(next, why);
      return;
    }
    setCalculating(false);
    if (latestTarget.current !== value) return;
    if (!r.ok) {
      setPreview(null);
      setError(errorText(r));
      return;
    }
    setPreview(r.data);
    setError(why);
  }

  // The preview follows the typing, a moment after the User stops.
  useEffect(() => {
    if (target === null || (preview && preview.target === target)) return;
    const timer = setTimeout(() => void runPreview(target), PREVIEW_DELAY_MS);
    return () => clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- runs again only when the typed target changes
  }, [target]);

  const direction = fresh ? directionWhyNot(preview.direction, can) : null;
  const needsJustification = fresh && preview.justificationRequired && justification.trim() === "";
  const applyWhy = !fresh
    ? m["applyWhy.preview"]
    : direction
      ? m[`applyWhy.${direction}`]
      : needsJustification
        ? m["applyWhy.justification"]
        : undefined;

  async function apply() {
    if (!fresh || applyWhy || applying) return;
    const totalsAfter = preview.totals;
    if (
      netBefore !== null &&
      totalsAfter?.feesNet !== null &&
      totalsAfter?.feesNet !== undefined &&
      !totalsAfter.recalculating &&
      totalsAfter.feesNet === netBefore &&
      preview.grossAfter !== preview.grossBefore &&
      !(await confirm({
        title: m.netUnchangedTitle,
        description: format(m.netUnchangedBody, { net: amount(netBefore) }),
        confirmLabel: m.apply,
      }))
    )
      return;
    setApplying(true);
    setError(null);
    const r = await api.post<EditTotalResult>(
      `/api/prebills/${prebillId}/edit-total`,
      editTotalBody(scope, preview.target, {
        preview: false,
        sectionVersions: preview.sectionVersions,
        justification,
      }),
      { "Idempotency-Key": crypto.randomUUID() },
    );
    setApplying(false);
    if (!r.ok) {
      if (r.code === "stale") {
        // Another reviewer saved: the preview the User saw is no longer what would be saved. Show the current one.
        setPreview(null);
        void runPreview(preview.target, m["error.stale"]);
        return;
      }
      setError(errorText(r));
      return;
    }
    const done = r.data;
    const residue = residueOf(done);
    const parts = [
      format(m.applied, {
        before: amount(done.grossBefore),
        after: amount(done.grossAfter),
        n: String(done.adjusted),
      }),
    ];
    if (!residue.exact)
      parts.push(format(m.appliedResidue, { target: amount(done.target), inc: String(done.increment) }));
    onApplied({ result: done, text: parts.join(" ") });
  }

  const shownGross = preview?.grossBefore ?? (typeof fetched === "number" ? fetched : null);
  const intro = introOf(scope);
  const introText = [
    format(m[intro.key], { ...intro.values, ...(intro.values.n ? { n: count(Number(intro.values.n)) } : {}) }),
    scope.scope === "line" ? null : m["intro.kept"],
  ]
    .filter(Boolean)
    .join(" ");
  return (
    <Dialog
      open
      onOpenChange={(o) => !o && onClose()}
      title={title}
      description={introText}
      closeLabel={m.close}
      className="max-w-3xl"
      tour="edit-total-dialog"
      footer={
        <>
          <Button type="button" variant="outline" onClick={onClose}>
            {m.cancel}
          </Button>
          <span title={applyWhy}>
            <Button
              type="button"
              disabled={applyWhy !== undefined || applying || calculating}
              aria-description={applyWhy}
              onClick={() => void apply()}
              data-testid="edit-total-apply"
            >
              {applying ? m.applying : m.apply}
            </Button>
          </span>
        </>
      }
    >
      {confirmDialog}
      <p className="text-sm" data-testid="edit-total-current">
        <span className="text-muted-foreground">{m.current}: </span>
        <span className="font-semibold tabular-nums">
          {shownGross !== null
            ? amount(shownGross)
            : fetched === "loading"
              ? m.currentLoading
              : typeof fetched === "object"
                ? "—"
                : m.currentUnknown}
        </span>
      </p>
      {typeof fetched === "object" && (
        <p className="text-sm text-muted-foreground" role="status" data-testid="edit-total-too-large">
          {format(m["why.too-large"], { n: count(fetched.tooMany) })}
        </p>
      )}
      <form
        className="flex flex-wrap items-end gap-2"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          if (target !== null) void runPreview(target);
        }}
      >
        <Field
          id="edit-total-target"
          label={format(m.target, { currency })}
          help={m.targetHelp}
          required
          error={invalid ? format(m.invalidTarget, { example: amount(1234.5) }) : undefined}
          className="min-w-56 flex-1"
        >
          <Input
            value={text}
            inputMode="decimal"
            autoComplete="off"
            autoFocus
            onChange={(e) => setText(e.target.value)}
            data-testid="edit-total-target"
          />
        </Field>
        <Button
          type="submit"
          variant="outline"
          disabled={target === null || calculating}
          title={target === null ? format(m.invalidTarget, { example: amount(1234.5) }) : undefined}
          data-testid="edit-total-calculate"
        >
          {calculating ? m.calculating : m.calculate}
        </Button>
      </form>

      {error && (
        <div role="alert" data-testid="edit-total-error">
          <Banner error>{error}</Banner>
        </div>
      )}
      {preview && !fresh && !calculating && (
        <p className="text-xs text-muted-foreground" role="status">
          {m.previewStale}
        </p>
      )}
      {preview && <PreviewPanel preview={preview} m={m} format={format} amount={amount} date={date} dim={!fresh} />}

      {fresh && preview.justificationRequired && (
        <Field id="edit-total-justification" label={m.justification} help={m.justificationHelp} required>
          <Textarea
            value={justification}
            maxLength={JUSTIFICATION_MAX}
            rows={3}
            onChange={(e) => setJustification(e.target.value)}
            data-testid="edit-total-justification"
          />
        </Field>
      )}
      {applyWhy && fresh && (
        <p className="text-xs text-muted-foreground" data-testid="edit-total-apply-why">
          {applyWhy}
        </p>
      )}
    </Dialog>
  );
}

function PreviewPanel({
  preview,
  m,
  format,
  amount,
  date,
  dim,
}: {
  preview: EditTotalResult;
  m: EditTotalMessages;
  format: (template: string, values: Record<string, string>) => string;
  amount: (value: number) => string;
  date: (iso: string) => string;
  dim: boolean;
}) {
  const residue = residueOf(preview);
  const changes = firstOf(preview.changes, ROWS_SHOWN);
  const kept = firstOf(preview.protected, ROWS_SHOWN);
  const sections = firstOf(preview.sections, SECTIONS_SHOWN);
  const codes = new Map<string, string>();
  for (const c of preview.changes) codes.set(c.matterId, c.matterCode);
  for (const p of preview.protected) codes.set(p.matterId, p.matterCode);
  const reasonText = (reason: string) =>
    (PROTECTED_REASONS as readonly string[]).includes(reason)
      ? m[`reason.${reason}` as keyof EditTotalMessages]
      : m["reason.other"];
  const more = (n: number) =>
    n > 0 && <p className="text-xs text-muted-foreground">{format(m.more, { n: String(n) })}</p>;

  return (
    <section
      aria-label={m.previewTitle}
      aria-busy={dim}
      className={dim ? "flex flex-col gap-2 opacity-60" : "flex flex-col gap-2"}
      data-testid="edit-total-preview"
    >
      <p className="text-sm font-semibold" role="status" data-testid="edit-total-residue">
        {residue.exact
          ? format(m.exact, { after: amount(preview.grossAfter) })
          : format(m.residue, {
              after: amount(preview.grossAfter),
              target: amount(preview.target),
              sign: residue.sign,
              diff: amount(residue.amount),
              n: String(preview.increment),
            })}
      </p>
      <p className="text-sm text-muted-foreground">
        {format(m.grossLine, { before: amount(preview.grossBefore), after: amount(preview.grossAfter) })}{" "}
        {format(m.adjusted, { n: String(preview.adjusted) })}
      </p>
      {preview.protectedCount > 0 && preview.target < preview.protectedAmount && (
        <p className="text-sm text-[var(--ds-foreground-warning)]">
          {format(m.belowProtected, { amount: amount(preview.protectedAmount) })}
        </p>
      )}

      {changes.shown.length > 0 && (
        <>
          <h3 className="text-xs font-semibold text-muted-foreground uppercase">{m.changesTitle}</h3>
          <Table data-testid="edit-total-changes">
            <thead>
              <tr>
                <Th>{m.colMatter}</Th>
                <Th>{m.colProfessional}</Th>
                <Th>{m.colDay}</Th>
                <Th className="text-right">{m.colTime}</Th>
                <Th className="text-right">{m.colValue}</Th>
              </tr>
            </thead>
            <tbody>
              {changes.shown.map((c) => (
                <tr key={c.lineId} data-testid="edit-total-change">
                  <Td className="tabular-nums">{c.matterCode}</Td>
                  <Td>{c.professionalName}</Td>
                  <Td className="tabular-nums">{date(c.day)}</Td>
                  <Td className="text-right tabular-nums">
                    {formatDuration(c.minutesBefore)} → {formatDuration(c.minutesAfter)}
                  </Td>
                  <Td className="text-right tabular-nums">
                    {amount(c.valueBefore)} → {amount(c.valueAfter)}
                  </Td>
                </tr>
              ))}
            </tbody>
          </Table>
          {more(Math.max(changes.more, preview.adjusted - changes.shown.length))}
        </>
      )}

      {kept.shown.length > 0 && (
        <>
          <h3 className="text-xs font-semibold text-muted-foreground uppercase">
            {format(m.protectedTitle, {
              n: String(preview.protectedCount),
              amount: amount(preview.protectedAmount),
            })}
          </h3>
          <Table data-testid="edit-total-protected">
            <thead>
              <tr>
                <Th>{m.colMatter}</Th>
                <Th>{m.colProfessional}</Th>
                <Th>{m.colDay}</Th>
                <Th className="text-right">{m.colTime}</Th>
                <Th className="text-right">{m.colValue}</Th>
                <Th>{m.colReason}</Th>
              </tr>
            </thead>
            <tbody>
              {kept.shown.map((p) => (
                <tr key={p.lineId}>
                  <Td className="tabular-nums">{p.matterCode}</Td>
                  <Td>{p.professionalName}</Td>
                  <Td className="tabular-nums">{date(p.day)}</Td>
                  <Td className="text-right tabular-nums">{formatDuration(p.minutes)}</Td>
                  <Td className="text-right tabular-nums">{amount(p.value)}</Td>
                  <Td className="text-xs">{reasonText(p.reason)}</Td>
                </tr>
              ))}
            </tbody>
          </Table>
          {more(preview.protectedCount - kept.shown.length)}
        </>
      )}

      {(sections.shown.length > 0 || preview.totals) && (
        <>
          <h3 className="text-xs font-semibold text-muted-foreground uppercase">{m.sectionsTitle}</h3>
          <ul className="flex flex-col gap-0.5 text-sm" data-testid="edit-total-sections">
            {sections.shown.map((s) => (
              <li key={s.matterId} className="tabular-nums">
                {format(m.sectionNet, {
                  code: codes.get(s.matterId) ?? `#${s.position}`,
                  net: s.spreadPending || s.feesNet === null ? m.recalculating : amount(s.feesNet),
                })}
              </li>
            ))}
            {sections.more > 0 && (
              <li className="text-xs text-muted-foreground">{format(m.moreSections, { n: String(sections.more) })}</li>
            )}
            {preview.totals && (
              <li className="font-semibold tabular-nums">
                {format(m.prebillNet, {
                  net:
                    preview.totals.recalculating || preview.totals.feesNet === null
                      ? m.recalculating
                      : amount(preview.totals.feesNet),
                })}
              </li>
            )}
          </ul>
        </>
      )}
    </section>
  );
}
