import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { useAccess } from "@/auth/access";
import { accessMessages } from "@/auth/access-messages";
import { RecordUnavailable } from "@/components/record-unavailable";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Checkbox, Field, InlineForm, InlineFormActions, Input, Select, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Banner } from "@/components/ui/banner";
import { MonthInput } from "@/components/ui/month-input";
import { useI18n } from "@/i18n/i18n";
import type { Locale } from "@/i18n/locale";
import { useApi } from "@/useApi";

import { ClientPicker } from "@/features/matters/client-picker";
import { GenerateDialog } from "@/features/prebills/generate-dialog";
import { prebillMessages } from "@/features/prebills/messages";
import { CurrencyPicker } from "@/components/currency/currency-picker";
import type { PickerOption } from "@/components/record-picker";
import { entryOption } from "@/features/reference-lists/entry-ref";
import { ReferencePicker } from "@/features/reference-lists/reference-picker";

import { feeTypeName, type Arrangement, type ArrangementChange, type FeeType } from "./api";
import { BillingStoppedEditor } from "./billing-stopped-editor";
import { emptyStops, STOP_KINDS, STOP_LABEL, stopsBody, stopsOf, type StopRows } from "./billing-stopped-rows";
import { feeTypeOptionLabel } from "./fee-type-label";
import { CoverageEditor } from "./coverage-editor";
import { FixedFeeTermsEditor, InstalmentsPanel } from "./fixed-fee-editor";
import {
  FIXED_METHODS,
  fixedFeeBody,
  fixedFeeNumberErrors,
  fixedFeeOf,
  type FixedFeeRow,
  WHOLE_NUMBER_FIELDS,
} from "./fixed-fee-rows";
import { formatDecimalInput, parseDecimalInput } from "./decimal-input.ts";
import { MethodTermsEditor } from "./method-terms-editor";
import { methodTermsBody, methodTermsNumberErrors, methodTermsOf, type MethodTermsRow } from "./method-terms-rows";
import { historyLines, type HistoryWords } from "./history";
import { billingMessages } from "./messages";
import {
  discountNumberErrors,
  type DiscountRow,
  discountRowsOf,
  discountsBody,
  matterOptionsOf,
  presentationBody,
  presentationOf,
  type PresentationRow,
} from "./discount-rows";
import { DiscountsEditor, PresentationEditor } from "./discounts-editor";
import { PayorsEditor, type PayorRow } from "./payors-editor";
import { PrebillReviewersEditor } from "./prebill-reviewers-editor";
import { prebillReviewersMessages } from "./prebill-reviewers-messages";
import { firmMonth } from "./firm-month";
import { ArrangementPaymentTerms } from "./arrangement-payment-terms";
import { PaymentTermsArrangement } from "./payment-terms-calendar";
import type { PaymentTerms } from "./payment-terms";
import { paymentTermsMessages } from "./payment-terms-messages";

const LANGUAGES = ["pt-BR", "en", "es"] as const;

type Settings = {
  name: string;
  feeTypeId: string;
  billingOffice: PickerOption | null;
  currency: string;
  invoiceLanguage: string;
  coverLetterLanguage: string;
  exchangeRateDate: "IssueDate" | "PrebillDate";
  narrative: string;
  notes: string;
};

const settingsOf = (a: Arrangement, locale: Locale): Settings => ({
  name: a.name,
  feeTypeId: a.feeType?.id ?? "",
  billingOffice: entryOption(a.billingOffice, locale),
  currency: a.currency,
  invoiceLanguage: a.invoiceLanguage,
  coverLetterLanguage: a.coverLetterLanguage ?? "",
  exchangeRateDate: a.exchangeRateDate ?? "IssueDate",
  narrative: a.narrative ?? "",
  notes: a.notes ?? "",
});

const payorsOf = (a: Arrangement, locale: Locale): PayorRow[] =>
  a.payors.map((p) => ({
    personId: p.personId,
    personName: p.personName ?? p.personId,
    addressId: p.addressId,
    addresses: p.addresses,
    share: p.share,
    poNumber: p.poNumber ?? "",
    contacts: p.contacts.map((c) => ({
      personId: c.personId,
      personName: c.personName ?? c.personId,
      // A choice that fell back from a removed contact point is sent blank (the main one), so it never blocks a save.
      emailId: c.fallback.includes("email") ? "" : (c.emailId ?? ""),
      addressId: c.fallback.includes("address") ? "" : (c.addressId ?? ""),
      phoneId: c.fallback.includes("phone") ? "" : (c.phoneId ?? ""),
      primary: c.primary,
      emails: c.emails,
      phones: c.phones,
      addresses: c.addresses,
      fallback: c.fallback,
    })),
    overrides: {
      currency: p.overrides.currency ?? "",
      invoiceLanguage: p.overrides.invoiceLanguage ?? "",
      coverLetterLanguage: p.overrides.coverLetterLanguage ?? "",
      discount: formatDecimalInput(p.overrides.discount, locale),
      paymentTerms: p.overrides.paymentTerms ?? null,
      billingOffice: entryOption(p.billingOffice, locale),
    },
  }));

