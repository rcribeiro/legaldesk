import { useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { useCurrentUser } from "@/auth/current-user";
import { RecordUnavailable } from "@/components/record-unavailable";
import { DateInput } from "@/components/ui/date-input";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { Banner } from "@/components/ui/banner";
import { MonthInput } from "@/components/ui/month-input";
import { ProfessionalWorkGroups } from "@/features/work-groups/professional-work-groups";
import { LayoutForm } from "@/configuration/layout-form";
import { layoutFor, setValue, type Values } from "@/configuration/layout-values";
import type { PublishedConfiguration } from "@/configuration/types";
import { useI18n } from "@/i18n/i18n";
import { forgetMyProfessional } from "@/shell/my-professional";
import { useApi } from "@/useApi";

import { formatTaxId } from "@/features/clients/fields";
import { DataIssuesNotice } from "@/features/data-issues/data-issues-notice";

import { defaultProfessionalLayout, professionalFields, type CategoryOption } from "./fields";
import { professionalMessages } from "./messages";
import type { PickerOption } from "@/components/record-picker";
import type { ReferenceControl } from "@/configuration/layout-form";
import { entryOption, type EntryRef } from "@/features/reference-lists/entry-ref";
import { entryName } from "@/features/reference-lists/reference-lists";
import { ReferencePicker } from "@/features/reference-lists/reference-picker";
import { RecordPicker } from "@/components/record-picker";

type CategoryRef = { id: string; code: string; name: string };
type Period = {
  id?: string | null;
  startsOn: string;
  category: CategoryRef;
  partner: boolean;
  dailyHours: number;
  office: EntryRef | null;
  practiceGroup: EntryRef | null;
};
type PersonRef = { id: string; kind: string; name: string; taxId: string | null; email: string | null };

type ProfessionalResponse = {
  id: string;
  version: number;
  personId: string;
  person: PersonRef | null;
  initials: string;
  displayName: string | null;
  barNumber: string | null;
  reviewer: boolean;
  startedOn: string;
  leftOn: string | null;
  status: "Active" | "Inactive";
  login: string | null;
  notes: string | null;
  custom: Record<string, unknown>;
  current: Period;
  periods: Period[];
};

type StatusChange = { id: string; kind: string; reason: string; changedBy: string; changedAt: string };

function toValues(p: ProfessionalResponse): Values {
  return {
    name: p.person?.name ?? "",
    initials: p.initials,
    displayName: p.displayName,
    barNumber: p.barNumber,
    category: p.current.category.code,
    partner: p.current.partner,
    reviewer: p.reviewer,
    dailyHours: p.current.dailyHours,
    officeId: p.current.office?.id ?? null,
    practiceGroupId: p.current.practiceGroup?.id ?? null,
    startedOn: p.startedOn,
    leftOn: p.leftOn,
    status: p.status,
    login: p.login,
    notes: p.notes,
    custom: p.custom ?? {},
  };
}

const monthOf = (iso: string) => iso.slice(0, 7);

/** API problem paths → form fields: period.categoryId → category, period.effectiveFrom → effectiveFrom. */
function fieldOf(path: string): string {
  if (path === "period.categoryId") return "category";
  if (path.startsWith("period.")) return path.slice(7);
  if (path.startsWith("person.")) return `person.${path.slice(7)}`;
  return path;
}

/** Create or edit a Professional (docs/specs/professionals.md). Tenant Admins change; everyone else reads. */
export function ProfessionalEditor() {
  const { id } = useParams();
  const isNew = id === undefined;
  const navigate = useNavigate();
  const api = useApiClient();
  const { user, today } = useCurrentUser();
  const canEdit = useAccess().can("professionals.manage");
  const { m, format, date, locale } = useI18n(professionalMessages);
  const { m: pm } = useI18n(problemMessages);
  const configuration = useApi<PublishedConfiguration>("/api/configuration");
  const categories = useApi<CategoryOption[]>("/api/professional-categories");

  const [loaded, setLoaded] = useState<ProfessionalResponse | null>(null);
  const [person, setPerson] = useState<PersonRef | null>(null);
  const [values, setValues] = useState<Values>({
    partner: false,
    reviewer: false,
    dailyHours: 8,
    startedOn: today,
    status: "Active",
    custom: {},
  });
  // The labels of the entries the pickers show (the values hold only their ids).
  const [picked, setPicked] = useState<Record<string, PickerOption | null>>({});
  const [effectiveFrom, setEffectiveFrom] = useState(monthOf(today));
  const [history, setHistory] = useState<StatusChange[]>([]);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [statusAction, setStatusAction] = useState<"deactivate" | "reactivate" | null>(null);
  const [reason, setReason] = useState("");
  const [endDate, setEndDate] = useState(today);
  // "Corrigir período": the Office and Practice Group of one period, e.g. a migrated month without them.
  const [correcting, setCorrecting] = useState<{
    period: Period;
    office: PickerOption | null;
    group: PickerOption | null;
    reason: string;
  } | null>(null);
  const [failure, setFailure] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (isNew) return;
    void api.get<ProfessionalResponse>(`/api/professionals/${id}`).then((r) => {
      if (!r.ok) return setFailure(r.status);
      setLoaded(r.data);
      setPerson(r.data.person);
      setValues(toValues(r.data));
      setPicked({
        officeId: entryOption(r.data.current.office, locale),
        practiceGroupId: entryOption(r.data.current.practiceGroup, locale),
      });
    });
    void api.get<StatusChange[]>(`/api/professionals/${id}/history`).then((r) => r.ok && setHistory(r.data));
  }, [api, id, isNew, locale]);

  function show(p: ProfessionalResponse) {
    setLoaded(p);
    setPerson(p.person);
    setValues(toValues(p));
    setPicked({
      officeId: entryOption(p.current.office, locale),
      practiceGroupId: entryOption(p.current.practiceGroup, locale),
    });
  }

  const message = (p: ApiProblem) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);
  const categoryList = categories.status === "ok" ? categories.data : [];
  const entryPicker =
    (field: "officeId" | "practiceGroupId", list: "offices" | "practice-groups"): ReferenceControl =>
    ({ id: inputId, value, onChange, readOnly, ...aria }) => (
      <ReferencePicker
        list={list}
        id={inputId}
        {...aria}
        readOnly={readOnly}
        value={value ? (picked[field] ?? null) : null}
        onPick={(o) => {
          setPicked((x) => ({ ...x, [field]: o }));
          onChange(o?.id ?? null);
        }}
      />
    );
  const fields = professionalFields(m, categoryList, loaded?.current.category.code, canEdit, {
    officeId: entryPicker("officeId", "offices"),
    practiceGroupId: entryPicker("practiceGroupId", "practice-groups"),
  });
  const document = configuration.status === "ok" ? configuration.data.document : { customFields: [], layouts: [] };
  const layout = layoutFor("professional", document, defaultProfessionalLayout);
  // The same rule as the server (ADR-0033): the period is sent only when the screen's values differ from this month's, and
  // the server applies them from "effective from" onward only if they differ from that month's values, replacing later periods.
  const differs = (p: Period | undefined) =>
    !!p &&
    (values.category !== p.category.code ||
      values.partner !== p.partner ||
      Number(values.dailyHours) !== p.dailyHours ||
      (values.officeId ?? null) !== (p.office?.id ?? null) ||
      (values.practiceGroupId ?? null) !== (p.practiceGroup?.id ?? null));
  const periodAt = (month: string) =>
    loaded ? (loaded.periods.filter((p) => monthOf(p.startsOn) <= month).pop() ?? loaded.periods[0]) : undefined;
  const periodChanged = differs(loaded?.current);
  const rewrites = periodChanged && differs(periodAt(effectiveFrom));
  const laterPeriods =
    rewrites && loaded ? loaded.periods.filter((p) => monthOf(p.startsOn) > effectiveFrom).length : 0;

  const showProblems = (problems: ApiProblem[], fallback: string) => {
    setErrors(Object.fromEntries(problems.map((p) => [fieldOf(p.path), message(p)])));
    setBanner({ kind: "error", text: problems.length ? pm.attention : fallback });
  };

  async function save() {
    if (!person) {
      setBanner({ kind: "error", text: m.choosePersonFirst });
      return;
    }
    setBusy(true);
    setBanner(null);
    const category = categoryList.find((c) => c.code === values.category);
    const body = {
      initials: values.initials ?? "",
      displayName: values.displayName || null,
      barNumber: values.barNumber || null,
      reviewer: values.reviewer === true,
      startedOn: values.startedOn,
      login: values.login || null,
      notes: values.notes || null,
      custom: values.custom,
      // Unchanged period values are not sent, so editing other fields never touches the history.
      period:
        isNew || periodChanged
          ? {
              categoryId: category?.id ?? "00000000-0000-0000-0000-000000000000",
              partner: values.partner === true,
              dailyHours: values.dailyHours ?? 0,
              officeId: values.officeId || null,
              practiceGroupId: values.practiceGroupId || null,
              effectiveFrom: `${effectiveFrom}-01`,
            }
          : null,
    };
    const result = isNew
      ? await api.post<ProfessionalResponse>("/api/professionals", { personId: person.id, ...body })
      : await api.put<ProfessionalResponse>(`/api/professionals/${id}`, { version: loaded!.version, ...body });
    setBusy(false);
    if (result.ok) {
      // It may be the signed-in User's own Professional: the menu and pages ask again.
      forgetMyProfessional();
      setErrors({});
      setBanner({ kind: "ok", text: m.saved });
      if (isNew) navigate(`/professionals/${result.data.id}`, { replace: true });
      else show(result.data);
      return;
    }
    showProblems(result.problems, result.status === 409 ? pm.conflict : result.message);
  }

  async function changeStatus() {
    if (!statusAction || !loaded) return;
    setBusy(true);
    const result = await api
      .post<ProfessionalResponse>(`/api/professionals/${loaded.id}/${statusAction}`, {
        reason,
        on: statusAction === "deactivate" ? endDate : null,
        version: loaded.version,
      })
      .finally(() => setBusy(false));
    if (!result.ok) {
      const problem = result.problems[0];
      setBanner({ kind: "error", text: problem ? message(problem) : result.message });
      return;
    }
    show(result.data);
    setStatusAction(null);
    setReason("");
    setBanner({ kind: "ok", text: m.saved });
    const h = await api.get<StatusChange[]>(`/api/professionals/${loaded.id}/history`);
    if (h.ok) setHistory(h.data);
  }

  // Any entry by name or code, active or not: a past month may name an Office or group closed since.
  const searchEntries = (list: "offices" | "practice-groups") => async (text: string) => {
    const r = await api.get<{ items: EntryRef[] }>(
      `/api/reference-lists/${list}?pageSize=10&search=${encodeURIComponent(text)}`,
    );
    return r.ok ? r.data.items.map((e) => entryOption(e, locale)!) : [];
  };

  async function correct() {
    if (!loaded || !correcting?.period.id) return;
    const missing: Record<string, string> = {};
    if (!correcting.office) missing.correctOffice = pm.required;
    if (!correcting.group) missing.correctGroup = pm.required;
    if (!correcting.reason.trim()) missing.correctReason = pm.required;
    if (Object.keys(missing).length) return setErrors(missing);
    setBusy(true);
    const result = await api.post<ProfessionalResponse>(
      `/api/professionals/${loaded.id}/periods/${correcting.period.id}/correct`,
      {
        version: loaded.version,
        officeId: correcting.office!.id,
        practiceGroupId: correcting.group!.id,
        reason: correcting.reason.trim(),
      },
    );
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [`correct-${p.path}`, message(p)])));
      setBanner({ kind: "error", text: result.status === 409 ? pm.conflict : pm.attention });
      return;
    }
    show(result.data);
    setCorrecting(null);
    setErrors({});
    setBanner({ kind: "ok", text: m.periodCorrected });
    const h = await api.get<StatusChange[]>(`/api/professionals/${loaded.id}/history`);
    if (h.ok) setHistory(h.data);
  }

  if (failure !== null)
    return (
      <RecordUnavailable
        status={failure}
        forbiddenReason={m.forbiddenReason}
        notFound={m.notFound}
        backTo="/professionals"
        backLabel={m.backToList}
      />
    );
  if (!isNew && !loaded) return <p className="text-muted-foreground">{m.loading}</p>;

  const title = isNew ? m.newProfessional : `${loaded!.initials} · ${loaded!.displayName ?? person?.name ?? ""}`;
  return (
    <section className="flex flex-col gap-6" aria-labelledby="professional-heading" lang={locale}>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <Link to="/professionals" className="text-xs text-muted-foreground hover:underline">
            ← {m.back}
          </Link>
          <h1 id="professional-heading" className="text-xl font-semibold">
            {title}
          </h1>
          {!isNew && (
            <p className="text-xs text-muted-foreground" data-testid="professional-status">
              {loaded!.status === "Active" ? m.statusActive : m.statusInactive}
            </p>
          )}
        </div>
        {!isNew && canEdit && (
          <Button
            variant="outline"
            onClick={() => setStatusAction(loaded!.status === "Active" ? "deactivate" : "reactivate")}
            data-tour="professional-status"
          >
            <Icon name={loaded!.status === "Active" ? "person_off" : "person_check"} />{" "}
            {loaded!.status === "Active" ? m.deactivate : m.reactivate}
          </Button>
        )}
      </div>

      {!isNew && loaded && (
        <DataIssuesNotice records={[{ entity: "professional", id: loaded.id }]} refresh={loaded.version} />
      )}

      {!canEdit && <p className="text-sm text-muted-foreground">{m.adminOnly}</p>}

      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}

      {statusAction && (
        <form
          className="flex flex-wrap items-end gap-2 rounded-lg border p-4"
          onSubmit={(e) => {
            e.preventDefault();
            void changeStatus();
          }}
        >
          <Field id="professional-status-reason" label={m.reason} required className="min-w-64 flex-1">
            <Input value={reason} onChange={(e) => setReason(e.target.value)} autoFocus />
          </Field>
          {statusAction === "deactivate" && (
            <Field id="professional-status-end" label={m.endDate} required>
              <DateInput value={endDate} max={today} onChange={(e) => setEndDate(e.target.value)} />
            </Field>
          )}
          <Button type="submit" disabled={busy}>
            {m.confirm}
          </Button>
          <Button type="button" variant="ghost" onClick={() => setStatusAction(null)}>
            {m.cancel}
          </Button>
        </form>
      )}

      <PersonSection
        isNew={isNew}
        canEdit={canEdit}
        person={person}
        onChange={(p) => {
          setPerson(p);
          setValues((v) => ({ ...v, name: p?.name ?? "" }));
        }}
      />

      {(person || !isNew) && (
        <form
          className="flex flex-col gap-6"
          noValidate
          data-tour="professional-form"
          onSubmit={(e) => {
            e.preventDefault();
            void save();
          }}
        >
          {categories.status === "ok" && categoryList.length === 0 && (
            <p role="alert" className="text-sm text-warning">
              {m.noCategories}
            </p>
          )}
          <LayoutForm
            entity="professional"
            idPrefix="professional"
            layout={layout}
            configuration={document}
            standardFields={fields}
            values={values}
            onChange={(field, value) => setValues((v) => setValue(v, field, value))}
            errors={errors}
            user={user}
            today={today}
          />

          {!isNew && canEdit && (
            <div className="flex flex-col gap-2 rounded-lg border p-4" data-tour="professional-effective-from">
              <Field
                id="professional-effectiveFrom"
                label={m.effectiveFrom}
                help={m.effectiveFromHelp}
                error={errors.effectiveFrom}
                className="max-w-xs"
              >
                <MonthInput
                  value={effectiveFrom}
                  min={monthOf(String(values.startedOn ?? today))}
                  onChange={(e) => setEffectiveFrom(e.target.value || monthOf(today))}
                />
              </Field>
              {laterPeriods > 0 && (
                <p role="status" className="text-sm text-warning">
                  {format(m.replacesLater, { count: String(laterPeriods) })}
                </p>
              )}
            </div>
          )}

          {canEdit && (
            <div className="flex gap-2">
              <Button type="submit" disabled={busy} data-tour="professional-save">
                <Icon name="save" /> {m.save}
              </Button>
              <Button type="button" variant="ghost" onClick={() => navigate("/professionals")}>
                {m.cancel}
              </Button>
            </div>
          )}
        </form>
      )}

      {!isNew && loaded && (
        <section
          className="flex flex-col gap-2"
          aria-labelledby="professional-periods"
          data-tour="professional-history"
        >
          <h2 id="professional-periods" className="text-sm font-semibold">
            {m.history}
          </h2>
          <p className="text-xs text-muted-foreground">{m.historyIntro}</p>
          <Table>
            <thead>
              <tr>
                <Th>{m.periodFrom}</Th>
                <Th>{m.category}</Th>
                <Th>{m.partner}</Th>
                <Th>{m.dailyHours}</Th>
                <Th>{m.office}</Th>
                <Th>{m.practiceGroup}</Th>
                <Th>
                  <span className="sr-only">{m.status}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {[...loaded.periods].reverse().map((p) => (
                <tr key={p.startsOn}>
                  <Td className="tabular-nums">{date(p.startsOn)}</Td>
                  <Td>
                    {p.category.name} ({p.category.code})
                  </Td>
                  <Td>{p.partner ? m.yes : m.no}</Td>
                  <Td className="tabular-nums">{p.dailyHours}</Td>
                  <Td>{p.office ? entryName(p.office, locale) : ""}</Td>
                  <Td>{p.practiceGroup ? entryName(p.practiceGroup, locale) : ""}</Td>
                  <Td>
                    {p.startsOn === loaded.current.startsOn ? (
                      <Badge tone="success">{m.current}</Badge>
                    ) : p.startsOn > loaded.current.startsOn ? (
                      <Badge tone="warning">{m.scheduled}</Badge>
                    ) : null}
                    {canEdit && p.id && (
                      <Button
                        size="sm"
                        variant="ghost"
                        data-tour="correct-period"
                        onClick={() => {
                          setErrors({});
                          setCorrecting({
                            period: p,
                            office: entryOption(p.office, locale),
                            group: entryOption(p.practiceGroup, locale),
                            reason: "",
                          });
                        }}
                      >
                        <Icon name="edit_calendar" size="sm" /> {m.correctPeriod}
                      </Button>
                    )}
                  </Td>
                </tr>
              ))}
            </tbody>
          </Table>
          {correcting && (
            <form
              className="flex flex-wrap items-end gap-3 rounded-lg border bg-card p-4"
              noValidate
              aria-labelledby="correct-period-heading"
              onSubmit={(e) => {
                e.preventDefault();
                void correct();
              }}
            >
              <h3 id="correct-period-heading" className="w-full text-sm font-semibold">
                {format(m.correctPeriodTitle, { date: date(correcting.period.startsOn) })}
              </h3>
              <p className="w-full text-xs text-muted-foreground">{m.correctPeriodHelp}</p>
              <Field
                id="correct-office"
                label={m.office}
                required
                error={errors.correctOffice ?? errors["correct-officeId"]}
                className="w-64"
              >
                <RecordPicker
                  value={correcting.office}
                  onChange={(o) => setCorrecting({ ...correcting, office: o })}
                  search={searchEntries("offices")}
                  placeholder={m.office}
                  clearLabel={m.cancel}
                />
              </Field>
              <Field
                id="correct-group"
                label={m.practiceGroup}
                required
                error={errors.correctGroup ?? errors["correct-practiceGroupId"]}
                className="w-64"
              >
                <RecordPicker
                  value={correcting.group}
                  onChange={(o) => setCorrecting({ ...correcting, group: o })}
                  search={searchEntries("practice-groups")}
                  placeholder={m.practiceGroup}
                  clearLabel={m.cancel}
                />
              </Field>
              <Field
                id="correct-reason"
                label={m.reason}
                required
                error={errors.correctReason ?? errors["correct-reason"]}
                className="min-w-64 flex-1"
              >
                <Input
                  value={correcting.reason}
                  onChange={(e) => setCorrecting({ ...correcting, reason: e.target.value })}
                />
              </Field>
              <div className="flex gap-2">
                <Button type="submit" disabled={busy}>
                  <Icon name="save" /> {m.save}
                </Button>
                <Button type="button" variant="ghost" onClick={() => setCorrecting(null)}>
                  {m.cancel}
                </Button>
              </div>
            </form>
          )}
        </section>
      )}

      {!isNew && loaded && <ProfessionalWorkGroups professionalId={loaded.id} />}

      {!isNew && history.length > 0 && (
        <section className="flex flex-col gap-2" aria-labelledby="professional-status-history">
          <h2 id="professional-status-history" className="text-sm font-semibold">
            {m.statusHistory}
          </h2>
          <ul className="flex flex-col gap-1 text-sm">
            {history.map((h) => (
              <li key={h.id}>
                <span className="font-semibold">
                  {h.kind === "Deactivated"
                    ? m.kindDeactivated
                    : h.kind === "PeriodCorrected"
                      ? m.kindPeriodCorrected
                      : m.kindReactivated}
                </span>
                {" · "}
                {h.reason}
                <span className="block text-xs text-muted-foreground">
                  {format(m.changedBy, { user: h.changedBy, date: date(h.changedAt.slice(0, 10)) })}
                </span>
              </li>
            ))}
          </ul>
        </section>
      )}
    </section>
  );
}

