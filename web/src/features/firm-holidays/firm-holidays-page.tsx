import { Fragment, useState } from "react";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { useAccess } from "@/auth/access";
import { EmptyState, ListError, RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Checkbox, Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { dayIn, type FirmHoliday } from "./holidays";
import { firmHolidayMessages } from "./messages";

type Editing = { id?: string; version?: number; date: string; everyYear: boolean; name: string };

/**
 * Firm Holidays (Administração › Feriados do escritório), a year at a time: dated holidays of that year and every yearly one.
 * Everyone may read them; Users with `configuration.manage` change them (ADR-0042).
 */
export function FirmHolidaysPage() {
  const api = useApiClient();
  const { can } = useAccess();
  const canEdit = can("configuration.manage");
  const { m, date, locale, format } = useI18n(firmHolidayMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const [year, setYear] = useState(() => new Date().getFullYear());
  const [refresh, setRefresh] = useState(0);
  const list = useApi<FirmHoliday[]>(`/api/firm-holidays?year=${year}&r=${refresh}`);
  const [editing, setEditing] = useState<Editing | null>(null);
  const [confirming, setConfirming] = useState<string | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const message = (p: ApiProblem) => problemText(p, pm, date);
  const weekday = (iso: string) =>
    new Intl.DateTimeFormat(locale, { weekday: "long", timeZone: "UTC" }).format(new Date(`${iso}T00:00:00Z`));
  // A yearly 29 February has no day in a year that isn't a leap year: it doesn't show there.
  const rows =
    list.status === "ok"
      ? list.data
          .flatMap((h) => {
            const day = dayIn(h, year);
            return day ? [{ ...h, day }] : [];
          })
          .sort((a, b) => a.day.localeCompare(b.day))
      : [];

  function fail(status: number, problems: ApiProblem[], text: string) {
    setErrors(Object.fromEntries(problems.map((p) => [p.path, message(p)])));
    setBanner({ kind: "error", text: status === 409 ? pm.conflict : problems.length ? pm.attention : text });
  }

  async function save(h: Editing) {
    const missing: Record<string, string> = {};
    if (!h.date) missing.date = pm.required;
    if (!h.name.trim()) missing.name = pm.required;
    if (Object.keys(missing).length) return setErrors(missing);
    setBusy(true);
    setBanner(null);
    const body = { version: h.version, date: h.date, everyYear: h.everyYear, name: h.name.trim() };
    const result = h.id
      ? await api.put<FirmHoliday>(`/api/firm-holidays/${h.id}`, body)
      : await api.post<FirmHoliday>("/api/firm-holidays", body);
    setBusy(false);
    if (!result.ok) return fail(result.status, result.problems, result.message);
    setErrors({});
    setEditing(null);
    setBanner({ kind: "ok", text: m.saved });
    if (!result.data.everyYear) setYear(Number(result.data.date.slice(0, 4)));
    setRefresh((r) => r + 1);
  }

  async function remove(h: FirmHoliday) {
    setConfirming(null);
    setBanner(null);
    const result = await api.del(`/api/firm-holidays/${h.id}?version=${h.version}`);
    if (!result.ok) return fail(result.status, result.problems, result.message);
    setBanner({ kind: "ok", text: m.deleted });
    setRefresh((r) => r + 1);
  }

  const start = () => {
    setErrors({});
    setEditing({ date: "", everyYear: false, name: "" });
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
          maxLength={100}
          autoFocus
          onChange={(e) => setEditing({ ...editing, name: e.target.value })}
        />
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

  return (
    <section className="flex flex-col gap-4" aria-labelledby="firm-holidays-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="firm-holidays-heading" className="mr-auto text-xl font-semibold">
          {m.title}
        </h1>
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

      {list.status === "error" && <ListError message={list.message} onClear={() => setRefresh((r) => r + 1)} />}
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
              <Th>{m.everyYear}</Th>
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok" ? (
              <SkeletonRows columns={5} />
            ) : (
              rows.map((h) => (
                <Fragment key={h.id}>
                  <tr className="hover:bg-muted">
                    <Td className="tabular-nums">{date(h.day)}</Td>
                    <Td className="capitalize">{weekday(h.day)}</Td>
                    <Td className="font-semibold">{h.name}</Td>
                    <Td>
                      <Badge tone={h.everyYear ? "success" : "neutral"}>{h.everyYear ? m.repeats : m.once}</Badge>
                    </Td>
                    <Td className="text-right">
                      {canEdit && (
                        <DropdownMenu>
                          <RowActionsTrigger />
                          <DropdownMenuContent>
                            <DropdownMenuItem
                              onSelect={() => {
                                setErrors({});
                                setEditing({
                                  id: h.id,
                                  version: h.version,
                                  everyYear: h.everyYear,
                                  name: h.name,
                                  date: h.day,
                                });
                              }}
                            >
                              <Icon name="edit" size="sm" /> {m.edit}
                            </DropdownMenuItem>
                            <DropdownMenuItem onSelect={() => setConfirming(h.id)}>
                              <Icon name="delete" size="sm" /> {m.delete}
                            </DropdownMenuItem>
                          </DropdownMenuContent>
                        </DropdownMenu>
                      )}
                    </Td>
                  </tr>
                  {confirming === h.id && (
                    <tr className="bg-muted">
                      <Td colSpan={5}>
                        <div className="flex flex-wrap items-center gap-2" role="group" aria-label={m.delete}>
                          <span className="mr-auto text-sm">
                            {m.confirmDelete} ({date(h.day)} · {h.name})
                          </span>
                          <Button size="sm" autoFocus onClick={() => void remove(h)}>
                            <Icon name="delete" size="sm" /> {m.delete}
                          </Button>
                          <Button size="sm" variant="ghost" onClick={() => setConfirming(null)}>
                            {m.cancel}
                          </Button>
                        </div>
                      </Td>
                    </tr>
                  )}
                </Fragment>
              ))
            )}
          </tbody>
        </Table>
      )}
    </section>
  );
}
