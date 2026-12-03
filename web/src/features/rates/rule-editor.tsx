import { useCallback, useState } from "react";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { RecordPicker, type PickerOption } from "@/components/record-picker";
import { Button } from "@/components/ui/button";
import { Field, Input, Select, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { MonthInput } from "@/components/ui/month-input";
import { firmMonth } from "@/features/billing-arrangements/firm-month";
import { ProfessionalPicker } from "@/features/professionals/professional-picker";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";
import { CurrencyPicker } from "@/components/currency/currency-picker";

import {
  monthOf,
  parseRate,
  RATE_ADJUSTMENTS,
  RATE_SCOPES,
  type RateAdjustment,
  type RateCategory,
  type RateCombine,
  type RateRef,
  type RateRule,
  type RateScope,
  type RateTableSummary,
  type RateTarget,
} from "./api";
import { ratesMessages } from "./messages";
import { ruleMessages } from "./rule-messages";

type Draft = {
  scopeKind: RateScope;
  scope: PickerOption | null;
  targetKind: RateTarget;
  target: PickerOption | null;
  adjustment: RateAdjustment;
  value: string;
  currency: string;
  combine: RateCombine;
  invoiceCategoryId: string;
  start: string;
  end: string;
  note: string;
};

const option = (r: RateRef): PickerOption => ({ id: r.id, label: `${r.code} – ${r.name}` });

/**
 * Creates or edits a Rate Rule (docs/specs/rates-and-valuation.md, "Rate Rule"): where it applies, whose rate, the adjustment,
 * the months. Relative adjustments are the default (ADR-0039 §8). `fixedScope` locks the scope (the Matter's and Client's cards).
 */
export function RuleEditor({
  rule,
  fixedScope,
  onSaved,
  onCancel,
}: {
  rule?: RateRule;
  fixedScope?: { kind: RateScope; ref: RateRef };
  onSaved: (rule: RateRule) => void;
  onCancel: () => void;
}) {
  const api = useApiClient();
  const { m, locale, number } = useI18n(ruleMessages);
  const { m: rm } = useI18n(ratesMessages);
  const { m: pm } = useI18n(problemMessages);
  const categories = useApi<RateCategory[]>("/api/rate-tables/categories");
  const tables = useApi<RateTableSummary[]>("/api/rate-tables");
  const [draft, setDraft] = useState<Draft>(() => ({
    scopeKind: rule?.scopeKind ?? fixedScope?.kind ?? "Client",
    scope: rule ? option(rule.scope) : fixedScope ? option(fixedScope.ref) : null,
    targetKind: rule?.targetKind ?? "Category",
    target: rule ? option(rule.target) : null,
    adjustment: rule?.adjustment ?? "AddPercent",
    value:
      rule?.adjustment === "AddPercent"
        ? number(rule.percent ?? 0, 2)
        : rule?.amount !== null && rule?.amount !== undefined
          ? number(rule.amount)
          : "",
    currency: rule?.currency ?? "",
    combine: rule?.combine ?? "Stack",
    invoiceCategoryId: rule?.invoiceCategory?.id ?? "",
    start: rule ? monthOf(rule.startMonth) : firmMonth(),
    end: rule?.endMonth ? monthOf(rule.endMonth) : "",
    note: rule?.note ?? "",
  }));
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const set = (patch: Partial<Draft>) => setDraft((d) => ({ ...d, ...patch }));

  const searchClients = useCallback(
    async (text: string) => {
      const r = await api.get<{ items: { id: string; code: string; name: string }[] }>(
        `/api/clients?pageSize=8&search=${encodeURIComponent(text)}`,
      );
      return r.ok ? r.data.items.map((c) => ({ id: c.id, label: `${c.code} – ${c.name}` })) : [];
    },
    [api],
  );
  const searchMatters = useCallback(
    async (text: string) => {
      const r = await api.get<{
        items: { id: string; code?: string; clientCode: string; number: string; title: string }[];
      }>(`/api/matters/lookup?q=${encodeURIComponent(text)}`);
      return r.ok
        ? r.data.items.map((x) => ({ id: x.id, label: `${x.code || `${x.clientCode}/${x.number}`} – ${x.title}` }))
        : [];
    },
    [api],
  );

  const message = (p: ApiProblem) =>
    ({
      "rule-overlap": m.overlap,
      "table-rule-needs-professional": m.tableNeedsProfessional,
      "category-rate-needs-professional": m.categoryRateNeedsProfessional,
      "invalid-rate": rm.invalidRate,
      "currency-required": m.currencyHelp,
    })[p.code] ?? (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);

  async function save() {
    const found: Record<string, string> = {};
    if (!draft.scope) found.scopeId = pm.required;
    if (!draft.target) found.targetId = pm.required;
    if (!draft.start) found.startMonth = pm.required;
    let amount: number | null = null;
    let percent: number | null = null;
    if (draft.adjustment !== "UseCategoryRate") {
      const text = draft.value.trim();
      const negative = text.startsWith("-") || text.startsWith("−");
      const parsed = parseRate(negative ? text.slice(1) : text, locale);
      if (parsed === null) found.value = text ? rm.invalidRate : pm.required;
      else if (draft.adjustment === "Fixed" && negative) found.value = rm.invalidRate;
      else if (draft.adjustment === "AddPercent") percent = negative ? -parsed : parsed;
      else amount = negative ? -parsed : parsed;
    }
    if (Object.keys(found).length) {
      setErrors(found);
      setBanner(pm.attention);
      return;
    }
    setBusy(true);
    const body = {
      version: rule?.version,
      scopeKind: draft.scopeKind,
      scopeId: draft.scope!.id,
      targetKind: draft.targetKind,
      targetId: draft.target!.id,
      adjustment: draft.adjustment,
      amount,
      percent,
      currency: draft.currency.trim() || null,
      combine: draft.adjustment === "AddAmount" || draft.adjustment === "AddPercent" ? draft.combine : null,
      invoiceCategoryId:
        draft.targetKind === "Professional" && draft.invoiceCategoryId ? draft.invoiceCategoryId : null,
      startMonth: `${draft.start}-01`,
      endMonth: draft.end ? `${draft.end}-01` : null,
      note: draft.note.trim() || null,
    };
    const result = rule
      ? await api.put<RateRule>(`/api/rate-rules/${rule.id}`, body)
      : await api.post<RateRule>("/api/rate-rules", body);
    setBusy(false);
    if (!result.ok) {
      setErrors(
        Object.fromEntries(
          result.problems.map((p) => [p.path === "amount" || p.path === "percent" ? "value" : p.path, message(p)]),
        ),
      );
      setBanner(result.status === 409 ? pm.conflict : result.problems.length ? pm.attention : result.message);
      return;
    }
    onSaved(result.data);
  }

  const cats = categories.status === "ok" ? categories.data : [];
  const relative = draft.adjustment === "AddAmount" || draft.adjustment === "AddPercent";

  return (
    <form
      className="grid gap-3 rounded-lg border p-4 sm:grid-cols-2 lg:grid-cols-4"
      noValidate
      data-tour="rate-rule-form"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      {banner && (
        <p role="alert" className="text-sm text-destructive sm:col-span-2 lg:col-span-4">
          {banner}
        </p>
      )}
      {!fixedScope && (
        <Field id="rule-scope-kind" label={m.scope} required>
          <Select
            value={draft.scopeKind}
            onChange={(e) => {
              const scopeKind = e.target.value as RateScope;
              set({
                scopeKind,
                scope: null,
                targetKind: scopeKind === "RateTable" ? "Professional" : draft.targetKind,
                target: null,
              });
            }}
          >
            {RATE_SCOPES.map((s) => (
              <option key={s} value={s}>
                {m[`scope.${s}`]}
              </option>
            ))}
          </Select>
        </Field>
      )}
      <Field id="rule-scope" label={m[`scope.${draft.scopeKind}`]} required error={errors.scopeId}>
        {fixedScope ? (
          <Input value={draft.scope?.label ?? ""} readOnly />
        ) : draft.scopeKind === "RateTable" ? (
          <Select
            value={draft.scope?.id ?? ""}
            onChange={(e) => {
              const t = (tables.status === "ok" ? tables.data : []).find((x) => x.id === e.target.value);
              set({ scope: t ? { id: t.id, label: `${t.code} – ${t.name}` } : null });
            }}
          >
            <option value="" />
            {(tables.status === "ok" ? tables.data : [])
              .filter((t) => t.active || t.id === draft.scope?.id)
              .map((t) => (
                <option key={t.id} value={t.id}>
                  {t.code} – {t.name} ({t.currency})
                </option>
              ))}
          </Select>
        ) : (
          <RecordPicker
            value={draft.scope}
            onChange={(scope) => set({ scope })}
            search={draft.scopeKind === "Client" ? searchClients : searchMatters}
            placeholder={draft.scopeKind === "Client" ? m.searchClient : m.searchMatter}
            clearLabel={m.clear}
          />
        )}
      </Field>
      <Field id="rule-target-kind" label={m.target} required>
        <Select
          value={draft.targetKind}
          disabled={draft.scopeKind === "RateTable"}
          onChange={(e) => {
            const targetKind = e.target.value as RateTarget;
            set({
              targetKind,
              target: null,
              adjustment:
                targetKind === "Category" && draft.adjustment === "UseCategoryRate" ? "AddPercent" : draft.adjustment,
            });
          }}
        >
          <option value="Category">{m["target.Category"]}</option>
          <option value="Professional">{m["target.Professional"]}</option>
        </Select>
      </Field>
      <Field id="rule-target" label={m[`target.${draft.targetKind}`]} required error={errors.targetId}>
        {draft.targetKind === "Category" ? (
          <Select
            value={draft.target?.id ?? ""}
            onChange={(e) => {
              const c = cats.find((x) => x.id === e.target.value);
              set({ target: c ? { id: c.id, label: `${c.code} – ${c.name}` } : null });
            }}
          >
            <option value="" />
            {cats
              .filter((c) => c.active || c.id === draft.target?.id)
              .map((c) => (
                <option key={c.id} value={c.id}>
                  {c.code} – {c.name}
                </option>
              ))}
          </Select>
        ) : (
          <ProfessionalPicker value={draft.target} onPick={(target) => set({ target })} />
        )}
      </Field>
      <Field id="rule-adjustment" label={m.adjustment} required help={m.adjustmentHelp} className="sm:col-span-2">
        <Select value={draft.adjustment} onChange={(e) => set({ adjustment: e.target.value as RateAdjustment })}>
          {RATE_ADJUSTMENTS.filter((a) => a !== "UseCategoryRate" || draft.targetKind === "Professional").map((a) => (
            <option key={a} value={a}>
              {m[`adjustment.${a}`]}
            </option>
          ))}
        </Select>
      </Field>
      {draft.adjustment !== "UseCategoryRate" && (
        <Field
          id="rule-value"
          label={draft.adjustment === "AddPercent" ? m.percent : m.amount}
          required
          error={errors.value}
        >
          <Input inputMode="decimal" value={draft.value} onChange={(e) => set({ value: e.target.value })} />
        </Field>
      )}
      {(draft.adjustment === "Fixed" || draft.adjustment === "AddAmount") && (
        <Field id="rule-currency" label={m.currency} help={m.currencyHelp} error={errors.currency}>
          <CurrencyPicker optional value={draft.currency} onChange={(currency) => set({ currency })} />
        </Field>
      )}
      {relative && (
        <Field id="rule-combine" label={m.combine} help={m.combineHelp} className="sm:col-span-2">
          <Select value={draft.combine} onChange={(e) => set({ combine: e.target.value as RateCombine })}>
            <option value="Stack">{m["combine.Stack"]}</option>
            <option value="Replace">{m["combine.Replace"]}</option>
          </Select>
        </Field>
      )}
      {draft.targetKind === "Professional" && (
        <Field
          id="rule-invoice-category"
          label={m.invoiceCategory}
          help={m.invoiceCategoryHelp}
          error={errors.invoiceCategoryId}
        >
          <Select value={draft.invoiceCategoryId} onChange={(e) => set({ invoiceCategoryId: e.target.value })}>
            <option value="" />
            {cats.map((c) => (
              <option key={c.id} value={c.id}>
                {c.code} – {c.name}
              </option>
            ))}
          </Select>
        </Field>
      )}
      <Field id="rule-start" label={m.startMonth} required error={errors.startMonth}>
        <MonthInput value={draft.start} onChange={(e) => set({ start: e.target.value })} />
      </Field>
      <Field id="rule-end" label={m.endMonth} help={m.endHelp} error={errors.endMonth}>
        <MonthInput value={draft.end} onChange={(e) => set({ end: e.target.value })} />
      </Field>
      <Field id="rule-note" label={m.note} error={errors.note} className="sm:col-span-2 lg:col-span-4">
        <Textarea value={draft.note} maxLength={500} onChange={(e) => set({ note: e.target.value })} />
      </Field>
      <div className="flex gap-2 sm:col-span-2 lg:col-span-4">
        <Button type="submit" disabled={busy} data-tour="save-rate-rule">
          <Icon name="save" /> {m.save}
        </Button>
        <Button type="button" variant="ghost" onClick={onCancel}>
          {m.cancel}
        </Button>
      </div>
    </form>
  );
}
