import { useCallback, useEffect, useMemo, useState } from "react";

import { failureText } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { useAccess } from "@/auth/access";
import { MunicipalityCombobox } from "@/components/address/municipality-combobox";
import { EmptyState, ListError, RowActionsTrigger, SkeletonRows, StatusTabs } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { RecordPicker, type PickerOption } from "@/components/record-picker";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { dayIn, HOLIDAY_SCOPES, placeLabel, type FirmHoliday, type HolidayScope } from "./holidays";
import { ImportPanel } from "./import-panel";
import { firmHolidayMessages } from "./messages";

type Editing = {
  id?: string;
  version?: number;
  date: string;
  everyYear: boolean;
  name: string;
  scope: HolidayScope;
  uf: string;
  municipalityCode: string;
  municipalityText: string;
  office: PickerOption | null;
  hoursOff: string;
  countsForDeadlines: boolean;
  code: string;
};

type Office = { id: string; code: string | null; name: string; uf?: string | null; municipalityCode?: string | null };

/** Hours off as typed: up to two digits and two decimals, comma or point. */
const HOURS = /^\d{1,2}([.,]\d{1,2})?$/;
type State = { uf: string; name: string };

/**
 * Firm Holidays (Administração › Feriados do escritório), a year at a time: dated holidays of that year and every yearly one,
 * each with its Holiday Scope (ADR-0054). Tabs filter by scope; "Calendário da unidade" shows one Office's calendar (its
 * own holidays and every one it inherits). Everyone may read them; Users with `configuration.manage` change them.
 */
