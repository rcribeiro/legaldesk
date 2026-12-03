import { type ReactNode, useEffect, useState } from "react";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { DateInput } from "@/components/ui/date-input";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Checkbox, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { CurrencyPicker } from "@/components/currency/currency-picker";

import type { Arrangement, Instalment, InstalmentPage, InstalmentPreview } from "./api";
import { formatDecimalInput, parseDecimalInput } from "./decimal-input";
import type { CorrectionIndex } from "@/features/indicators/indicators";
import { useApi } from "@/useApi";

import { correctionNever, correctionUnderAYear, type FixedFeeRow } from "./fixed-fee-rows";
import { billingMessages } from "./messages";

/**
 * The fixed-fee terms of an arrangement (spec §4.1), saved with the arrangement. The instalments are generated from them
 * (see {@link InstalmentsPanel}).
 */
export function FixedFeeTermsEditor({
  value,
  onChange,
  needApproval,
  onNeedApproval,
  errors,
  disabled,
  amountsHidden,
}: {
  value: FixedFeeRow;
  onChange: (value: FixedFeeRow) => void;
  needApproval: boolean;
  onNeedApproval: (value: boolean) => void;
  errors: Record<string, string>;
  disabled?: boolean;
  /** Without billing.view-amounts: the amount isn't shown, and saving keeps it. */
  amountsHidden?: boolean;
}) {
  const { m } = useI18n(billingMessages);
  const set = (patch: Partial<FixedFeeRow>) => onChange({ ...value, ...patch });
  // The firm's Correction Indexes (Indicators): the active ones, and the one the arrangement already holds.
  const indexes = useApi<CorrectionIndex[]>(value.correction === "Index" ? "/api/correction-indexes" : null);
  const indexOptions =
    indexes.status === "ok" ? indexes.data.filter((i) => i.active || i.code === value.correctionIndex) : [];
  const field = (key: keyof FixedFeeRow, label: string, input: ReactNode) => (
    <label className="flex flex-col gap-1 text-xs">
      {label}
      {input}
      {errors[`fixedFee.${key}`] && (
        <span role="alert" className="text-destructive">
          {errors[`fixedFee.${key}`]}
        </span>
      )}
    </label>
  );
  return (
    <fieldset className="flex flex-col gap-3" data-tour="arrangement-fixed-fee" disabled={disabled}>
      <legend className="mb-1 text-sm font-semibold">{m.fixedFee}</legend>
      <p className="text-xs text-muted-foreground">{m.fixedFeeHelp}</p>
      <div className="grid gap-3 md:grid-cols-4">
        {field(
          "currency",
          m.currency,
          <CurrencyPicker
            optional
            aria-label={m.currency}
            value={value.currency}
            onChange={(currency) => set({ currency })}
            disabled={disabled}
          />,
        )}
        {field(
          "baseValue",
          m.fixedBaseValue,
          <>
            <Input
              inputMode="decimal"
              value={amountsHidden ? "" : value.baseValue}
              disabled={amountsHidden}
              placeholder={amountsHidden ? m.amountHidden : undefined}
              aria-describedby="fixed-base-value-read"
              onChange={(e) => set({ baseValue: e.target.value })}
            />
            <ReadBack id="fixed-base-value-read" text={value.baseValue} currency={value.currency || "BRL"} />
          </>,
        )}
        {field(
          "baseDate",
          m.fixedBaseDate,
          <DateInput value={value.baseDate} onChange={(e) => set({ baseDate: e.target.value })} />,
        )}
        {field(
          "periodicityMonths",
          m.fixedPeriodicity,
          <Input
            type="number"
            min="1"
            max="120"
            value={value.periodicityMonths}
            onChange={(e) => set({ periodicityMonths: e.target.value })}
          />,
        )}
        {field(
          "referenceStart",
          m.fixedReferenceStart,
          <DateInput value={value.referenceStart} onChange={(e) => set({ referenceStart: e.target.value })} />,
        )}
        {field(
          "referenceEnd",
          m.fixedReferenceEnd,
          <DateInput value={value.referenceEnd} onChange={(e) => set({ referenceEnd: e.target.value })} />,
        )}
        {field(
          "firstDueDate",
          m.fixedFirstDueDate,
          <DateInput value={value.firstDueDate} onChange={(e) => set({ firstDueDate: e.target.value })} />,
        )}
        {field(
          "correction",
          m.fixedCorrection,
          <Select
            value={value.correction}
            onChange={(e) => set({ correction: e.target.value as FixedFeeRow["correction"] })}
          >
            <option value="None">{m["fixedCorrection.None"]}</option>
            <option value="Index">{m["fixedCorrection.Index"]}</option>
            <option value="ConversionTable">{m["fixedCorrection.ConversionTable"]}</option>
          </Select>,
        )}
        {value.correction === "Index" &&
          field(
            "correctionIndex",
            m.fixedCorrectionIndex,
            <Select
              value={value.correctionIndex}
              data-tour="arrangement-correction-index"
              onChange={(e) => set({ correctionIndex: e.target.value })}
            >
              <option value="">{m.fixedCorrectionIndexChoose}</option>
              {value.correctionIndex && !indexOptions.some((i) => i.code === value.correctionIndex) && (
                <option value={value.correctionIndex}>{value.correctionIndex}</option>
              )}
              {indexOptions.map((i) => (
                <option key={i.id} value={i.code}>
                  {i.code} — {i.name}
                </option>
              ))}
            </Select>,
          )}
        {value.correction === "ConversionTable" &&
          field(
            "correctionRateFrom",
            m.fixedCorrectionRateFrom,
            <CurrencyPicker
              optional
              aria-label={m.fixedCorrectionRateFrom}
              value={value.correctionRateFrom}
              onChange={(correctionRateFrom) => set({ correctionRateFrom })}
              disabled={disabled}
            />,
          )}
        {value.correction === "ConversionTable" &&
          field(
            "correctionRateTo",
            m.fixedCorrectionRateTo,
            <CurrencyPicker
              optional
              aria-label={m.fixedCorrectionRateTo}
              value={value.correctionRateTo}
              onChange={(correctionRateTo) => set({ correctionRateTo })}
              disabled={disabled}
            />,
          )}
        {value.correction === "Index" &&
          field(
            "correctionPeriodicityMonths",
            m.fixedCorrectionPeriodicity,
            <Input
              type="number"
              min="1"
              max="120"
              value={value.correctionPeriodicityMonths}
              onChange={(e) => set({ correctionPeriodicityMonths: e.target.value })}
            />,
          )}
        {value.correction !== "None" && (
          <p className="text-xs text-muted-foreground md:col-span-4" data-testid="fixed-correction-help">
            {value.correction === "Index" ? m.fixedCorrectionIndexHelp : m.fixedCorrectionRateHelp}
          </p>
        )}
        {correctionNever(value) && (
          <p role="status" className="text-xs text-muted-foreground md:col-span-4" data-testid="fixed-correction-never">
            {m.fixedCorrectionNever}
          </p>
        )}
        {correctionUnderAYear(value) && (
          <p
            role="status"
            className="flex items-start gap-1 text-xs text-warning md:col-span-4"
            data-testid="fixed-correction-under-a-year"
          >
            <Icon name="warning" size="sm" /> {m.fixedCorrectionUnderAYear}
          </p>
        )}
        <div className="md:col-span-2">
          {field(
            "description",
            m.fixedDescription,
            <Input maxLength={200} value={value.description} onChange={(e) => set({ description: e.target.value })} />,
          )}
        </div>
      </div>
      <div className="flex flex-wrap gap-4 text-sm">
        <label className="flex items-center gap-2">
          <Checkbox checked={value.openEnded} onChange={(e) => set({ openEnded: e.target.checked })} />
          {m.fixedOpenEnded}
        </label>
        <label className="flex items-center gap-2">
          <Checkbox checked={value.billAtMatterEnd} onChange={(e) => set({ billAtMatterEnd: e.target.checked })} />
          {m.fixedBillAtMatterEnd}
        </label>
        <label className="flex items-center gap-2">
          <Checkbox checked={needApproval} onChange={(e) => onNeedApproval(e.target.checked)} />
          {m.instalmentsNeedApproval}
        </label>
      </div>
    </fieldset>
  );
}