type Candidate = PersonRef & { professionalId: string | null; professionalInitials: string | null };

/**
 * The Person this Professional is (ADR-0033): on a new Professional, search for an existing Person or add one (through
 * Legal's API); on an existing one, its identity, editable here and shared with the Person's other roles.
 */
function PersonSection({
  isNew,
  canEdit,
  person,
  onChange,
}: {
  isNew: boolean;
  canEdit: boolean;
  person: PersonRef | null;
  onChange: (person: PersonRef | null) => void;
}) {
  const api = useApiClient();
  const { m, format } = useI18n(professionalMessages);
  const { m: pm } = useI18n(problemMessages);
  const [search, setSearch] = useState("");
  const [candidates, setCandidates] = useState<Candidate[] | null>(null);
  const [form, setForm] = useState<{ name: string; taxId: string; email: string } | null>(null);
  const [version, setVersion] = useState<number | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [notice, setNotice] = useState<string | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const message = (p: ApiProblem) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);

  async function find() {
    setBusy(true);
    const r = await api
      .get<Candidate[]>(`/api/professionals/person-candidates?search=${encodeURIComponent(search.trim())}`)
      .finally(() => setBusy(false));
    setCandidates(r.ok ? r.data : []);
  }

  async function startEdit() {
    if (!person) return;
    const r = await api.get<PersonRef & { version: number }>(`/api/persons/${person.id}`);
    if (!r.ok) return;
    setVersion(r.data.version);
    setForm({ name: r.data.name, taxId: r.data.taxId ?? "", email: r.data.email ?? "" });
    setErrors({});
  }

  async function submit() {
    if (!form) return;
    setBusy(true);
    setFailure(null);
    const identity = { kind: "Individual", name: form.name, taxId: form.taxId || null, email: form.email || null };
    const r =
      isNew || version === null
        ? await api.post<PersonRef>("/api/persons", identity)
        : await api.put<PersonRef>(`/api/persons/${person!.id}/identity`, {
            version,
            name: form.name,
            taxId: form.taxId || null,
            email: form.email || null,
          });
    setBusy(false);
    if (!r.ok) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path.replace("person.", ""), message(p)])));
      // A problem not about one of these fields (e.g. a Client's Person, edited on the Client screen) shows above the form.
      const general = r.problems.find((p) => !["person.name", "person.taxId", "person.email"].includes(p.path));
      setFailure(
        general ? message(general) : r.problems.length === 0 ? (r.status === 409 ? pm.conflict : r.message) : null,
      );
      return;
    }
    onChange({ id: r.data.id, kind: r.data.kind, name: r.data.name, taxId: r.data.taxId, email: r.data.email });
    setForm(null);
    setVersion(null);
    setNotice(isNew ? null : m.personSaved);
  }

  const personForm = form && (
    <form
      className="grid gap-4 sm:grid-cols-3"
      noValidate
      onSubmit={(e) => {
        e.preventDefault();
        void submit();
      }}
    >
      <Field id="person-name" label={m.name} required error={errors.name}>
        <Input value={form.name} maxLength={255} onChange={(e) => setForm({ ...form, name: e.target.value })} />
      </Field>
      <Field id="person-taxId" label={m.taxId} required error={errors.taxId}>
        <Input value={form.taxId} maxLength={14} onChange={(e) => setForm({ ...form, taxId: e.target.value })} />
      </Field>
      <Field id="person-email" label={m.email} error={errors.email}>
        <Input type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} />
      </Field>
      <div className="flex gap-2 sm:col-span-3">
        <Button type="submit" disabled={busy}>
          <Icon name="save" /> {isNew ? m.personCreate : m.save}
        </Button>
        <Button type="button" variant="ghost" onClick={() => setForm(null)}>
          {m.cancel}
        </Button>
      </div>
    </form>
  );

  return (
    <fieldset className="flex flex-col gap-3 rounded-lg border p-4" data-tour="professional-person">
      <legend className="px-1 text-sm font-semibold">{m.person}</legend>
      {failure && (
        <p role="alert" className="text-sm text-destructive">
          {failure}
        </p>
      )}
      {notice && (
        <p role="status" className="text-sm text-success">
          {notice}
        </p>
      )}
      {person && !form ? (
        <div className="flex flex-wrap items-center gap-3">
          <div className="mr-auto">
            <p className="font-semibold">{person.name}</p>
            <p className="text-xs text-muted-foreground">
              {[formatTaxId(person.taxId), person.email].filter(Boolean).join(" · ")}
            </p>
            {!isNew && <p className="text-xs text-muted-foreground">{m.personShared}</p>}
          </div>
          {canEdit && isNew && (
            <Button type="button" variant="outline" onClick={() => onChange(null)}>
              <Icon name="swap_horiz" /> {m.changePerson}
            </Button>
          )}
          {canEdit && !isNew && (
            <Button type="button" variant="outline" onClick={() => void startEdit()}>
              <Icon name="edit" /> {m.editPerson}
            </Button>
          )}
        </div>
      ) : form ? (
        personForm
      ) : (
        <>
          <p className="text-sm text-muted-foreground">{m.personIntro}</p>
          <form
            role="search"
            className="flex flex-wrap gap-2"
            onSubmit={(e) => {
              e.preventDefault();
              void find();
            }}
          >
            <Input
              type="search"
              aria-label={m.personSearch}
              placeholder={m.personSearch}
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              className="max-w-md"
            />
            <Button type="submit" variant="outline" disabled={busy || search.trim().length < 2}>
              <Icon name="search" />
            </Button>
            <Button
              type="button"
              variant="outline"
              onClick={() => {
                setErrors({});
                setForm({ name: /\d/.test(search) ? "" : search, taxId: /\d/.test(search) ? search : "", email: "" });
              }}
            >
              <Icon name="person_add" /> {m.newPerson}
            </Button>
          </form>
          {candidates && candidates.length === 0 && <p className="text-sm text-muted-foreground">{m.personNone}</p>}
          {candidates && candidates.length > 0 && (
            <ul className="flex flex-col divide-y rounded-lg border">
              {candidates.map((c) => {
                const why = c.professionalInitials
                  ? format(m.personAlready, { initials: c.professionalInitials })
                  : c.kind !== "Individual"
                    ? m.personNotIndividual
                    : null;
                return (
                  <li key={c.id} className="flex flex-wrap items-center gap-3 px-3 py-2">
                    <div className="mr-auto">
                      <p className="font-semibold">{c.name}</p>
                      <p className="text-xs text-muted-foreground">
                        {[formatTaxId(c.taxId), c.email].filter(Boolean).join(" · ")}
                      </p>
                      {why && <p className="text-xs text-muted-foreground">{why}</p>}
                    </div>
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      disabled={!!why}
                      title={why ?? undefined}
                      onClick={() => onChange(c)}
                    >
                      {m.personPick}
                    </Button>
                  </li>
                );
              })}
            </ul>
          )}
        </>
      )}
    </fieldset>
  );
}
