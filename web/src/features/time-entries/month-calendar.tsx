import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { addDays, formatDuration } from "./duration";
import { band } from "./month-band";
import { monthMessages } from "./month-messages";

type MonthDay = {
  day: string;
  minutes: number;
  expectedMinutes: number;
  pending: number;
  approved: number;
  rejected: number;
  holiday: string | null;
};

const BAR: Record<"low" | "partial" | "full" | "over", string> = {
  low: "bg-destructive",
  partial: "bg-warning",
  full: "bg-success",
  over: "bg-primary",
};

/**
 * The Month Calendar (docs/specs/timesheet-productivity.md §3.7): each day's recorded time against its Hours Target (a bar in
 * four bands, with the percentage in text), the day's approval as an icon (never colour alone, WCAG 1.4.1) and the holiday's
 * name. Clicking a day opens the Timesheet on that day.
 */
export function MonthCalendar({
  professionalId,
  month,
  onMonth,
  onDay,
}: {
  professionalId: string;
  /** The month's first day, yyyy-MM-01. */
  month: string;
  onMonth: (first: string) => void;
  onDay: (day: string) => void;
}) {
  const { m, format, date, locale } = useI18n(monthMessages);
  const data = useApi<{ days: MonthDay[] }>(
    `/api/time-entries/month?professionalId=${professionalId}&month=${month.slice(0, 7)}`,
  );
  const first = new Date(`${month}T00:00:00Z`);
  const lead = (first.getUTCDay() + 6) % 7; // blank cells before the 1st (weeks start on Monday)
  const shift = (months: number) => {
    const d = new Date(first);
    d.setUTCMonth(d.getUTCMonth() + months);
    // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
    onMonth(d.toISOString().slice(0, 10));
  };
  const title = new Intl.DateTimeFormat(locale, { month: "long", year: "numeric", timeZone: "UTC" }).format(first);
  const weekdays = Array.from({ length: 7 }, (_, i) =>
    new Intl.DateTimeFormat(locale, { weekday: "short", timeZone: "UTC" }).format(
      new Date(`${addDays("2024-01-01", i)}T00:00:00Z`),
    ),
  );
  const days = data.status === "ok" ? data.data.days : [];

  return (
    <section className="flex flex-col gap-3" aria-labelledby="month-title" data-tour="month-calendar">
      <div className="flex items-center gap-2">
        <Button variant="ghost" size="icon" aria-label={m.previous} title={m.previous} onClick={() => shift(-1)}>
          <Icon name="chevron_left" />
        </Button>
        <h2 id="month-title" className="text-base font-semibold capitalize">
          {title}
        </h2>
        <Button variant="ghost" size="icon" aria-label={m.next} title={m.next} onClick={() => shift(1)}>
          <Icon name="chevron_right" />
        </Button>
      </div>
      <ol className="grid grid-cols-7 gap-1 text-sm" aria-label={title}>
        {weekdays.map((w) => (
          <li key={w} aria-hidden="true" className="text-center text-xs text-muted-foreground uppercase">
            {w}
          </li>
        ))}
        {Array.from({ length: lead }, (_, i) => (
          <li key={`blank-${i}`} aria-hidden="true" />
        ))}
        {days.map((d) => {
          const b = band(d.minutes, d.expectedMinutes);
          const share = d.expectedMinutes > 0 ? Math.round((d.minutes / d.expectedMinutes) * 100) : null;
          const approval = d.rejected > 0 ? "rejected" : d.pending > 0 ? "pending" : d.approved > 0 ? "approved" : null;
          const label = [
            date(d.day),
            d.holiday ?? "",
            formatDuration(d.minutes),
            share !== null
              ? format(m.ofTarget, { share: String(share), target: formatDuration(d.expectedMinutes) })
              : "",
            approval ? m[approval] : "",
          ]
            .filter(Boolean)
            .join(", ");
          return (
            <li key={d.day}>
              <button
                type="button"
                aria-label={label}
                title={label}
                onClick={() => onDay(d.day)}
                className="flex h-20 w-full flex-col rounded-md border p-1 text-left hover:bg-muted focus-visible:ring-[3px] focus-visible:ring-ring focus-visible:outline-none"
              >
                <span className="flex items-center justify-between text-xs">
                  <span className="font-semibold">{Number(d.day.slice(8))}</span>
                  {approval === "approved" && <Icon name="check_circle" size="sm" className="text-success" />}
                  {approval === "rejected" && <Icon name="cancel" size="sm" className="text-destructive" />}
                  {approval === "pending" && <Icon name="schedule" size="sm" className="text-muted-foreground" />}
                </span>
                {d.holiday && <span className="truncate text-xs text-muted-foreground">{d.holiday}</span>}
                <span className="mt-auto tabular-nums">{d.minutes ? formatDuration(d.minutes) : ""}</span>
                {b && (
                  <span className="mt-0.5 h-1.5 w-full rounded-full bg-muted" aria-hidden="true">
                    <span
                      className={`block h-1.5 rounded-full ${BAR[b]}`}
                      style={{ width: `${Math.min(100, share!)}%` }}
                    />
                  </span>
                )}
              </button>
            </li>
          );
        })}
      </ol>
      <p className="text-xs text-muted-foreground">{m.legend}</p>
    </section>
  );
}