/** An arrangement's instalments (spec §4.1): generate, approve, change the value or due date, delete pending ones. */
export function InstalmentsPanel({
  arrangement,
  canEdit,
  onChanged,
}: {
  arrangement: Arrangement;
  canEdit: boolean;
  onChanged: (text: string) => void;
}) {
  const api = useApiClient();
  const { m, money, date, format, locale } = useI18n(billingMessages);
  const { m: pm } = useI18n(problemMessages);
  const { confirm, dialog } = useConfirm();
  const [page, setPage] = useState<InstalmentPage | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [editing, setEditing] = useState<{ id: string; dueDate: string; baseValue: string } | null>(null);
  const [refresh, setRefresh] = useState(0);
  const base = `/api/billing-arrangements/${arrangement.id}/instalments`;

  useEffect(() => {
    void api.get<InstalmentPage>(`${base}?pageSize=200`).then((r) => r.ok && setPage(r.data));
  }, [api, base, refresh, arrangement.version]);

  const done = (text: string) => {
    setFailure(null);
    setEditing(null);
    setRefresh((r) => r + 1);
    onChanged(text);
  };
  const fail = (problems: ApiProblem[], message: string) => {
    const p = problems[0];
    setFailure(p ? (p.code in pm ? pm[p.code as keyof typeof pm] : p.message) : message);
  };

  async function generate() {
    // What would be generated, shown before it is (SISJURI's rule: due dates up to the reference end; owner decision 2026-12-02).
    const preview = await api.get<InstalmentPreview>(`${base}/preview`);
    if (!preview.ok) {
      const code = preview.problems[0]?.code;
      if (code === "no-instalments") return setFailure(m.previewNone);
      if (code === "pending-instalments") return setFailure(m.generateDisabled);
      return fail(preview.problems, preview.message);
    }
    const p = preview.data;
    const items = p.items;
    const ok = await confirm({
      title: m.previewTitle,
      description: (
        <span className="flex flex-col gap-2" data-testid="instalments-preview">
          <span>
            {format(m.previewIntro, {
              count: String(items.length),
              matter: p.matterCode ?? "",
              first: date(items[0]!.dueDate),
              last: date(items[items.length - 1]!.dueDate),
              end: date(p.referenceEnd),
            })}
          </span>
          <span className="block max-h-64 overflow-y-auto rounded border">
            <table className="w-full text-xs">
              <thead className="bg-muted text-left text-muted-foreground">
                <tr>
                  <th className="px-2 py-1">{m.instalmentNumber}</th>
                  <th className="px-2 py-1">{m.instalmentReference}</th>
                  <th className="px-2 py-1">{m.instalmentDue}</th>
                  <th className="px-2 py-1 text-right">{m.instalmentValue}</th>
                </tr>
              </thead>
              <tbody>
                {items.map((i) => (
                  <tr key={i.number} className="border-t">
                    <td className="px-2 py-1">{i.number}</td>
                    <td className="px-2 py-1">
                      {date(i.referenceStart)} – {date(i.referenceEnd)}
                    </td>
                    <td className="px-2 py-1">{date(i.dueDate)}</td>
                    <td className="px-2 py-1 text-right">{i.value === null ? "—" : money(i.value, p.currency)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </span>
        </span>
      ),
      confirmLabel: m.confirmGenerate,
    });
    if (!ok) return;
    const r = await api.post<InstalmentPage>(`${base}/generate`, { version: arrangement.version });
    if (!r.ok) return fail(r.problems, r.message);
    done(format(m.instalmentsGenerated, { count: String(r.data.items.length) }));
  }

  async function approve(i: Instalment, approved: boolean) {
    const r = await api.post<Instalment>(`${base}/${i.id}/${approved ? "approve" : "unapprove"}`, {
      version: i.version,
    });
    if (!r.ok) return fail(r.problems, r.message);
    done(approved ? m.instalmentApproved : m.instalmentUnapproved);
  }

  async function remove(i: Instalment) {
    if (
      !(await confirm({
        title: m.deleteInstalment,
        description: format(m.deleteInstalmentConfirm, { number: String(i.number), due: date(i.dueDate) }),
        confirmLabel: m.deleteInstalment,
        destructive: true,
      }))
    )
      return;
    const r = await api.del(`${base}/${i.id}?version=${i.version}`);
    if (!r.ok) return fail(r.problems, r.message);
    done(m.instalmentDeleted);
  }

  async function save(i: Instalment) {
    if (!editing) return;
    const value = parseDecimalInput(editing.baseValue, locale);
    if (value === null || Number.isNaN(value)) return setFailure(m.invalidNumber);
    const r = await api.put<Instalment>(`${base}/${i.id}`, {
      version: i.version,
      matterId: i.matterId,
      referenceStart: i.referenceStart,
      referenceEnd: i.referenceEnd,
      dueDate: editing.dueDate,
      baseValue: value,
      description: i.description,
      reviewNote: i.reviewNote,
    });
    if (!r.ok) return fail(r.problems, r.message);
    done(m.instalmentSaved);
  }

  const items = page?.items ?? [];
  const pending = page?.counts.Pending ?? 0;
  return (
    <section className="flex flex-col gap-3" aria-labelledby="instalments-heading" data-tour="arrangement-instalments">
      {dialog}
      <div className="flex flex-wrap items-center gap-2">
        <h2 id="instalments-heading" className="text-base font-semibold">
          {m.instalments}
        </h2>
        {canEdit && (
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="ml-auto"
            disabled={pending > 0}
            title={pending > 0 ? m.generateDisabled : undefined}
            onClick={() => void generate()}
          >
            <Icon name="event_repeat" /> {m.generateInstalments}
          </Button>
        )}
      </div>
      {canEdit && pending > 0 && <p className="text-xs text-muted-foreground">{m.generateDisabled}</p>}
      {failure && (
        <p role="alert" className="text-sm text-destructive">
          {failure}
        </p>
      )}
      {page && items.length === 0 && <p className="text-sm text-muted-foreground">{m.noInstalments}</p>}
      {items.length > 0 && (
        <div className="overflow-x-auto rounded-lg border">
          <table className="w-full min-w-[48rem] text-sm">
            <thead className="bg-muted text-left text-xs text-muted-foreground">
              <tr>
                <th className="px-3 py-2">{m.instalmentNumber}</th>
                <th className="px-3 py-2">{m.matter}</th>
                <th className="px-3 py-2">{m.instalmentReference}</th>
                <th className="px-3 py-2">{m.instalmentDue}</th>
                <th className="px-3 py-2 text-right">{m.instalmentValue}</th>
                <th className="px-3 py-2">{m.instalmentStatus}</th>
                <th className="px-3 py-2">
                  <span className="sr-only">{m.instalmentActions}</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {items.map((i) => {
                const isEditing = editing?.id === i.id;
                const lockedWhy = format(m.instalmentLockedWhy, { status: m[`instalmentStatus.${i.status}`] });
                return (
                  <tr key={i.id} className="border-t">
                    <td className="px-3 py-2 tabular-nums">{i.number}</td>
                    <td className="px-3 py-2" title={i.matterTitle ?? undefined}>
                      {i.matterCode ?? i.matterNumber}
                    </td>
                    <td className="px-3 py-2 tabular-nums">
                      {date(i.referenceStart)} – {date(i.referenceEnd)}
                    </td>
                    <td className="px-3 py-2 tabular-nums">
                      {isEditing ? (
                        <DateInput
                          aria-label={`${m.instalmentDue} ${i.number}`}
                          value={editing.dueDate}
                          onChange={(e) => setEditing({ ...editing, dueDate: e.target.value })}
                        />
                      ) : (
                        date(i.dueDate)
                      )}
                    </td>
                    <td className="px-3 py-2 text-right tabular-nums">
                      {isEditing ? (
                        <span className="flex flex-col items-end gap-1">
                          <Input
                            inputMode="decimal"
                            aria-label={`${m.instalmentValue} ${i.number}`}
                            value={editing.baseValue}
                            aria-describedby={`instalment-value-read-${i.number}`}
                            onChange={(e) => setEditing({ ...editing, baseValue: e.target.value })}
                          />
                          <ReadBack
                            id={`instalment-value-read-${i.number}`}
                            text={editing.baseValue}
                            currency={i.currency}
                          />
                        </span>
                      ) : i.baseValue === null ? (
                        "—"
                      ) : (
                        money(i.baseValue, i.currency)
                      )}
                    </td>
                    <td className="px-3 py-2">
                      <span className="flex flex-wrap gap-1">
                        <Badge tone={i.status === "Pending" ? "neutral" : "success"}>
                          {m[`instalmentStatus.${i.status}`]}
                        </Badge>
                        {arrangement.instalmentsNeedApproval && i.approved && (
                          <Badge tone="success">{m.instalmentApprovedBadge}</Badge>
                        )}
                        {arrangement.instalmentsNeedApproval && !i.approved && i.status === "Pending" && (
                          <Badge tone="warning">{m.instalmentNotApproved}</Badge>
                        )}
                      </span>
                    </td>
                    <td className="px-3 py-2">
                      {canEdit && (
                        <span className="flex justify-end gap-1">
                          {isEditing ? (
                            <>
                              <Button type="button" size="sm" onClick={() => void save(i)}>
                                {m.save}
                              </Button>
                              <Button type="button" size="sm" variant="ghost" onClick={() => setEditing(null)}>
                                {m.cancel}
                              </Button>
                            </>
                          ) : (
                            <>
                              {arrangement.instalmentsNeedApproval && (
                                <Button
                                  type="button"
                                  size="sm"
                                  variant="ghost"
                                  disabled={i.locked}
                                  title={i.locked ? lockedWhy : undefined}
                                  onClick={() => void approve(i, !i.approved)}
                                >
                                  {i.approved ? m.unapproveInstalment : m.approveInstalment}
                                </Button>
                              )}
                              <Button
                                type="button"
                                size="sm"
                                variant="ghost"
                                aria-label={`${m.editInstalment} ${i.number}`}
                                disabled={i.locked || i.baseValue === null}
                                title={
                                  i.locked ? lockedWhy : i.baseValue === null ? m.amountsHiddenWhy : m.editInstalment
                                }
                                onClick={() =>
                                  i.baseValue !== null &&
                                  setEditing({
                                    id: i.id,
                                    dueDate: i.dueDate,
                                    baseValue: formatDecimalInput(i.baseValue, locale),
                                  })
                                }
                              >
                                <Icon name="edit" size="sm" />
                              </Button>
                              <Button
                                type="button"
                                size="sm"
                                variant="ghost"
                                aria-label={`${m.deleteInstalment} ${i.number}`}
                                disabled={i.locked}
                                title={i.locked ? lockedWhy : m.deleteInstalment}
                                onClick={() => void remove(i)}
                              >
                                <Icon name="delete" size="sm" />
                              </Button>
                            </>
                          )}
                        </span>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

/** Shows how a typed amount was read ("= R$ 5.000,00"), or that it isn't a number in the User's language. */
function ReadBack({ id, text, currency }: { id: string; text: string; currency: string }) {
  const { m, money, locale } = useI18n(billingMessages);
  const value = parseDecimalInput(text, locale);
  if (value === null) return null;
  return (
    <span
      id={id}
      className={`text-xs ${Number.isNaN(value) ? "text-destructive" : "text-muted-foreground"}`}
      aria-live="polite"
    >
      {Number.isNaN(value) ? m.invalidNumber : `= ${money(value, /^[A-Z]{3}$/.test(currency) ? currency : "BRL")}`}
    </span>
  );
}
