import { useEffect, useState } from "react";
import { useNavigate } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { useAccess } from "@/auth/access";
import { DateInput } from "@/components/ui/date-input";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { DisabledReason } from "@/components/ui/disabled-reason";
import { Field } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { previousMonth, type BatchReadiness, type PrebillBatch, type StartBatch } from "./api";
import { prebillMessages } from "./messages";
import { pickers } from "./pickers";
import { SearchPicker, type Picked } from "./search-picker";

type Criterion = "arrangements" | "clients" | "all";

const MAX_SELECTION = 500;

/** Today in the browser's calendar (yyyy-MM-dd), for the default period. */
function today(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

/**
 * "Gerar pré-faturas" (docs/specs/prebill-emission.md §3.10): arrangements, Clients or all; the fees period ("até" required,
 * "de" optional); fees only in this version. Starts a Pre-bill Batch (202) and opens its page. `arrangement` fixes the
 * selection to one arrangement ("Gerar pré-fatura" on an arrangement's page).
 */
export function GenerateDialog({
  open,
  onOpenChange,
  arrangement,
  period: fixedPeriod,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  arrangement?: Picked;
  /** Fixes the fees period (retrying "Cancelar e gerar de novo": the canceled Pre-bill's period). */
  period?: { from: string | null; to: string };
}) {
  const api = useApiClient();
  const navigate = useNavigate();
  const { can } = useAccess();
  const { m, format } = useI18n(prebillMessages);
  const period = previousMonth(today());
  const canSearchArrangements = can("billing-arrangements.view") || can("billing-arrangements.edit");
  const [criterion, setCriterion] = useState<Criterion>(
    arrangement || canSearchArrangements ? "arrangements" : "clients",
  );
  const [chosen, setChosen] = useState<Picked[]>(arrangement ? [arrangement] : []);
  const [from, setFrom] = useState(fixedPeriod ? (fixedPeriod.from ?? "") : period.from);
  const [to, setTo] = useState(fixedPeriod?.to ?? period.to);
  // One key per dialog: a double submit or a retried request returns the same batch (spec §3.11, Idempotency-Key).
  const [idempotencyKey] = useState(() => crypto.randomUUID());
  const [busy, setBusy] = useState(false);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState<string | null>(null);
  // ADR-0060 §3: no batch without a Default Pre-bill Reviewer who may review; asked up front so Gerar says why it is unavailable.
  const [refusal, setRefusal] = useState<string | undefined>(undefined);
  useEffect(() => {
    let live = true;
    void api.get<BatchReadiness>("/api/prebill-batches/readiness").then((r) => {
      if (live && r.ok && r.data.refusal) setRefusal(refusalText(r.data.refusal.code));
    });
    return () => {
      live = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- once, when the dialog opens
  }, [api]);

  function refusalText(code: string) {
    return code === "default-reviewer-ineligible" ? m.defaultReviewerIneligible : m.defaultReviewerRequired;
  }

  function choose(next: Criterion) {
    setCriterion(next);
    setChosen([]);
    setErrors({});
  }

  function add(picked: Picked) {
    setChosen((c) => (c.some((x) => x.id === picked.id) ? c : [...c, picked]));
  }

  function validate(): Record<string, string> {
    const found: Record<string, string> = {};
    if (criterion !== "all" && chosen.length === 0) found.criteria = m.chooseOne;
    if (chosen.length > MAX_SELECTION) found.criteria = m.tooMany;
    if (!to) found.feesTo = m.feesToRequired;
    else if (from && from > to) found.feesFrom = m.periodInvalid;
    return found;
  }

  function problemsToErrors(problems: ApiProblem[]): Record<string, string> {
    const found: Record<string, string> = {};
    for (const p of problems) {
      const key = p.path === "arrangementIds" || p.path === "clientIds" ? "criteria" : p.path;
      found[key] =
        p.code === "too-many"
          ? m.tooMany
          : p.code === "after-to"
            ? m.periodInvalid
            : p.code === "required"
              ? m.feesToRequired
              : p.code === "one-criterion"
                ? m.chooseOne
                : p.message;
    }
    return found;
  }

  async function submit() {
    setFailure(null);
    const found = validate();
    setErrors(found);
    if (Object.keys(found).length > 0) return;
    const ids = chosen.map((c) => c.id);
    const body: StartBatch = {
      ...(criterion === "arrangements" ? { arrangementIds: ids } : {}),
      ...(criterion === "clients" ? { clientIds: ids } : {}),
      ...(criterion === "all" ? { all: true } : {}),
      feesFrom: from || null,
      feesTo: to,
      itemKinds: ["Fees"],
    };
    setBusy(true);
    const r = await api
      .post<PrebillBatch>("/api/prebill-batches", body, { "Idempotency-Key": idempotencyKey })
      .finally(() => setBusy(false));
    if (!r.ok) {
      if (r.status === 409) setFailure(m.inBatch);
      else if (r.problems.some((p) => p.code.startsWith("default-reviewer-")))
        setFailure(refusalText(r.problems.find((p) => p.code.startsWith("default-reviewer-"))?.code ?? ""));
      else if (r.status === 422) setErrors(problemsToErrors(r.problems));
      else setFailure(m.actionError);
      return;
    }
    onOpenChange(false);
    navigate(`/prebill-batches/${r.data.id}`, { state: { started: r.data.number } });
  }

  const options: { value: Criterion; label: string; disabled?: boolean; title?: string }[] = [
    {
      value: "arrangements",
      label: m.criterionArrangements,
      disabled: !canSearchArrangements && !arrangement,
      title: canSearchArrangements ? undefined : m.noArrangementsView,
    },
    { value: "clients", label: m.criterionClients },
    { value: "all", label: m.criterionAll },
  ];

  return (
    <Dialog
      open={open}
      onOpenChange={onOpenChange}
      title={m.generateTitle}
      description={m.generateBody}
      closeLabel={m.close}
      tour="prebills-generate-dialog"
      footer={
        <>
          <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
            {m.back}
          </Button>
          <DisabledReason reason={refusal}>
            <Button type="submit" form="prebills-generate" disabled={busy} data-testid="prebills-generate-start">
              <Icon name="play_arrow" size="sm" /> {m.start}
            </Button>
          </DisabledReason>
        </>
      }
    >
      <form
        id="prebills-generate"
        className="flex flex-col gap-4"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          void submit();
        }}
      >
        {failure && (
          <p role="alert" className="text-sm text-destructive">
            {failure}
          </p>
        )}
        {!arrangement && (
          <fieldset className="flex flex-col gap-2">
            <legend className="mb-1 text-xs font-semibold tracking-[0.06em]">{m.criterion}</legend>
            {options.map((o) => (
              <label key={o.value} className="flex items-center gap-2 text-sm" title={o.title}>
                <input
                  type="radio"
                  name="prebills-criterion"
                  value={o.value}
                  checked={criterion === o.value}
                  disabled={o.disabled}
                  onChange={() => choose(o.value)}
                  className="accent-[var(--primary)]"
                />
                {o.label}
                {o.disabled && o.title && <span className="text-xs text-muted-foreground">({o.title})</span>}
              </label>
            ))}
          </fieldset>
        )}

        {criterion !== "all" && (
          <div className="flex flex-col gap-2">
            {!arrangement &&
              (criterion === "arrangements" ? (
                <SearchPicker
                  key="arrangements"
                  id="prebills-pick"
                  label={m.pickArrangement}
                  {...pickers.arrangements}
                  onPick={add}
                />
              ) : (
                <SearchPicker key="clients" id="prebills-pick" label={m.pickClient} {...pickers.clients} onPick={add} />
              ))}
            {chosen.length === 0 ? (
              <p className="text-xs text-muted-foreground">{m.selectedNone}</p>
            ) : (
              <ul className="flex flex-wrap gap-2" data-testid="prebills-chosen">
                {chosen.map((c) => (
                  <li key={c.id} className="inline-flex items-center gap-1 rounded-full border px-3 py-1 text-xs">
                    {c.label}
                    {!arrangement && (
                      <button
                        type="button"
                        aria-label={format(m.remove, { name: c.label })}
                        className="ml-1 rounded-full hover:bg-muted"
                        onClick={() => setChosen((all) => all.filter((x) => x.id !== c.id))}
                      >
                        <Icon name="close" size="sm" />
                      </button>
                    )}
                  </li>
                ))}
              </ul>
            )}
            {errors.criteria && (
              <p role="alert" className="text-xs text-destructive">
                {errors.criteria}
              </p>
            )}
          </div>
        )}

        <div className="grid gap-3 sm:grid-cols-2">
          <Field id="prebills-fees-from" label={m.feesFrom} help={m.feesFromHelp} error={errors.feesFrom}>
            <DateInput value={from} readOnly={!!fixedPeriod} onChange={(e) => setFrom(e.target.value)} />
          </Field>
          <Field id="prebills-fees-to" label={m.feesTo} required error={errors.feesTo}>
            <DateInput value={to} readOnly={!!fixedPeriod} onChange={(e) => setTo(e.target.value)} />
          </Field>
        </div>
        <div className="flex flex-col gap-1">
          <span className="text-xs font-semibold tracking-[0.06em]">{m.itemKinds}</span>
          <label className="flex items-start gap-2 text-sm">
            <input type="checkbox" checked disabled className="mt-1 size-4 accent-[var(--primary)]" />
            {m.feesOnly}
          </label>
          {errors.itemKinds && (
            <p role="alert" className="text-xs text-destructive">
              {errors.itemKinds}
            </p>
          )}
        </div>
      </form>
    </Dialog>
  );
}