/**
 * The percentage discounts on fees in force this month, as the form has them (not as last saved): the standard one (the
 * first in force, a percentage on fees for every Matter) and whether others apply (a Matter subset, a Matter discount).
 */
function percentageDiscountsOf(rows: DiscountRow[], arrangement: Arrangement | null, locale: Locale) {
  const month = firmMonth();
  const inForce = rows.filter(
    (r) =>
      r.kind === "Percentage" &&
      r.appliesTo.includes("Fees") &&
      (!r.fromMonth || r.fromMonth <= month) &&
      (!r.toMonth || month <= r.toMonth),
  );
  const first = rows.find((r) => (!r.fromMonth || r.fromMonth <= month) && (!r.toMonth || month <= r.toMonth));
  const standardRow = first && inForce.includes(first) && first.allMatters ? first : undefined;
  const value = standardRow ? parseDecimalInput(standardRow.value, locale) : null;
  const matterDiscounts = (arrangement?.coverage ?? []).some((c) => c.inForce && c.matterDiscountPercent !== null);
  return {
    standardDiscount: value === null || Number.isNaN(value) ? null : value,
    otherPercentageDiscounts: inForce.some((r) => r !== standardRow) || matterDiscounts,
  };
}

/** Create or edit a Billing Arrangement: settings, Payors, coverage, status and history (docs/specs/billing-arrangements.md §7). */
export function ArrangementEditor() {
  const { id } = useParams();
  const [params] = useSearchParams();
  const isNew = id === undefined;
  const navigate = useNavigate();
  const api = useApiClient();
  const { can } = useAccess();
  const { m: am } = useI18n(accessMessages);
  const { m, locale, date, dateTime, format, number } = useI18n(billingMessages);
  const { m: rm } = useI18n(prebillReviewersMessages);
  const { m: ptm } = useI18n(paymentTermsMessages);
  const { m: pm } = useI18n(problemMessages);
  const canEdit = can("billing-arrangements.edit");
  // "Gerar pré-fatura" for this arrangement (docs/specs/prebill-emission.md §3.10).
  const { m: prm } = useI18n(prebillMessages);
  const canGenerate = can("prebill-batches.run");
  const amountsHidden = !can("billing.view-amounts");
  const [generating, setGenerating] = useState(false);
  const feeTypes = useApi<FeeType[]>("/api/fee-types");

  const [loaded, setLoaded] = useState<Arrangement | null>(null);
  const [client, setClient] = useState<{ id: string; code: string; name: string } | null>(null);
  const [settings, setSettings] = useState<Settings>({
    name: "",
    feeTypeId: "",
    billingOffice: null,
    currency: "BRL",
    invoiceLanguage: "pt-BR",
    coverLetterLanguage: "",
    exchangeRateDate: "IssueDate",
    narrative: "",
    notes: "",
  });
  const [payors, setPayors] = useState<PayorRow[]>([]);
  const [fixedFee, setFixedFee] = useState<FixedFeeRow>(() => fixedFeeOf(null, "pt-BR"));
  const [needApproval, setNeedApproval] = useState(false);
  // Payment Terms (invoices.md §3.5): sent only when the User changed them, so saving other fields never marks them as the User's.
  const [paymentTerms, setPaymentTerms] = useState<PaymentTerms | null>(null);
  const [termsDirty, setTermsDirty] = useState(false);
  // "Confirmar moeda": keeps a currency the pre-load could only keep as a placeholder (sent once, with the next save).
  const [confirmCurrency, setConfirmCurrency] = useState(false);
  const [confirmCapCurrency, setConfirmCapCurrency] = useState(false);
  const [methodTerms, setMethodTerms] = useState<MethodTermsRow>(() => methodTermsOf(null, null, null, "pt-BR"));
  const [discounts, setDiscounts] = useState<DiscountRow[]>([]);
  const [stops, setStops] = useState<StopRows>(emptyStops);
  const [presentation, setPresentation] = useState<PresentationRow>({
    mode: "EachMatter",
    matterId: "",
    title: "",
    showLineMatter: false,
  });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const { confirm, dialog } = useConfirm();
  const [coverageDirty, setCoverageDirty] = useState(false);
  const onCoverageDirty = useCallback((dirty: boolean) => setCoverageDirty(dirty), []);
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<number | null>(null);
  const [deactivating, setDeactivating] = useState(params.get("deactivate") === "1");
  const [lastMonth, setLastMonth] = useState(firmMonth);
  const [reason, setReason] = useState("");
  const [refresh, setRefresh] = useState(0);
  // Remounts Cobertura only when the arrangement is reloaded (show), not when another section's save just raises the version.
  const [coverageKey, setCoverageKey] = useState(0);
  const historyWords: HistoryWords = {
    fields: {
      name: m.name,
      feeType: m.feeType,
      billingOffice: m.billingOffice,
      currency: m.currency,
      currencyConfirmed: m.currencyConfirmed,
      capCurrencyConfirmed: m.capCurrencyConfirmed,
      invoiceLanguage: m.invoiceLanguage,
      coverLetterLanguage: m.coverLetterLanguage,
      narrative: m.narrative,
      notes: m.notes,
      fixedFee: m.fixedFee,
      instalmentsNeedApproval: m.instalmentsNeedApproval,
      paymentTerms: ptm.title,
      excess: m.excessTerms,
      minimum: m.minimumTerms,
      caps: m.caps,
      discounts: m.discounts,
      billingStopped: m.billingStopped,
      presentation: m.presentation,
      payors: m.payors,
      invoiceContacts: m.invoiceContacts,
      prebillReviewers: rm.title,
    },
    kinds: {
      Fees: m["kind.Fees"],
      Services: m["kind.Services"],
      Expenses: m["kind.Expenses"],
      SuccessFees: m["kind.SuccessFees"],
    },
    languages: { "pt-BR": m["language.pt-BR"], en: m["language.en"], es: m["language.es"] },
    empty: m.historyEmptyValue,
    coverage: m.historyCoverage,
    openFrom: m.historyOpenFrom,
    range: m.historyRange,
    withDiscount: m.historyWithDiscount,
    none: m.historyNoCoverage,
    more: m.historyMore,
  };
  const history = useApi<ArrangementChange[]>(isNew ? null : `/api/billing-arrangements/${id}/history?r=${refresh}`);

  const show = (a: Arrangement) => {
    setLoaded(a);
    setConfirmCurrency(false);
    setConfirmCapCurrency(false);
    setSettings(settingsOf(a, locale));
    setPayors(payorsOf(a, locale));
    setFixedFee(fixedFeeOf(a.fixedFee, locale));
    setNeedApproval(a.instalmentsNeedApproval);
    setPaymentTerms(a.paymentTerms ?? null);
    setTermsDirty(false);
    setMethodTerms(methodTermsOf(a.excess, a.minimum, a.caps, locale));
    setDiscounts(discountRowsOf(a, locale));
    setPresentation(presentationOf(a));
    setStops(stopsOf(a));
    setClient(a.client);
    setRefresh((r) => r + 1);
    setCoverageKey((k) => k + 1);
  };

  useEffect(() => {
    if (isNew) {
      const clientId = params.get("clientId");
      if (clientId)
        void api
          .get<{ id: string; code: string; person: { name: string } }>(`/api/clients/${clientId}`)
          .then((r) => r.ok && setClient({ id: r.data.id, code: r.data.code, name: r.data.person.name }));
      return;
    }
    void api
      .get<Arrangement>(`/api/billing-arrangements/${id}`)
      .then((r) => (r.ok ? show(r.data) : setFailure(r.status)));
    // eslint-disable-next-line react-hooks/exhaustive-deps -- load once per arrangement
  }, [api, id, isNew]);

  const message = (p: ApiProblem) => (p.code === "duplicate-name" ? m.duplicateName : problemText(p, pm, date));
  const fail = (status: number, problems: ApiProblem[], text: string) => {
    setErrors(Object.fromEntries(problems.map((p) => [p.path, message(p)])));
    const leaves = problems.find((p) => p.code === "would-leave-items-uncovered" || p.code === "last-coverage");
    setBanner({
      kind: "error",
      text: status === 409 ? pm.conflict : leaves ? message(leaves) : problems.length ? pm.attention : text,
    });
  };

  /** One sentence per warning code, with the Payor's name where the warning is about a Payor. */
  const warningText = (w: { path: string; code: string; message: string }, a: Arrangement) => {
    const index = /^payors\[(\d+)\]/.exec(w.path)?.[1];
    const name = index === undefined ? "" : (a.payors[Number(index)]?.personName ?? "");
    if (w.code === "payor-without-tax-id") return format(m.payorWithoutTaxId, { name });
    if (w.code === "payor-without-address") return format(m.payorWithoutAddress, { name });
    if (w.code === "contact-point-archived") return m.contactFallback;
    return w.message;
  };

  async function save() {
    if (!client) return setErrors({ clientId: pm.required });
    // The billing office is required (spec §1): every Pre-bill freezes it, and its Invoices are numbered in its series.
    if (!settings.billingOffice) {
      setErrors({ billingOfficeId: pm.required });
      return setBanner({ kind: "error", text: pm.attention });
    }
    // Coverage is saved on its own (with a reason): saving only the settings would drop its unsaved rows (I-10).
    if (
      coverageDirty &&
      !(await confirm({
        title: m.unsavedCoverageTitle,
        description: m.unsavedCoverage,
        confirmLabel: m.saveArrangementOnly,
      }))
    )
      return;
    const notNumbers = [
      ...payors.flatMap((p, i) =>
        Number.isNaN(parseDecimalInput(p.overrides.discount, locale)) ? [`payors[${i}].overrides.discount`] : [],
      ),
      ...(usesFixedFee ? fixedFeeNumberErrors(fixedFee, locale) : []),
      ...methodTermsNumberErrors(methodTerms, chosenMethod, locale),
      ...discountNumberErrors(discounts, locale),
    ];
    if (notNumbers.length > 0) {
      setErrors(
        Object.fromEntries(
          notNumbers.map((k) => [
            k,
            WHOLE_NUMBER_FIELDS.includes(k) || k === "excess.frequencyMonths" ? m.invalidWholeNumber : m.invalidNumber,
          ]),
        ),
      );
      return setBanner({ kind: "error", text: pm.attention });
    }
    setBusy(true);
    setBanner(null);
    const body = {
      name: settings.name.trim(),
      feeTypeId: settings.feeTypeId || null,
      billingOfficeId: settings.billingOffice.id,
      currency: settings.currency.trim(),
      ...(loaded?.currencyCheck === "Unconfirmed" && confirmCurrency ? { confirmCurrency: true } : {}),
      ...(loaded?.capCurrencyCheck === "Unconfirmed" && confirmCapCurrency ? { confirmCapCurrency: true } : {}),
      invoiceLanguage: settings.invoiceLanguage,
      coverLetterLanguage: settings.coverLetterLanguage || null,
      exchangeRateDate: settings.exchangeRateDate,
      narrative: settings.narrative || null,
      notes: settings.notes || null,
      payors: payors.map((p) => ({
        personId: p.personId,
        addressId: p.addressId,
        share: p.share ?? 0,
        poNumber: p.poNumber.trim() || null,
        overrides: {
          currency: p.overrides.currency.trim() || null,
          invoiceLanguage: p.overrides.invoiceLanguage || null,
          coverLetterLanguage: p.overrides.coverLetterLanguage || null,
          discount: parseDecimalInput(p.overrides.discount, locale),
          paymentTerms: p.overrides.paymentTerms,
          billingOfficeId: p.overrides.billingOffice?.id ?? null,
        },
        contacts: p.contacts.map((c) => ({
          personId: c.personId,
          emailId: c.emailId || null,
          addressId: c.addressId || null,
          phoneId: c.phoneId || null,
          primary: c.primary,
        })),
      })),
      fixedFee: usesFixedFee ? fixedFeeBody(fixedFee, locale) : null,
      instalmentsNeedApproval: needApproval,
      ...(termsDirty ? (paymentTerms ? { paymentTerms } : { clearPaymentTerms: true }) : {}),
      ...methodTermsBody(methodTerms, chosenMethod, locale),
      discounts: discountsBody(discounts, locale),
      presentation: presentationBody(presentation),
      billingStopped: stopsBody(stops),
    };
    const result = await (
      isNew
        ? api.post<Arrangement>("/api/billing-arrangements", { clientId: client.id, ...body })
        : api.put<Arrangement>(`/api/billing-arrangements/${id}`, { version: loaded!.version, ...body })
    ).finally(() => setBusy(false));
    if (!result.ok) return fail(result.status, result.problems, result.message);
    setErrors({});
    setBanner({
      kind: "ok",
      text: [
        m.arrangementSaved,
        ...new Set(
          result.data.warnings
            // Readiness warnings stay in the "Atenção antes de faturar" box, not in every save's banner.
            .filter((w) => w.code !== "payor-without-address")
            .map((w) => warningText(w, result.data)),
        ),
      ].join(" "),
    });
    if (isNew) navigate(`/billing-arrangements/${result.data.id}`, { replace: true });
    show(result.data);
  }

  /** "Cobrar todos os períodos": the ended minimum periods through the last one bill in the next batch. */
  async function confirmMinimumPeriods(through: string) {
    if (!loaded) return;
    setBusy(true);
    const result = await api
      .post<Arrangement>(`/api/billing-arrangements/${id}/minimum-periods/confirm`, {
        version: loaded.version,
        through,
      })
      .finally(() => setBusy(false));
    if (!result.ok) return fail(result.status, result.problems, result.message);
    setBanner({ kind: "ok", text: m.minimumPeriodsConfirmed });
    show(result.data);
  }

  async function setActive(active: boolean) {
    setBusy(true);
    const result = await (
      active
        ? api.post<Arrangement>(`/api/billing-arrangements/${id}/activate`, {})
        : api.post<Arrangement>(`/api/billing-arrangements/${id}/deactivate`, {
            lastMonth: `${lastMonth}-01`,
            reason: reason.trim() || null,
          })
    ).finally(() => setBusy(false));
    if (!result.ok) return fail(result.status, result.problems, result.message);
    setDeactivating(false);
    setReason("");
    setErrors({});
    setBanner({ kind: "ok", text: active ? m.activated : m.deactivated });
    show(result.data);
  }

  /** What a ready arrangement still needs before it is invoiced (readiness warnings the API sends on every read). */
  const attention = loaded
    ? [...new Set(loaded.warnings.filter((w) => w.code === "payor-without-address").map((w) => warningText(w, loaded)))]
    : [];

  if (failure !== null)
    return (
      <RecordUnavailable
        status={failure}
        forbiddenReason={m.forbiddenReason}
        notFound={m.notFound}
        backTo="/billing-arrangements"
        backLabel={m.backToList}
      />
    );
  if (!isNew && !loaded) return <p className="text-muted-foreground">{m.loading}</p>;

  const tones = { Ready: "success", Incomplete: "warning", Inactive: "neutral" } as const;
  const activeTypes =
    feeTypes.status === "ok" ? feeTypes.data.filter((t) => t.active || t.id === settings.feeTypeId) : [];
  const chosenMethod = activeTypes.find((t) => t.id === settings.feeTypeId)?.method;
  const usesFixedFee = chosenMethod !== undefined && FIXED_METHODS.includes(chosenMethod);

  return (
    <section className="flex flex-col gap-6" aria-labelledby="arrangement-heading">
      {dialog}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <Link
            to={client ? `/billing-arrangements?clientId=${client.id}` : "/billing-arrangements"}
            className="text-xs text-muted-foreground hover:underline"
          >
            ← {m.back}
          </Link>
          <h1 id="arrangement-heading" className="text-xl font-semibold">
            {isNew ? m.newArrangement : `${loaded!.code} · ${loaded!.name}`}
          </h1>
          {loaded && (
            <p className="mt-1 flex flex-wrap items-center gap-2" data-testid="arrangement-status">
              <Badge tone={tones[loaded.status]}>{m[`status.${loaded.status}`]}</Badge>
              {loaded.inactiveReason && (
                <span className="text-xs text-muted-foreground">
                  {format(m.inactiveBecause, { reason: loaded.inactiveReason })}
                </span>
              )}
              {loaded.billingStopped && STOP_KINDS.some((k) => loaded.billingStopped?.[k]) && (
                <Badge tone="warning" data-testid="arrangement-billing-stopped">
                  {format(m.billingStoppedBadge, {
                    kinds: STOP_KINDS.filter((k) => loaded.billingStopped?.[k])
                      .map((k) => `${m[STOP_LABEL[k]]} (${loaded.billingStopped?.[k]})`)
                      .join("; "),
                  })}
                </Badge>
              )}
            </p>
          )}
        </div>
        {loaded && (canEdit || canGenerate) && (
          <div className="flex gap-2" data-tour="arrangement-actions">
            {canGenerate && (
              <span title={loaded.active ? undefined : prm.arrangementInactive}>
                <Button
                  variant="outline"
                  size="sm"
                  disabled={!loaded.active}
                  onClick={() => setGenerating(true)}
                  data-tour="arrangement-generate"
                >
                  <Icon name="post_add" size="sm" /> {prm.generateOne}
                </Button>
              </span>
            )}
            {canEdit &&
              (loaded.active ? (
                <Button variant="outline" size="sm" onClick={() => setDeactivating(true)}>
                  <Icon name="block" size="sm" /> {m.deactivate}
                </Button>
              ) : (
                <Button variant="outline" size="sm" disabled={busy} onClick={() => void setActive(true)}>
                  <Icon name="check_circle" size="sm" /> {m.activate}
                </Button>
              ))}
          </div>
        )}
      </div>

      {loaded && loaded.missing.length > 0 && (
        <div className="rounded-lg border border-warning p-3 text-sm" data-tour="arrangement-missing">
          <p className="font-semibold">{m.missingTitle}</p>
          <ul className="list-disc pl-5">
            {loaded.missing.map((code) => (
              <li key={code}>{m[`missing.${code}`]}</li>
            ))}
          </ul>
        </div>
      )}

      {loaded && attention.length > 0 && (
        <div className="rounded-lg border border-warning p-3 text-sm" data-testid="arrangement-attention">
          <p className="font-semibold">{m.attentionTitle}</p>
          <ul className="list-disc pl-5">
            {attention.map((text) => (
              <li key={text}>{text}</li>
            ))}
          </ul>
        </div>
      )}

      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}

      {deactivating && (
        <InlineForm
          className="rounded-lg border p-4"
          onSubmit={(e) => {
            e.preventDefault();
            void setActive(false);
          }}
        >
          <Field id="arrangement-last-month" label={m.lastMonth} help={m.deactivateHelp} error={errors.lastMonth}>
            <MonthInput value={lastMonth} onChange={(e) => setLastMonth(e.target.value)} />
          </Field>
          <Field
            id="arrangement-reason"
            label={m.reason}
            required
            help={m.deactivateReasonHelp}
            error={errors.reason}
            className="min-w-64 flex-1"
          >
            <Input value={reason} onChange={(e) => setReason(e.target.value)} autoFocus />
          </Field>
          <InlineFormActions>
            <Button type="submit" disabled={busy}>
              {m.confirm}
            </Button>
            <Button type="button" variant="ghost" onClick={() => setDeactivating(false)}>
              {m.cancel}
            </Button>
          </InlineFormActions>
        </InlineForm>
      )}

      <form
        className="flex flex-col gap-6"
        noValidate
        data-tour="arrangement-form"
        onSubmit={(e) => {
          e.preventDefault();
          void save();
        }}
      >
        <fieldset className="grid gap-4 sm:grid-cols-2" disabled={!canEdit}>
          <legend className="mb-1 text-sm font-semibold">{m.general}</legend>
          <Field id="arrangement-client" label={m.client} required error={errors.clientId} help={m.clientHelp}>
            {client ? (
              <Input value={`${client.code} · ${client.name}`} readOnly />
            ) : (
              <ClientPicker
                id="arrangement-client"
                label={m.client}
                onPick={(c) => setClient({ id: c.id, code: c.code, name: c.name })}
              />
            )}
          </Field>
          <Field id="arrangement-name" label={m.name} required error={errors.name} help={m.nameHelp}>
            <Input
              value={settings.name}
              maxLength={200}
              onChange={(e) => setSettings({ ...settings, name: e.target.value })}
            />
          </Field>
          <Field id="arrangement-fee-type" label={m.feeType} required error={errors.feeTypeId} help={m.methodHelp}>
            <Select
              value={settings.feeTypeId}
              onChange={(e) => setSettings({ ...settings, feeTypeId: e.target.value })}
            >
              <option value="" />
              {activeTypes.map((t) => (
                <option key={t.id} value={t.id}>
                  {feeTypeOptionLabel(feeTypeName(t, locale), m[`method.${t.method}`])}
                </option>
              ))}
            </Select>
          </Field>
          {/* The tour anchor wraps the Field: Field gives its id and aria wiring to its direct child, the picker. */}
          <div data-tour="arrangement-billing-office">
            <Field
              id="arrangement-billing-office"
              label={m.billingOffice}
              required
              error={errors.billingOfficeId}
              help={m.billingOfficeHelp}
            >
              <ReferencePicker
                list="offices"
                value={settings.billingOffice}
                onPick={(billingOffice) => setSettings({ ...settings, billingOffice })}
              />
            </Field>
          </div>
          <Field id="arrangement-currency" label={m.currency} required error={errors.currency} help={m.currencyHelp}>
            <CurrencyPicker value={settings.currency} onChange={(currency) => setSettings({ ...settings, currency })} />
          </Field>
          {loaded?.currencyCheck === "Unconfirmed" && (
            <div
              className="flex flex-col gap-1 rounded-sm border border-destructive p-2 text-xs"
              data-testid="currency-unconfirmed"
            >
              <p>{format(m.currencyUnconfirmed, { currency: loaded.currency })}</p>
              <label className="flex items-center gap-2 font-semibold">
                <Checkbox checked={confirmCurrency} onChange={(e) => setConfirmCurrency(e.target.checked)} />
                {m.confirmCurrency}
              </label>
            </div>
          )}
          <Field
            id="arrangement-invoice-language"
            label={m.invoiceLanguage}
            required
            error={errors.invoiceLanguage}
            help={m.invoiceLanguageHelp}
          >
            <Select
              value={settings.invoiceLanguage}
              onChange={(e) => setSettings({ ...settings, invoiceLanguage: e.target.value })}
            >
              {LANGUAGES.map((l) => (
                <option key={l} value={l}>
                  {m[`language.${l}`]}
                </option>
              ))}
            </Select>
          </Field>
          <Field
            id="arrangement-letter-language"
            label={m.coverLetterLanguage}
            error={errors.coverLetterLanguage}
            help={m.coverLetterLanguageHelp}
          >
            <Select
              value={settings.coverLetterLanguage}
              onChange={(e) => setSettings({ ...settings, coverLetterLanguage: e.target.value })}
            >
              <option value="">{m.sameAsInvoice}</option>
              {LANGUAGES.map((l) => (
                <option key={l} value={l}>
                  {m[`language.${l}`]}
                </option>
              ))}
            </Select>
          </Field>
          <Field
            id="arrangement-exchange-rate-date"
            label={m.exchangeRateDate}
            help={m.exchangeRateDateHelp}
            error={errors.exchangeRateDate}
          >
            <Select
              value={settings.exchangeRateDate}
              data-tour="arrangement-exchange-rate-date"
              onChange={(e) =>
                setSettings({ ...settings, exchangeRateDate: e.target.value as Settings["exchangeRateDate"] })
              }
            >
              <option value="IssueDate">{m["exchangeRateDate.IssueDate"]}</option>
              <option value="PrebillDate">{m["exchangeRateDate.PrebillDate"]}</option>
            </Select>
          </Field>
          <Field id="arrangement-narrative" label={m.narrative} help={m.narrativeHelp} error={errors.narrative}>
            <Textarea
              value={settings.narrative}
              maxLength={4000}
              onChange={(e) => setSettings({ ...settings, narrative: e.target.value })}
            />
          </Field>
          <Field id="arrangement-notes" label={m.notes} help={m.notesHelp} error={errors.notes}>
            <Textarea
              value={settings.notes}
              maxLength={4000}
              onChange={(e) => setSettings({ ...settings, notes: e.target.value })}
            />
          </Field>
        </fieldset>

        <ArrangementPaymentTerms
          arrangementId={id ?? null}
          clientId={client?.id ?? null}
          isNew={isNew}
          value={paymentTerms}
          disabled={!canEdit}
          error={Object.entries(errors).find(([k]) => k.startsWith("paymentTerms"))?.[1]}
          onChange={(terms) => {
            setPaymentTerms(terms);
            setTermsDirty(true);
          }}
        />

        <div data-tour="arrangement-payors-section">
          <PaymentTermsArrangement.Provider value={id ?? null}>
            {(loaded || payors.length > 0) && (
              <PayorsEditor
                rows={payors}
                onChange={setPayors}
                errors={errors}
                disabled={!canEdit}
                terms={{
                  currency: settings.currency.trim().toUpperCase(),
                  invoiceLanguage: settings.invoiceLanguage,
                  coverLetterLanguage: settings.coverLetterLanguage,
                  billingOffice: settings.billingOffice?.label ?? "",
                  ...percentageDiscountsOf(discounts, loaded, locale),
                }}
              />
            )}
          </PaymentTermsArrangement.Provider>
        </div>

        {usesFixedFee && (
          <FixedFeeTermsEditor
            value={fixedFee}
            onChange={setFixedFee}
            needApproval={needApproval}
            onNeedApproval={setNeedApproval}
            errors={errors}
            disabled={!canEdit}
            amountsHidden={amountsHidden}
          />
        )}

        <MethodTermsEditor
          method={chosenMethod}
          value={methodTerms}
          onChange={setMethodTerms}
          capState={loaded?.capState ?? null}
          currency={settings.currency.trim().toUpperCase() || "BRL"}
          errors={errors}
          disabled={!canEdit}
          amountsHidden={amountsHidden}
          pending={loaded?.minimumPending ?? null}
          onConfirmPeriods={canEdit && !isNew ? confirmMinimumPeriods : undefined}
        />
        {loaded?.capCurrencyCheck === "Unconfirmed" && (
          <div
            className="flex flex-col gap-1 rounded-sm border border-destructive p-2 text-xs"
            data-testid="cap-currency-unconfirmed"
          >
            <p>{format(m.capCurrencyUnconfirmed, { currency: loaded.caps.currency ?? loaded.currency })}</p>
            <label className="flex items-center gap-2 font-semibold">
              <Checkbox checked={confirmCapCurrency} onChange={(e) => setConfirmCapCurrency(e.target.checked)} />
              {m.confirmCapCurrency}
            </label>
          </div>
        )}

        <DiscountsEditor
          rows={discounts}
          onChange={setDiscounts}
          matters={matterOptionsOf(loaded)}
          errors={errors}
          disabled={!canEdit}
          currency={settings.currency.trim().toUpperCase()}
        />

        <PresentationEditor
          value={presentation}
          onChange={setPresentation}
          matters={matterOptionsOf(loaded)}
          errors={errors}
          disabled={!canEdit}
        />

        <BillingStoppedEditor
          value={stops}
          onChange={setStops}
          errors={errors}
          disabled={!canEdit}
          fromPreload={loaded?.billingStoppedFromPreload ?? false}
        />

        <div className="flex flex-wrap items-center gap-2">
          <Button
            type="submit"
            disabled={busy || !canEdit}
            aria-describedby={canEdit ? undefined : "arrangement-save-reason"}
            data-tour="arrangement-save"
          >
            <Icon name="save" /> {m.saveArrangement}
          </Button>
          <Button type="button" variant="ghost" onClick={() => navigate(-1)}>
            {m.cancel}
          </Button>
          {!canEdit && (
            <p id="arrangement-save-reason" className="text-xs text-muted-foreground">
              {am.notPermittedLong}
            </p>
          )}
        </div>
      </form>

      {loaded && loaded.feeType && FIXED_METHODS.includes(loaded.feeType.method) && (
        <InstalmentsPanel
          arrangement={loaded}
          canEdit={canEdit && loaded.active}
          onChanged={(text) => {
            setBanner({ kind: "ok", text });
            void api.get<Arrangement>(`/api/billing-arrangements/${loaded.id}`).then((r) => r.ok && show(r.data));
          }}
        />
      )}

      {loaded && (
        <div data-tour="arrangement-coverage-section">
          <CoverageEditor
            key={coverageKey}
            arrangement={loaded}
            canEdit={canEdit && loaded.active}
            onDirtyChange={onCoverageDirty}
            onSaved={(a, text) => {
              setBanner({ kind: "ok", text });
              show(a);
            }}
          />
        </div>
      )}

      {loaded && (
        <PrebillReviewersEditor
          arrangementId={loaded.id}
          version={loaded.version}
          canEdit={canEdit}
          active={loaded.active}
          onSaved={(text, version) => {
            // Only the version and the history change: the rule's and Cobertura's unsaved edits stay as they are.
            setBanner({ kind: "ok", text });
            setLoaded((a) => (a ? { ...a, version } : a));
            setRefresh((n) => n + 1);
          }}
        />
      )}

      {loaded && (
        <section className="flex flex-col gap-2" aria-labelledby="history-heading" data-tour="arrangement-history">
          <h2 id="history-heading" className="text-base font-semibold">
            {m.history}
          </h2>
          {history.status === "ok" && history.data.length === 0 && (
            <p className="text-sm text-muted-foreground">{m.historyEmpty}</p>
          )}
          {history.status === "ok" && (
            <ol className="flex flex-col gap-2 text-sm">
              {history.data.map((h) => (
                <li key={h.id} className="rounded-sm border p-2">
                  <p>
                    <span className="font-semibold">{m[`change.${h.kind}`]}</span>{" "}
                    <span className="text-xs text-muted-foreground">
                      {dateTime(h.changedAt)} · {h.changedBy}
                    </span>
                  </p>
                  {h.reason && (
                    <p className="text-xs">
                      {m.reason}: {h.reason}
                    </p>
                  )}
                  {h.detail && <ChangeDetail detail={h.detail} words={historyWords} percent={(v) => `${number(v)}%`} />}
                </li>
              ))}
            </ol>
          )}
        </section>
      )}
      {generating && loaded && (
        <GenerateDialog
          open
          onOpenChange={setGenerating}
          arrangement={{ id: loaded.id, label: `${loaded.code} · ${loaded.name}` }}
        />
      )}
    </section>
  );
}

/** A history row's changes, one per line; a plain-text row (older ones, the Pre-load's, instalments) as it was written. */
function ChangeDetail({
  detail,
  words,
  percent,
}: {
  detail: string;
  words: HistoryWords;
  percent: (value: number) => string;
}) {
  const lines = historyLines(detail, words, { percent });
  if (lines === null) return <pre className="mt-1 text-xs whitespace-pre-wrap text-muted-foreground">{detail}</pre>;
  return (
    <ul className="mt-1 flex flex-col gap-0.5 text-xs text-muted-foreground">
      {lines.map((line, i) => (
        <li key={i}>{line}</li>
      ))}
    </ul>
  );
}
