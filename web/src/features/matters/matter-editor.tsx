import { useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useCurrentUser } from "@/auth/current-user";
import { useAccess } from "@/auth/access";
import { accessMessages } from "@/auth/access-messages";
import { RecordUnavailable } from "@/components/record-unavailable";
import { Badge } from "@/components/ui/badge";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Banner } from "@/components/ui/banner";
import { LayoutForm } from "@/configuration/layout-form";
import { layoutFor, setValue, type Values } from "@/configuration/layout-values";
import type { PublishedConfiguration } from "@/configuration/types";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type { MatterCoverage } from "@/features/billing-arrangements/api";
import { firmMonth } from "@/features/billing-arrangements/firm-month";
import { MatterBillingCard } from "@/features/billing-arrangements/matter-billing-card";
import { MatterRatesCard } from "@/features/rates/matter-rates-card";
import { DataIssuesNotice } from "@/features/data-issues/data-issues-notice";

import { ClientPicker, type PickedClient } from "./client-picker";
import type { PickerOption } from "@/components/record-picker";
import type { ReferenceControl } from "@/configuration/layout-form";
import { ProfessionalPicker } from "@/features/professionals/professional-picker";
import { professionalOption, type ProfessionalRef } from "@/features/professionals/professional-ref";
import { entryOption, type EntryRef } from "@/features/reference-lists/entry-ref";
import { ReferencePicker } from "@/features/reference-lists/reference-picker";

import { defaultMatterLayout, MATTER_REFERENCES, matterFields, type MatterReference } from "./fields";
import { matterMessages, type MatterMessages } from "./messages";
import { OtherReviewersField } from "./other-reviewers-field";

type MatterResponse = {
  id: string;
  code: string;
  number: string;
  version: number;
  title: string;
  description: string | null;
  parentMatterId: string | null;
  status: string;
  openedOn: string;
  closedOn: string | null;
  timeEntriesBlocked: boolean;
  expensesBlocked: boolean;
  active: boolean;
  confidential: boolean;
  custom: Record<string, unknown>;
  client: { id: string; code: string; name: string; personId: string };
  responsiblePartner: ProfessionalRef | null;
  requestingProfessional: ProfessionalRef | null;
  originatingProfessional: ProfessionalRef | null;
  reviewerProfessional: ProfessionalRef | null;
  office: EntryRef | null;
  practiceArea: EntryRef | null;
  practiceSubarea: EntryRef | null;
  /** Other Reviewers (ADR-0053 §3), sorted by initials. */
  otherReviewers: ProfessionalRef[];
};

type ClientSummary = {
  id: string;
  code: string;
  stage: string;
  person: { name: string; kind: string };
  responsiblePartner: ProfessionalRef | null;
};

/** The records a Matter's reference fields point at, as the API returns them, by field. */
function refsOf(x: MatterResponse): Record<MatterReference, ProfessionalRef | EntryRef | null> {
  return {
    responsiblePartnerId: x.responsiblePartner,
    requestingProfessionalId: x.requestingProfessional,
    originatingProfessionalId: x.originatingProfessional,
    reviewerProfessionalId: x.reviewerProfessional,
    officeId: x.office,
    practiceAreaId: x.practiceArea,
    practiceSubareaId: x.practiceSubarea,
  };
}

function pickedOf(x: MatterResponse, locale: string): Record<string, PickerOption | null> {
  const refs = refsOf(x);
  return Object.fromEntries(
    MATTER_REFERENCES.map((f) => {
      const ref = refs[f];
      return [f, ref && "initials" in ref ? professionalOption(ref) : entryOption(ref as EntryRef | null, locale)];
    }),
  );
}

type Action =
  | "close"
  | "reopen"
  | "block-time-entries"
  | "unblock-time-entries"
  | "block-expenses"
  | "unblock-expenses"
  | "deactivate"
  | "reactivate";

function toValues(x: MatterResponse): Values {
  return {
    number: x.number,
    title: x.title,
    description: x.description,
    status: x.status,
    openedOn: x.openedOn,
    closedOn: x.closedOn,
    confidential: x.confidential,
    ...Object.fromEntries(Object.entries(refsOf(x)).map(([f, ref]) => [f, ref?.id ?? null])),
    custom: x.custom ?? {},
  };
}

