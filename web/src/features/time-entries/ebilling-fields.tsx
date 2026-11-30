import { useCallback, useMemo } from "react";

import { RecordPicker, type PickerOption } from "@/components/record-picker";
import { Field } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { searchCodes, type CodeOption, type EbillingContext, type EntryCodeValues } from "@/features/ebilling/api";
import { ebillingMessages } from "@/features/ebilling/messages";

const option = (o: CodeOption): PickerOption => ({ id: o.code, label: o.code, detail: o.name });

/**
 * The "E-billing" section of the time entry form (docs/specs/ebilling.md, "Screen"): shown only when the chosen Matter's
 * effective E-billing Profile is on, with Phase › Task › Activity pickers searchable by code and name. Choosing a task sets its
 * phase; choosing a phase narrows the tasks and clears a task of another phase. The server validates; this only helps.
 */
export function EbillingFields({
  matterId,
  value,
  onChange,
  errors,
}: {
  matterId: string | null;
  value: EntryCodeValues;
  onChange: (next: EntryCodeValues) => void;
  errors: Record<string, string>;
}) {
  const { m, format } = useI18n(ebillingMessages);
  const context = useApi<EbillingContext>(
    matterId ? `/api/time-entries/ebilling-context?matterId=${encodeURIComponent(matterId)}` : null,
  );
  const data = context.status === "ok" ? context.data : null;
  const phases = useMemo(() => data?.phases ?? [], [data]);
  const tasks = useMemo(() => data?.tasks ?? [], [data]);
  const activities = useMemo(() => data?.activities ?? [], [data]);

  const searchPhases = useCallback((text: string) => Promise.resolve(searchCodes(phases, text).map(option)), [phases]);
  const searchTasks = useCallback(
    (text: string) =>
      Promise.resolve(
        searchCodes(value.phase ? tasks.filter((t) => t.phase === value.phase) : tasks, text).map(option),
      ),
    [tasks, value.phase],
  );
  const searchActivities = useCallback(
    (text: string) => Promise.resolve(searchCodes(activities, text).map(option)),
    [activities],
  );

  if (!matterId || !data?.enabled) return null;
  const picked = (list: CodeOption[], code: string | null): PickerOption | null => {
    if (!code) return null;
    const found = list.find((o) => o.code === code);
    return found ? option(found) : { id: code, label: code };
  };

  return (
    <fieldset
      className="grid gap-3 rounded-sm border p-3 sm:col-span-2 sm:grid-cols-3 lg:col-span-6"
      data-tour="time-entry-ebilling"
      data-testid="ebilling-fields"
    >
      <legend className="px-1 text-xs font-semibold tracking-[0.06em]">
        {format(m.entrySection, { set: data.codeSet?.key ?? "" })}
      </legend>
      <p className="text-xs text-muted-foreground sm:col-span-3">{m.entryHelp}</p>
      {phases.length > 0 && (
        <Field id="te-ebilling-phase" label={m.entryPhase} error={errors["ebilling.phase"]}>
          <RecordPicker
            value={picked(phases, value.phase)}
            search={searchPhases}
            placeholder={m.searchCode}
            clearLabel={m.clearCode}
            onChange={(o) => {
              const phase = o?.id ?? null;
              const task = tasks.find((t) => t.code === value.task);
              onChange({ ...value, phase, task: task && phase && task.phase !== phase ? null : value.task });
            }}
          />
        </Field>
      )}
      <Field id="te-ebilling-task" label={m.entryTask} required={data.requiresTask} error={errors["ebilling.task"]}>
        <RecordPicker
          value={picked(tasks, value.task)}
          search={searchTasks}
          placeholder={m.searchCode}
          clearLabel={m.clearCode}
          onChange={(o) => {
            const task = tasks.find((t) => t.code === o?.id);
            onChange({ ...value, task: o?.id ?? null, phase: task?.phase ?? value.phase });
          }}
        />
      </Field>
      <Field
        id="te-ebilling-activity"
        label={m.entryActivity}
        required={data.requiresActivity}
        error={errors["ebilling.activity"]}
      >
        <RecordPicker
          value={picked(activities, value.activity)}
          search={searchActivities}
          placeholder={m.searchCode}
          clearLabel={m.clearCode}
          onChange={(o) => onChange({ ...value, activity: o?.id ?? null })}
        />
      </Field>
    </fieldset>
  );
}
