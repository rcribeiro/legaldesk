import { useState } from "react";

import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";
import { usePreferences } from "@/shell/preferences-context";

import { reminderMessages } from "./reminder-messages";

/** User Preferences the Missing Time Reminders job reads (docs/specs/timesheet-productivity.md §3.3). */
const ENABLED = "time-entries.reminder";
const TIME = "time-entries.reminder-time";
const TODAY = "time-entries.reminder-today";
const DIGEST = "time-entries.team-digest";
const HH_MM = /^([01]\d|2[0-3]):[0-5]\d$/;

/** Preferências › Notificações, "Lembrete de horas": on or off, the time, today included, and the Leader digest's frequency. */
export function ReminderPreferences() {
  const { m } = useI18n(reminderMessages);
  const preferences = usePreferences();
  const stored = preferences.values[TIME] ?? "17:30";
  const [time, setTime] = useState<string | null>(null);
  const shownTime = time ?? stored;

  return (
    <section
      aria-labelledby="reminder-preferences-heading"
      data-tour="reminder-preferences"
      className="flex max-w-xl flex-col gap-3 rounded-lg border bg-card p-4"
    >
      <h2 id="reminder-preferences-heading" className="text-base font-semibold">
        {m.sectionTitle}
      </h2>
      <p className="text-sm text-muted-foreground">{m.sectionIntro}</p>
      <label className="flex items-center gap-2 text-sm">
        <Checkbox
          checked={preferences.values[ENABLED] !== "false"}
          onChange={(e) => preferences.set(ENABLED, e.target.checked ? null : "false")}
        />
        {m.enabled}
      </label>
      <Field id="reminder-time" label={m.time} help={m.timeHelp}>
        <Input
          type="time"
          min="06:00"
          max="23:00"
          value={shownTime}
          onChange={(e) => setTime(e.target.value)}
          onBlur={() => {
            if (HH_MM.test(shownTime) && shownTime >= "06:00" && shownTime <= "23:00" && shownTime !== stored)
              preferences.set(TIME, shownTime);
            setTime(null);
          }}
        />
      </Field>
      <label className="flex items-center gap-2 text-sm">
        <Checkbox
          checked={preferences.values[TODAY] === "true"}
          onChange={(e) => preferences.set(TODAY, e.target.checked ? "true" : null)}
        />
        {m.includeToday}
      </label>
      <Field id="reminder-digest" label={m.digest} help={m.digestHelp}>
        <Select
          value={preferences.values[DIGEST] ?? "daily"}
          onChange={(e) => preferences.set(DIGEST, e.target.value === "daily" ? null : e.target.value)}
        >
          <option value="daily">{m.daily}</option>
          <option value="weekly">{m.weekly}</option>
          <option value="off">{m.off}</option>
        </Select>
      </Field>
    </section>
  );
}