export function FirmHolidaysPage() {
  const api = useApiClient();
  const { can } = useAccess();
  const canEdit = can("configuration.manage");
  const { m, date, locale, format } = useI18n(firmHolidayMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  // The yearly reminder links here with ?year= (ADR-0054 §11).
  const [year, setYear] = useState(() => {
    const asked = Number(new URLSearchParams(window.location.search).get("year"));
    return Number.isInteger(asked) && asked >= 2003 && asked <= 2199 ? asked : new Date().getFullYear();
  });
  const [importing, setImporting] = useState(false);
  const [refresh, setRefresh] = useState(0);
  const [scopeTab, setScopeTab] = useState<HolidayScope | "">("");
  const [officeFilter, setOfficeFilter] = useState("");
  const list = useApi<FirmHoliday[]>(
    `/api/firm-holidays?year=${year}${officeFilter ? `&officeId=${officeFilter}` : ""}&r=${refresh}`,
  );
  const states = useApi<State[]>("/api/localities/states");
  const { confirm, dialog } = useConfirm();
  const [officeFilterOption, setOfficeFilterOption] = useState<PickerOption | null>(null);
  // The Offices the shown holidays name, and the filtered one, active or not (a closed Office keeps its history).
  const officeIds = useMemo(() => {
    const ids = new Set(
      list.status === "ok" ? list.data.map((h) => h.officeId).filter((id): id is string => !!id) : [],
    );
    if (officeFilter) ids.add(officeFilter);
    return [...ids].sort();
  }, [list, officeFilter]);
  const officePage = useApi<{ items: Office[] }>(
    officeIds.length
      ? `/api/reference-lists/offices?pageSize=100&${officeIds.map((id) => `ids=${id}`).join("&")}`
      : null,
  );
  const offices = useMemo(() => (officePage.status === "ok" ? officePage.data.items : []), [officePage]);
  const officeNames = useMemo(() => Object.fromEntries(offices.map((o) => [o.id, o.name])), [offices]);
  // Any Office by name or code, active or not.
  const searchOffices = useCallback(
    async (text: string) => {
      const r = await api.get<{ items: Office[] }>(
        `/api/reference-lists/offices?pageSize=10&search=${encodeURIComponent(text)}`,
      );
      return r.ok ? r.data.items.map((o) => ({ id: o.id, label: o.code ? `${o.code} · ${o.name}` : o.name })) : [];
    },
    [api],
  );
  const [municipalities, setMunicipalities] = useState<Record<string, { name: string; uf: string }>>({});
  const [editing, setEditing] = useState<Editing | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  // The names of the Municipalities of municipal holidays (a handful), for their chips.
  useEffect(() => {
    if (list.status !== "ok") return;
    const missing = [
      ...new Set(list.data.map((h) => h.municipalityCode).filter((c): c is string => !!c && !(c in municipalities))),
    ];
    if (missing.length === 0) return;
    void Promise.all(
      missing.map((code) =>
        api.get<{ ibgeCode: string; name: string; uf: string }>(`/api/localities/municipalities/${code}`),
      ),
    ).then((results) =>
      setMunicipalities((known) => ({
        ...known,
        ...Object.fromEntries(
          results.flatMap((r) => (r.ok ? [[r.data.ibgeCode, { name: r.data.name, uf: r.data.uf }]] : [])),
        ),
      })),
    );
  }, [list, municipalities, api]);

  const scopeWord: Record<HolidayScope, string> = {
    Firm: m.scopeFirm,
    National: m.scopeNational,
    State: m.scopeState,
    Municipality: m.scopeMunicipality,
    Office: m.scopeOffice,
  };
  const message = (p: ApiProblem) => {
    if (p.code === "holiday-in-closed-period" && p.params?.office)
      return problemText({ ...p, code: "closedInOffice" }, { closedInOffice: m.closedInOffice }, date);
    if (p.code === "duplicate-code") return m.codeTaken;
    if (p.code === "invalid-hours") return m.invalidHours;
    if (p.code === "unknown-state") return m.unknownState;
    return problemText(p, pm, date);
  };
  // Intl's own case: "sexta-feira" in Portuguese and "viernes" in Spanish are lower case, "Friday" capitalised (I-15).
  const weekday = (iso: string) =>
    new Intl.DateTimeFormat(locale, { weekday: "long", timeZone: "UTC" }).format(new Date(`${iso}T00:00:00Z`));
  // A yearly 29 February has no day in a year that isn't a leap year: it doesn't show there.
  const all =
    list.status === "ok"
      ? list.data
          .flatMap((h) => {
            const day = dayIn(h, year);
            return day ? [{ ...h, day }] : [];
          })
          .sort((a, b) => a.day.localeCompare(b.day))
      : [];
  const counts = Object.fromEntries(HOLIDAY_SCOPES.map((s) => [s, all.filter((h) => h.scope === s).length]));
  const rows = scopeTab ? all.filter((h) => h.scope === scopeTab) : all;
  const filteredOffice = offices.find((o) => o.id === officeFilter);

  // The form's fields show their problems; any other refusal (a day the Cut-off closed, a delete) has no field: the banner
  // says why, in words (I-02).
  function fail(result: { status: number; message: string; problems: ApiProblem[] }, onForm: boolean) {
    setErrors(onForm ? Object.fromEntries(result.problems.map((p) => [p.path, message(p)])) : {});
    const formFields = new Set(["name", "uf", "municipalityCode", "officeId", "hoursOff", "code", "countryCode"]);
    // A closed period is said in the banner too: it explains why the date can't be used (the field only marks it).
    const closed = result.problems.some((p) => p.code === "holiday-in-closed-period");
    const shown = (path: string) => onForm && (formFields.has(path) || (path === "date" && !closed));
    setBanner({ kind: "error", text: failureText(result, message, pm, shown) });
  }

  async function save(h: Editing) {
    const missing: Record<string, string> = {};
    if (!h.date) missing.date = pm.required;
    if (!h.name.trim()) missing.name = pm.required;
    if (h.scope === "State" && !h.uf) missing.uf = pm.required;
    if (h.scope === "Municipality" && !h.municipalityCode) missing.municipalityCode = pm.required;
    if (h.scope === "Office" && !h.office) missing.officeId = pm.required;
    if (h.hoursOff.trim() && !HOURS.test(h.hoursOff.trim())) missing.hoursOff = m.invalidHours;
    if (Object.keys(missing).length) return setErrors(missing);
    setBusy(true);
    setBanner(null);
    const body = {
      version: h.version,
      date: h.date,
      everyYear: h.everyYear,
      name: h.name.trim(),
      scope: h.scope,
      countryCode: h.scope === "National" ? "BR" : null,
      uf: h.scope === "State" ? h.uf : null,
      municipalityCode: h.scope === "Municipality" ? h.municipalityCode : null,
      officeId: h.scope === "Office" ? (h.office?.id ?? null) : null,
      hoursOff: h.hoursOff.trim() ? Number(h.hoursOff.replace(",", ".")) : null,
      countsForDeadlines: h.countsForDeadlines,
      code: h.code.trim() || null,
    };
    const result = h.id
      ? await api.put<FirmHoliday>(`/api/firm-holidays/${h.id}`, body)
      : await api.post<FirmHoliday>("/api/firm-holidays", body);
    setBusy(false);
    if (!result.ok) return fail(result, true);
    setErrors({});
    setEditing(null);
    setBanner({ kind: "ok", text: m.saved });
    if (!result.data.everyYear) setYear(Number(result.data.date.slice(0, 4)));
    setRefresh((r) => r + 1);
  }

  async function remove(h: FirmHoliday & { day: string }) {
    const yes = await confirm({
      title: format(m.confirmDeleteTitle, { name: h.name }),
      description: `${date(h.day)} · ${m.confirmDelete}`,
      confirmLabel: m.delete,
      destructive: true,
    });
    if (!yes) return;
    setBanner(null);
    const result = await api.del(`/api/firm-holidays/${h.id}?version=${h.version}`);
    if (!result.ok) return fail(result, false);
    setBanner({ kind: "ok", text: m.deleted });
    setRefresh((r) => r + 1);
  }

  const blank: Editing = {
    date: "",
    everyYear: false,
    name: "",
    scope: "Firm",
    uf: "",
    municipalityCode: "",
    municipalityText: "",
    office: null,
    hoursOff: "",
    countsForDeadlines: false,
    code: "",
  };
  const start = () => {
    setErrors({});
    setEditing(blank);
  };
  const edit = (h: FirmHoliday & { day: string }) => {
    setErrors({});
    const city = h.municipalityCode ? municipalities[h.municipalityCode] : undefined;
    setEditing({
      id: h.id,
      version: h.version,
      everyYear: h.everyYear,
      name: h.name,
      date: h.day,
      scope: h.scope,
      uf: h.uf ?? city?.uf ?? "",
      municipalityCode: h.municipalityCode ?? "",
      municipalityText: city?.name ?? "",
      office: h.officeId ? { id: h.officeId, label: officeNames[h.officeId] ?? h.officeId } : null,
      hoursOff: h.hoursOff == null ? "" : String(h.hoursOff),
      countsForDeadlines: h.countsForDeadlines,
      code: h.code ?? "",
    });
  };

  const form = editing && (
    <form
      className="flex flex-wrap items-end gap-3 rounded-lg border bg-card p-4"
      noValidate
      data-tour="firm-holiday-form"
      onSubmit={(e) => {
        e.preventDefault();
        void save(editing);
      }}
    >
      <Field id="holiday-date" label={m.date} required error={errors.date} className="w-44">
        <Input type="date" value={editing.date} onChange={(e) => setEditing({ ...editing, date: e.target.value })} />
      </Field>
      <Field
        id="holiday-name"
        label={m.name}
        required
        help={m.nameHelp}
        error={errors.name}
        className="min-w-64 flex-1"
      >
        <Input
          value={editing.name}
          maxLength={200}
          autoFocus
          onChange={(e) => setEditing({ ...editing, name: e.target.value })}
        />
      </Field>
      <Field id="holiday-scope" label={m.scope} help={m.scopeHelp} className="w-56">
        <Select
          value={editing.scope}
          onChange={(e) => setEditing({ ...editing, scope: e.target.value as HolidayScope })}
        >
          {HOLIDAY_SCOPES.map((s) => (
            <option key={s} value={s}>
              {scopeWord[s]}
            </option>
          ))}
        </Select>
      </Field>
      {(editing.scope === "State" || editing.scope === "Municipality") && (
        <Field id="holiday-uf" label={m.uf} required={editing.scope === "State"} error={errors.uf} className="w-40">
          <Select
            value={editing.uf}
            onChange={(e) => setEditing({ ...editing, uf: e.target.value, municipalityCode: "", municipalityText: "" })}
          >
            <option value="">{m.chooseUf}</option>
            {states.status === "ok" &&
              states.data.map((s) => (
                <option key={s.uf} value={s.uf}>
                  {s.uf}
                </option>
              ))}
          </Select>
        </Field>
      )}
      {editing.scope === "Municipality" && (
        <Field
          id="holiday-municipalityCode"
          label={m.municipality}
          required
          error={errors.municipalityCode}
          className="min-w-64"
        >
          <MunicipalityCombobox
            uf={editing.uf || null}
            text={editing.municipalityText}
            onTextChange={(text) => setEditing({ ...editing, municipalityText: text, municipalityCode: "" })}
            onSelect={(c) =>
              setEditing({ ...editing, municipalityCode: c.ibgeCode, municipalityText: c.name, uf: c.uf })
            }
          />
        </Field>
      )}
      {editing.scope === "Office" && (
        <Field id="holiday-officeId" label={m.office} required error={errors.officeId} className="w-64">
          <RecordPicker
            value={editing.office}
            onChange={(o) => setEditing({ ...editing, office: o })}
            search={searchOffices}
            placeholder={m.chooseOffice}
            clearLabel={m.cancel}
          />
        </Field>
      )}
      <Field id="holiday-hoursOff" label={m.hoursOff} help={m.hoursOffHelp} error={errors.hoursOff} className="w-48">
        <Input
          inputMode="decimal"
          value={editing.hoursOff}
          placeholder={m.wholeDay}
          onChange={(e) => setEditing({ ...editing, hoursOff: e.target.value })}
        />
      </Field>
      <Field id="holiday-code" label={m.code} help={m.codeHelp} error={errors.code} className="w-40">
        <Input value={editing.code} maxLength={50} onChange={(e) => setEditing({ ...editing, code: e.target.value })} />
      </Field>
      <div className="flex w-full flex-col gap-1">
        <label className="flex items-center gap-2 text-sm">
          <Checkbox
            checked={editing.everyYear}
            aria-describedby="holiday-every-year-help"
            onChange={(e) => setEditing({ ...editing, everyYear: e.target.checked })}
          />
          {m.everyYear}
        </label>
        <p id="holiday-every-year-help" className="text-xs text-muted-foreground">
          {m.everyYearHelp}
        </p>
        <label className="flex items-center gap-2 text-sm">
          <Checkbox
            checked={editing.countsForDeadlines}
            aria-describedby="holiday-deadlines-help"
            onChange={(e) => setEditing({ ...editing, countsForDeadlines: e.target.checked })}
          />
          {m.countsForDeadlines}
        </label>
        <p id="holiday-deadlines-help" className="text-xs text-muted-foreground">
          {m.countsForDeadlinesHelp}
        </p>
      </div>
      <div className="flex gap-2">
        <Button type="submit" disabled={busy}>
          <Icon name="save" /> {m.save}
        </Button>
        <Button
          type="button"
          variant="ghost"
          onClick={() => {
            setEditing(null);
            setErrors({});
          }}
        >
          {m.cancel}
        </Button>
      </div>
    </form>
  );

  const tabs = (
    <div data-tour="firm-holiday-scopes">
      <StatusTabs
        value={scopeTab}
        onChange={(v) => setScopeTab(v as HolidayScope | "")}
        tabs={[
          { value: "", label: m.scopeAll, count: all.length },
          ...HOLIDAY_SCOPES.map((sc) => ({ value: sc, label: scopeWord[sc], count: counts[sc] })),
        ]}
      />
    </div>
  );

  return (
    <section className="flex flex-col gap-4" aria-labelledby="firm-holidays-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="firm-holidays-heading" className="mr-auto text-xl font-semibold">
          {m.title}
        </h1>
        <Button
          variant="outline"
          onClick={() => {
            setBanner(null);
            setImporting(true);
          }}
          disabled={!canEdit}
          title={canEdit ? undefined : m.readOnly}
          data-tour="import-firm-holidays"
        >
          <Icon name="playlist_add" /> {m.importHolidays}
        </Button>
        <Button
          onClick={start}
          disabled={!canEdit}
          title={canEdit ? undefined : m.readOnly}
          data-tour="new-firm-holiday"
        >
          <Icon name="add" /> {m.newHoliday}
        </Button>
      </div>
      <p className="text-sm text-muted-foreground">{m.intro}</p>
      {!canEdit && <p className="text-sm text-muted-foreground">{m.readOnly}</p>}

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.kind === "ok" && <Icon name="check_circle" className="mr-1 align-[-2px]" />}
          {banner.text}
        </p>
      )}
      {form}
      {importing && (
        <ImportPanel
          key={year}
          year={year}
          onClose={() => setImporting(false)}
          onImported={(count) => {
            setBanner({ kind: "ok", text: format(m.importDone, { count }) });
            setRefresh((r) => r + 1);
          }}
        />
      )}

      <div className="flex flex-wrap items-end gap-4">
        <div className="flex items-center gap-2" data-tour="firm-holidays-year">
          <Button variant="ghost" size="sm" aria-label={m.previousYear} onClick={() => setYear((y) => y - 1)}>
            <Icon name="chevron_left" />
          </Button>
          <h2 className="text-base font-semibold tabular-nums" aria-live="polite">
            {format(m.year, { year })}
          </h2>
          <Button variant="ghost" size="sm" aria-label={m.nextYear} onClick={() => setYear((y) => y + 1)}>
            <Icon name="chevron_right" />
          </Button>
        </div>
        <div data-tour="firm-holiday-office">
          <Field id="holiday-office-filter" label={m.officeFilter} className="w-64">
            <RecordPicker
              value={officeFilterOption}
              onChange={(o) => {
                setOfficeFilterOption(o);
                setOfficeFilter(o?.id ?? "");
              }}
              search={searchOffices}
              placeholder={m.allOffices}
              clearLabel={m.allOffices}
            />
          </Field>
        </div>
      </div>
      {filteredOffice && (
        <p className="text-sm text-muted-foreground">
          {format(m.officeCalendarHint, { office: filteredOffice.name })}
          {!filteredOffice.municipalityCode && <> {m.noLocationHint}</>}
        </p>
      )}
      {tabs}

      {list.status === "error" && (
        <ListError message={list.message} problems={list.problems} onClear={() => setRefresh((r) => r + 1)} />
      )}
      {list.status === "ok" && rows.length === 0 ? (
        <EmptyState
          icon="event_busy"
          title={m.emptyTitle}
          body={m.emptyBody}
          action={
            canEdit ? (
              <Button onClick={start}>
                <Icon name="add" /> {m.newHoliday}
              </Button>
            ) : undefined
          }
        />
      ) : (
        <Table data-tour="firm-holidays-list">
          <thead>
            <tr>
              <Th>{m.date}</Th>
              <Th>{m.weekday}</Th>
              <Th>{m.name}</Th>
              <Th>{m.scope}</Th>
              <Th>{m.everyYear}</Th>
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok"
              ? list.status === "loading" && <SkeletonRows columns={6} />
              : rows.map((h) => (
                  <tr key={h.id} className="hover:bg-muted">
                    <Td className="tabular-nums">{date(h.day)}</Td>
                    <Td>{weekday(h.day)}</Td>
                    <Td>
                      <span className="font-semibold">{h.name}</span>
                      {h.hoursOff != null && (
                        <span className="block text-xs text-muted-foreground">
                          {format(m.hoursOffValue, {
                            hours: new Intl.NumberFormat(locale, { maximumFractionDigits: 2 }).format(h.hoursOff),
                          })}
                        </span>
                      )}
                      {h.source === "Preload" && (
                        <span className="block text-xs text-muted-foreground">{m.sourcePreload}</span>
                      )}
                    </Td>
                    <Td>
                      <Badge tone="neutral">
                        {placeLabel(h, { firm: m.scopeFirm, national: m.scopeNational }, municipalities, officeNames)}
                      </Badge>
                    </Td>
                    <Td>
                      <Badge tone={h.everyYear ? "success" : "neutral"}>{h.everyYear ? m.repeats : m.once}</Badge>
                    </Td>
                    <Td className="text-right">
                      {canEdit && (
                        <DropdownMenu>
                          <RowActionsTrigger />
                          <DropdownMenuContent>
                            <DropdownMenuItem onSelect={() => edit(h)}>
                              <Icon name="edit" size="sm" /> {m.edit}
                            </DropdownMenuItem>
                            <DropdownMenuItem onSelect={() => void remove(h)}>
                              <Icon name="delete" size="sm" /> {m.delete}
                            </DropdownMenuItem>
                          </DropdownMenuContent>
                        </DropdownMenu>
                      )}
                    </Td>
                  </tr>
                ))}
          </tbody>
        </Table>
      )}
      {dialog}
    </section>
  );
}