function actionsFor(x: MatterResponse, m: MatterMessages): { action: Action; label: string; icon: string }[] {
  return [
    x.status === "Closed"
      ? { action: "reopen", label: m.reopen, icon: "lock_open" }
      : { action: "close", label: m.close, icon: "lock" },
    x.timeEntriesBlocked
      ? { action: "unblock-time-entries", label: m.unblockTime, icon: "timer" }
      : { action: "block-time-entries", label: m.blockTime, icon: "timer_off" },
    x.expensesBlocked
      ? { action: "unblock-expenses", label: m.unblockExpenses, icon: "receipt_long" }
      : { action: "block-expenses", label: m.blockExpenses, icon: "money_off" },
    x.active
      ? { action: "deactivate", label: m.deactivate, icon: "visibility_off" }
      : { action: "reactivate", label: m.reactivate, icon: "visibility" },
  ];
}

/** Create or edit a Matter and its status (docs/specs/clients-and-matters.md); its Billing card shows the arrangements that bill it (ADR-0045). */
export function MatterEditor() {
  const { can } = useAccess();
  const { confirm, dialog } = useConfirm();
  const { m: am } = useI18n(accessMessages);
  const { id } = useParams();
  const [params] = useSearchParams();
  const isNew = id === undefined;
  const navigate = useNavigate();
  const api = useApiClient();
  const { user, today } = useCurrentUser();
  const { m, locale } = useI18n(matterMessages);
  const { m: pm } = useI18n(problemMessages);
  // The labels of the records the pickers show (the values hold only their ids).
  const [picked, setPicked] = useState<Record<string, PickerOption | null>>({});
  const configuration = useApi<PublishedConfiguration>("/api/configuration");
  // Whether this firm lets Users type the number (ADR-0049); migrated firms do.
  const numbering = useApi<{ manualNumbers: boolean }>("/api/matters/numbering");
  const [typedNumber, setTypedNumber] = useState("");

  const [loaded, setLoaded] = useState<MatterResponse | null>(null);
  const [client, setClient] = useState<ClientSummary | null>(null);
  const [values, setValues] = useState<Values>({ openedOn: today, confidential: false, status: "Open", custom: {} });
  const [otherReviewers, setOtherReviewers] = useState<ProfessionalRef[]>([]);
  const [parentId, setParentId] = useState<string>("");
  const [siblings, setSiblings] = useState<{ id: string; number: string; title: string }[]>([]);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [pending, setPending] = useState<{ action: Action; label: string } | null>(null);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<number | null>(null);

  const loadClient = (clientId: string, fillDefaults = false) =>
    void api.get<ClientSummary>(`/api/clients/${clientId}`).then((r) => {
      if (!r.ok) return;
      setClient(r.data);
      // A new Matter's Responsible Partner comes from its Client (docs/specs/pilot-fields.md §2); the User may change it.
      const partner = r.data.responsiblePartner;
      if (fillDefaults && partner) {
        setValues((v) => (v.responsiblePartnerId ? v : { ...v, responsiblePartnerId: partner.id }));
        setPicked((x) => (x.responsiblePartnerId ? x : { ...x, responsiblePartnerId: professionalOption(partner) }));
      }
    });

  useEffect(() => {
    if (isNew) {
      const clientId = params.get("clientId");
      if (clientId) loadClient(clientId, true);
      return;
    }
    void api.get<MatterResponse>(`/api/matters/${id}`).then((r) => {
      if (!r.ok) return setFailure(r.status);
      setLoaded(r.data);
      setValues(toValues(r.data));
      setPicked(pickedOf(r.data, locale));
      setOtherReviewers(r.data.otherReviewers ?? []);
      setParentId(r.data.parentMatterId ?? "");
      loadClient(r.data.client.id);
    });
    // eslint-disable-next-line react-hooks/exhaustive-deps -- load once per Matter
  }, [api, id, isNew]);

  useEffect(() => {
    if (!client) return;
    void api
      .get<{ items: { id: string; number: string; title: string }[] }>(
        `/api/matters?clientId=${client.id}&pageSize=100`,
      )
      .then((r) => {
        if (r.ok) setSiblings(r.data.items.filter((s) => s.id !== id));
      });
  }, [api, client, id]);

  const picker =
    (field: MatterReference): ReferenceControl =>
    ({ id: inputId, value, onChange, readOnly, ...aria }) => {
      const pick = (o: PickerOption | null) => {
        setPicked((x) => ({ ...x, [field]: o, ...(field === "practiceAreaId" ? { practiceSubareaId: null } : {}) }));
        onChange(o?.id ?? null);
        if (field === "practiceAreaId") setValues((v) => ({ ...v, practiceSubareaId: null }));
      };
      const shown = value ? (picked[field] ?? null) : null;
      const common = { id: inputId, value: shown, onPick: pick, readOnly, ...aria };
      if (field === "officeId") return <ReferencePicker list="offices" {...common} />;
      if (field === "practiceAreaId") return <ReferencePicker list="practice-areas" {...common} />;
      if (field === "practiceSubareaId") {
        const area = (values.practiceAreaId as string | null) ?? null;
        return (
          <ReferencePicker list="practice-subareas" practiceAreaId={area} {...common} readOnly={readOnly || !area} />
        );
      }
      return (
        <ProfessionalPicker
          responsible={field === "responsiblePartnerId" || field === "reviewerProfessionalId"}
          {...common}
        />
      );
    };
  const fields = matterFields(m, Object.fromEntries(MATTER_REFERENCES.map((f) => [f, picker(f)])));
  const document = configuration.status === "ok" ? configuration.data.document : { customFields: [], layouts: [] };
  const layout = layoutFor("matter", document, defaultMatterLayout);
  const message = (p: ApiProblem) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);

  async function save() {
    if (!client) {
      setErrors({ clientId: pm.required });
      return;
    }
    setBusy(true);
    setBanner(null);
    const body = {
      title: values.title ?? "",
      description: values.description || null,
      parentMatterId: parentId || null,
      openedOn: values.openedOn,
      confidential: values.confidential,
      ...Object.fromEntries(MATTER_REFERENCES.map((f) => [f, (values[f] as string | null) || null])),
      otherReviewerIds: otherReviewers.map((r) => r.id),
      custom: values.custom,
    };
    const result = await (
      isNew
        ? api.post<MatterResponse>("/api/matters", { clientId: client.id, number: typedNumber.trim() || null, ...body })
        : api.put<MatterResponse>(`/api/matters/${id}`, { version: loaded!.version, ...body })
    ).finally(() => setBusy(false));
    if (result.ok) {
      setErrors({});
      setBanner({ kind: "ok", text: m.saved });
      if (isNew) navigate(`/matters/${result.data.id}`, { replace: true });
      else {
        setLoaded(result.data);
        setValues(toValues(result.data));
        setPicked(pickedOf(result.data, locale));
        setOtherReviewers(result.data.otherReviewers ?? []);
      }
      return;
    }
    // A child Matter rides its parent's arrangements (billing-arrangements §2 rule 16): offer to move the coverage there, through
    // Billing's move, then save again (Legal never writes Billing).
    if (
      !isNew &&
      parentId &&
      can("billing-arrangements.edit") &&
      result.problems.length > 0 &&
      result.problems.every((p) => p.code === "child-matter-rides-parent") &&
      (await confirm({
        title: m.moveToParentTitle,
        description: m.moveToParentText,
        confirmLabel: m.moveToParentConfirm,
      }))
    ) {
      if (await moveToParent(id!, parentId)) {
        await save();
        return;
      }
      setBanner({ kind: "error", text: m.moveToParentFailed });
      return;
    }
    setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
    setBanner({
      kind: "error",
      text: result.status === 409 ? pm.conflict : result.problems.length ? pm.attention : result.message,
    });
  }

  /** Moves each kind whose arrangement differs from the parent's this month (Billing's "Change arrangement…" API). */
  async function moveToParent(matterId: string, parentMatterId: string): Promise<boolean> {
    setBusy(true);
    try {
      const [mine, theirs] = await Promise.all([
        api.get<MatterCoverage>(`/api/matters/${matterId}/billing-coverage`),
        api.get<MatterCoverage>(`/api/matters/${parentMatterId}/billing-coverage`),
      ]);
      if (!mine.ok || !theirs.ok) return false;
      for (const kind of theirs.data.kinds) {
        const target = kind.arrangement;
        const current = mine.data.kinds.find((k) => k.itemKind === kind.itemKind)?.arrangement;
        if (!target || current?.id === target.id) continue;
        const moved = await api.post<MatterCoverage>(`/api/matters/${matterId}/billing-coverage/move`, {
          itemKind: kind.itemKind,
          arrangementId: target.id,
          fromMonth: `${firmMonth()}-01`,
          reason: m.moveToParentReason,
        });
        if (!moved.ok) return false;
      }
      return true;
    } finally {
      setBusy(false);
    }
  }

  async function act() {
    if (!pending || !loaded) return;
    setBusy(true);
    const result = await api
      .post<MatterResponse>(`/api/matters/${loaded.id}/${pending.action}`, { reason })
      .finally(() => setBusy(false));
    if (!result.ok) {
      setBanner({ kind: "error", text: result.problems[0] ? message(result.problems[0]) : result.message });
      return;
    }
    setLoaded({ ...loaded, ...result.data });
    setValues(toValues(result.data));
    setPicked(pickedOf(result.data, locale));
    setPending(null);
    setReason("");
    setBanner({ kind: "ok", text: m.saved });
  }

  if (failure !== null)
    return (
      <RecordUnavailable
        status={failure}
        forbiddenReason={m.forbiddenReason}
        notFound={m.notFound}
        backTo="/matters"
        backLabel={m.backToList}
      />
    );
  if (!isNew && !loaded) return <p className="text-muted-foreground">{m.loading}</p>;

  return (
    <section className="flex flex-col gap-6" aria-labelledby="matter-heading">
      {dialog}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <Link
            to={client ? `/matters?clientId=${client.id}` : "/matters"}
            className="text-xs text-muted-foreground hover:underline"
          >
            ← {m.back}
          </Link>
          <h1 id="matter-heading" className="text-xl font-semibold">
            {isNew ? m.newMatter : `${loaded!.code || `${loaded!.client.code}/${loaded!.number}`} · ${loaded!.title}`}
          </h1>
          {!isNew && (
            <p className="mt-1 flex flex-wrap gap-1" data-testid="matter-status">
              <Badge tone={loaded!.status === "Closed" ? "neutral" : "success"}>
                {loaded!.status === "Closed" ? m.statusClosed : m.statusOpen}
              </Badge>
              {loaded!.timeEntriesBlocked && <Badge tone="warning">{m.timeEntriesBlocked}</Badge>}
              {loaded!.expensesBlocked && <Badge tone="warning">{m.expensesBlocked}</Badge>}
              {!loaded!.active && <Badge>{m.inactive}</Badge>}
            </p>
          )}
        </div>
        {!isNew && (
          <div className="flex flex-wrap items-center gap-2" data-tour="matter-actions">
            {!(can("time-entries.record") || can("time-entries.record-for-others")) ? null : loaded!
                .timeEntriesBlocked ? (
              <span className="flex items-center gap-2">
                <Button variant="outline" size="sm" disabled aria-describedby="record-time-blocked">
                  <Icon name="more_time" size="sm" /> {m.recordTime}
                </Button>
                <span id="record-time-blocked" className="text-xs text-muted-foreground">
                  {m.recordTimeBlocked}
                </span>
              </span>
            ) : (
              <Button asChild variant="outline" size="sm">
                <Link to={`/time-entries/new?matterId=${loaded!.id}`}>
                  <Icon name="more_time" size="sm" /> {m.recordTime}
                </Link>
              </Button>
            )}
            {can("matters.edit") &&
              actionsFor(loaded!, m).map((a) => (
                <Button key={a.action} variant="outline" size="sm" onClick={() => setPending(a)}>
                  <Icon name={a.icon} size="sm" /> {a.label}
                </Button>
              ))}
          </div>
        )}
      </div>

      {!isNew && loaded && (
        <DataIssuesNotice records={[{ entity: "matter", id: loaded.id }]} refresh={loaded.version} />
      )}

      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}

      {pending && (
        <form
          className="flex flex-wrap items-end gap-2 rounded-lg border p-4"
          onSubmit={(e) => {
            e.preventDefault();
            void act();
          }}
        >
          <Field id="matter-action-reason" label={`${pending.label}: ${m.reason}`} className="min-w-64 flex-1">
            <Input value={reason} onChange={(e) => setReason(e.target.value)} autoFocus />
          </Field>
          <Button type="submit" disabled={busy}>
            {m.confirm}
          </Button>
          <Button type="button" variant="ghost" onClick={() => setPending(null)}>
            {m.cancel}
          </Button>
        </form>
      )}

      <form
        className="flex flex-col gap-6"
        noValidate
        data-tour="matter-form"
        onSubmit={(e) => {
          e.preventDefault();
          void save();
        }}
      >
        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="matter-client" label={m.client} required help={m.clientHelp} error={errors.clientId}>
            {client ? (
              <Input value={`${client.code} · ${client.person.name}`} readOnly />
            ) : (
              <ClientPicker
                id="matter-client"
                label={m.chooseClient}
                onPick={(c: PickedClient) => loadClient(c.id, true)}
              />
            )}
          </Field>
          <Field id="matter-parent" label={m.parentMatter} help={m.parentMatterHelp} error={errors.parentMatterId}>
            <Select value={parentId} onChange={(e) => setParentId(e.target.value)} disabled={!client}>
              <option value="">{m.none}</option>
              {siblings.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.number} · {s.title}
                </option>
              ))}
            </Select>
          </Field>
        </div>

        <LayoutForm
          entity="matter"
          idPrefix="matter"
          layout={layout}
          configuration={document}
          standardFields={fields}
          values={values}
          onChange={(field, value) => setValues((v) => setValue(v, field, value))}
          errors={errors}
          user={user}
          today={today}
          extraRecord={
            client
              ? {
                  client: {
                    code: client.code,
                    name: client.person.name,
                    kind: client.person.kind,
                    stage: client.stage,
                  },
                }
              : undefined
          }
        />

        <OtherReviewersField
          value={otherReviewers}
          onChange={setOtherReviewers}
          exclude={[values.responsiblePartnerId as string | null, values.reviewerProfessionalId as string | null]}
          readOnly={!can("matters.edit")}
          error={errors.otherReviewerIds}
        />

        {isNew && numbering.status === "ok" && numbering.data.manualNumbers && (
          <Field
            id="matter-number"
            label={m.typedNumber}
            help={m.typedNumberHelp}
            error={errors.number}
            className="w-64"
          >
            <Input value={typedNumber} maxLength={20} onChange={(e) => setTypedNumber(e.target.value)} />
          </Field>
        )}

        {isNew && (
          <p className="text-xs text-muted-foreground" data-tour="matter-billing-new">
            {m.billingOnCreate}
          </p>
        )}

        <div className="flex flex-wrap items-center gap-2">
          <Button
            type="submit"
            disabled={busy || !can("matters.edit")}
            aria-describedby={can("matters.edit") ? undefined : "matter-save-reason"}
            data-tour="matter-save"
          >
            <Icon name="save" /> {m.save}
          </Button>
          <Button type="button" variant="ghost" onClick={() => navigate(-1)}>
            {m.cancel}
          </Button>
          {!can("matters.edit") && (
            <p id="matter-save-reason" className="text-xs text-muted-foreground">
              {am.notPermittedLong}
            </p>
          )}
        </div>
      </form>

      {/* Billing data is a Permission (docs/specs/access-by-permission.md §3.3): no card, and no request, without it. */}
      {!isNew &&
        loaded &&
        (can("billing-arrangements.view") ||
          can("billing-arrangements.edit") ||
          can("billing-arrangements.fee-types")) && (
          <div data-tour="matter-billing">
            <MatterBillingCard
              matterId={loaded.id}
              clientId={loaded.client.id}
              parent={
                loaded.parentMatterId
                  ? {
                      id: loaded.parentMatterId,
                      label: (() => {
                        const p = siblings.find((x) => x.id === loaded.parentMatterId);
                        return p ? `${p.number} · ${p.title}` : "";
                      })(),
                    }
                  : null
              }
            />
          </div>
        )}
      {!isNew && loaded && <MatterRatesCard matterId={loaded.id} code={loaded.code} title={loaded.title} />}
    </section>
  );
}
