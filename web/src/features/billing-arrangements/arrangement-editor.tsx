import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";

import { onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { useProblems } from "@/api/use-problems";
import { useAccess } from "@/auth/access";
import { accessMessages } from "@/auth/access-messages";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Field, Input, Select, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { ClientPicker } from "@/features/matters/client-picker";

import { feeTypeName, type Arrangement, type ArrangementChange, type FeeType } from "./api";
import { CoverageEditor } from "./coverage-editor";
import { historyLines } from "./history";
import { billingMessages } from "./messages";
import { PayorsEditor, type PayorRow } from "./payors-editor";
import { firmMonth } from "./firm-month";

const LANGUAGES = ["pt-BR", "en", "es"] as const;

type Settings = {
  name: string;
  feeTypeId: string;
  currency: string;
  invoiceLanguage: string;
  coverLetterLanguage: string;
  narrative: string;
  notes: string;
};

const settingsOf = (a: Arrangement): Settings => ({
  name: a.name,
  feeTypeId: a.feeType?.id ?? "",
  currency: a.currency,
  invoiceLanguage: a.invoiceLanguage,
  coverLetterLanguage: a.coverLetterLanguage ?? "",
  narrative: a.narrative ?? "",
  notes: a.notes ?? "",
});

const payorsOf = (a: Arrangement): PayorRow[] =>
  a.payors.map((p) => ({
    personId: p.personId,
    personName: p.personName ?? p.personId,
    addressId: p.addressId,
    addresses: p.addresses,
    share: p.share,
    poNumber: p.poNumber ?? "",
  }));

/** Create or edit a Billing Arrangement: settings, Payors, coverage, status and history (docs/specs/billing-arrangements.md §7). */
export function ArrangementEditor() {
  const { id } = useParams();
  const [params] = useSearchParams();
  const isNew = id === undefined;
  const navigate = useNavigate();
  const api = useApiClient();
  const { can } = useAccess();
  const { m: am } = useI18n(accessMessages);
  const { m, locale, dateTime, format, number } = useI18n(billingMessages);
  const { pm, describe, failure } = useProblems();
  const { confirm, dialog } = useConfirm();
  const [coverageDirty, setCoverageDirty] = useState(false);
  const onCoverageDirty = useCallback((dirty: boolean) => setCoverageDirty(dirty), []);
  const historyWords = {
    fields: {
      name: m.name,
      feeType: m.feeType,
      currency: m.currency,
      invoiceLanguage: m.invoiceLanguage,
      coverLetterLanguage: m.coverLetterLanguage,
      narrative: m.narrative,
      notes: m.notes,
      payors: m.payors,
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
    none: m.historyNoCoverage,
    more: m.historyMore,
  };
  const percent = (share: number) => `${number(share)}%`;
  const canEdit = can("billing-arrangements.edit");
  const feeTypes = useApi<FeeType[]>("/api/fee-types");

  const [loaded, setLoaded] = useState<Arrangement | null>(null);
  const [client, setClient] = useState<{ id: string; code: string; name: string } | null>(null);
  const [settings, setSettings] = useState<Settings>({
    name: "",
    feeTypeId: "",
    currency: "BRL",
    invoiceLanguage: "pt-BR",
    coverLetterLanguage: "",
    narrative: "",
    notes: "",
  });
  const [payors, setPayors] = useState<PayorRow[]>([]);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [notFound, setNotFound] = useState(false);
  const [deactivating, setDeactivating] = useState(params.get("deactivate") === "1");
  const [lastMonth, setLastMonth] = useState(firmMonth);
  const [reason, setReason] = useState("");
  const [refresh, setRefresh] = useState(0);
  const history = useApi<ArrangementChange[]>(isNew ? null : `/api/billing-arrangements/${id}/history?r=${refresh}`);

  const show = (a: Arrangement) => {
    setLoaded(a);
    setSettings(settingsOf(a));
    setPayors(payorsOf(a));
    setClient(a.client);
    setRefresh((r) => r + 1);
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
    void api.get<Arrangement>(`/api/billing-arrangements/${id}`).then((r) => (r.ok ? show(r.data) : setNotFound(true)));
    // eslint-disable-next-line react-hooks/exhaustive-deps -- load once per arrangement
  }, [api, id, isNew]);

  const message = (p: ApiProblem) => (p.code === "duplicate-name" ? m.duplicateName : describe(p));
  const shownFields = onFields(
    "clientId",
    "name",
    "feeTypeId",
    "currency",
    "invoiceLanguage",
    "coverLetterLanguage",
    "narrative",
    "notes",
    "reason",
    "lastMonth",
    "payors",
    "payors[",
  );
  const fail = (result: { status: number; message: string; problems: ApiProblem[] }) => {
    setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
    setBanner({ kind: "error", text: failure(result, shownFields) });
  };

  async function save() {
    if (!client) return setErrors({ clientId: pm.required });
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
    setBusy(true);
    setBanner(null);
    const body = {
      name: settings.name.trim(),
      feeTypeId: settings.feeTypeId || null,
      currency: settings.currency.trim(),
      invoiceLanguage: settings.invoiceLanguage,
      coverLetterLanguage: settings.coverLetterLanguage || null,
      narrative: settings.narrative || null,
      notes: settings.notes || null,
      payors: payors.map((p) => ({
        personId: p.personId,
        addressId: p.addressId,
        share: p.share ?? 0,
        poNumber: p.poNumber.trim() || null,
      })),
    };
    const result = await (
      isNew
        ? api.post<Arrangement>("/api/billing-arrangements", { clientId: client.id, ...body })
        : api.put<Arrangement>(`/api/billing-arrangements/${id}`, { version: loaded!.version, ...body })
    ).finally(() => setBusy(false));
    if (!result.ok) return fail(result);
    setErrors({});
    setBanner({ kind: "ok", text: m.arrangementSaved });
    if (isNew) navigate(`/billing-arrangements/${result.data.id}`, { replace: true });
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
    if (!result.ok) return fail(result);
    setDeactivating(false);
    setReason("");
    setErrors({});
    setBanner({ kind: "ok", text: active ? m.activated : m.deactivated });
    show(result.data);
  }

  if (notFound) return <p role="alert">{m.notFound}</p>;
  if (!isNew && !loaded) return <p className="text-muted-foreground">{m.loading}</p>;

  const tones = { Ready: "success", Incomplete: "warning", Inactive: "neutral" } as const;
  const activeTypes =
    feeTypes.status === "ok" ? feeTypes.data.filter((t) => t.active || t.id === settings.feeTypeId) : [];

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
            </p>
          )}
        </div>
        {loaded && canEdit && (
          <div className="flex gap-2" data-tour="arrangement-actions">
            {loaded.active ? (
              <Button variant="outline" size="sm" onClick={() => setDeactivating(true)}>
                <Icon name="block" size="sm" /> {m.deactivate}
              </Button>
            ) : (
              <Button variant="outline" size="sm" disabled={busy} onClick={() => void setActive(true)}>
                <Icon name="check_circle" size="sm" /> {m.activate}
              </Button>
            )}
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

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}

      {deactivating && (
        <form
          className="flex flex-wrap items-end gap-2 rounded-lg border p-4"
          onSubmit={(e) => {
            e.preventDefault();
            void setActive(false);
          }}
        >
          <Field id="arrangement-last-month" label={m.lastMonth} help={m.deactivateHelp} error={errors.lastMonth}>
            <Input type="month" value={lastMonth} onChange={(e) => setLastMonth(e.target.value)} />
          </Field>
          <Field id="arrangement-reason" label={m.reason} required error={errors.reason} className="min-w-64 flex-1">
            <Input value={reason} onChange={(e) => setReason(e.target.value)} autoFocus />
          </Field>
          <Button type="submit" disabled={busy}>
            {m.confirm}
          </Button>
          <Button type="button" variant="ghost" onClick={() => setDeactivating(false)}>
            {m.cancel}
          </Button>
        </form>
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
          <Field id="arrangement-client" label={m.client} required error={errors.clientId}>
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
          <Field id="arrangement-name" label={m.name} required error={errors.name}>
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
                  {feeTypeName(t, locale)} ({m[`method.${t.method}`]})
                </option>
              ))}
            </Select>
          </Field>
          <Field id="arrangement-currency" label={m.currency} required error={errors.currency}>
            <Input
              value={settings.currency}
              maxLength={3}
              onChange={(e) => setSettings({ ...settings, currency: e.target.value.toUpperCase() })}
            />
          </Field>
          <Field id="arrangement-invoice-language" label={m.invoiceLanguage} required error={errors.invoiceLanguage}>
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
          <Field id="arrangement-letter-language" label={m.coverLetterLanguage} error={errors.coverLetterLanguage}>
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

        <div data-tour="arrangement-payors-section">
          {(loaded || payors.length > 0) && (
            <PayorsEditor rows={payors} onChange={setPayors} errors={errors} disabled={!canEdit} />
          )}
        </div>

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

      {loaded && (
        <div data-tour="arrangement-coverage-section">
          <CoverageEditor
            key={loaded.version}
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
                  {h.detail && (
                    <HistoryDetail detail={h.detail} lines={historyLines(h.detail, historyWords, { percent })} />
                  )}
                </li>
              ))}
            </ol>
          )}
        </section>
      )}
    </section>
  );
}

/** A history row's changes, one per line; a row from before the structured format, as it was written. */
function HistoryDetail({ detail, lines }: { detail: string; lines: string[] | null }) {
  if (lines === null) return <p className="mt-1 text-xs whitespace-pre-wrap text-muted-foreground">{detail}</p>;
  return (
    <ul className="mt-1 flex flex-col gap-0.5 text-xs text-muted-foreground">
      {lines.map((line, i) => (
        <li key={i}>{line}</li>
      ))}
    </ul>
  );
}
