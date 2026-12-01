import { useMemo } from "react";

import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { intlLocaleFor } from "@/i18n/locale";
import { cn } from "@/lib/utils";

import { addDays, formatDecimalHours, formatDuration, weekStart } from "./duration";
import { timeEntryMessages } from "./messages";

/**
 * Previous week / this week / next week, then the seven days (Monday first) with each day's total; a day filters the
 * list. Below, the week's total and billable total. `days` and `totals` are null while loading. With `allDates`, the list
 * covers every date: the heading says so, the totals are the whole list's, and there are no day tiles.
 */
export function WeekNavigator({
  from,
  today,
  day,
  allDates = false,
  days,
  totals,
  showBillable,
  onWeek,
  onDay,
}: {
  from: string;
  today: string;
  day: string;
  allDates?: boolean;
  days: { date: string; minutes: number }[] | null;
  totals: { minutes: number; billableMinutes: number | null } | null;
  /** Whether the User sees the billable total (Tenant Setting, or a Profile that sees everyone's time). */
  showBillable: boolean;
  onWeek: (start: string) => void;
  onDay: (date: string) => void;
}) {
  const { m, format, date, locale } = useI18n(timeEntryMessages);
  const formats = useMemo(() => {
    const intl = intlLocaleFor(locale, navigator.languages ?? [navigator.language]);
    return {
      weekday: new Intl.DateTimeFormat(intl, { weekday: "short", timeZone: "UTC" }),
      dayMonth: new Intl.DateTimeFormat(intl, { day: "2-digit", month: "2-digit", timeZone: "UTC" }),
    };
  }, [locale]);
  const at = (iso: string) => new Date(`${iso}T00:00:00Z`);
  const thisWeek = weekStart(today);
  const to = addDays(from, 6);
  const dates = Array.from({ length: 7 }, (_, i) => addDays(from, i));
  const minutesOn = (iso: string) => days?.find((d) => d.date === iso)?.minutes ?? 0;

  return (
    <div className="flex flex-col gap-3" data-tour="week-navigator">
      <div className="flex flex-wrap items-center gap-2">
        <Button variant="outline" size="sm" aria-label={m.previousWeek} onClick={() => onWeek(addDays(from, -7))}>
          <Icon name="chevron_left" />
        </Button>
        <Button
          variant="outline"
          size="sm"
          aria-pressed={!allDates && from === thisWeek}
          onClick={() => onWeek(thisWeek)}
        >
          {m.thisWeek}
        </Button>
        <Button variant="outline" size="sm" aria-label={m.nextWeek} onClick={() => onWeek(addDays(from, 7))}>
          <Icon name="chevron_right" />
        </Button>
        <h2 className="text-sm font-semibold" aria-live="polite">
          {allDates ? m.allDates : format(m.weekOf, { from: date(from), to: date(to) })}
        </h2>
        <p className="ml-auto text-sm text-muted-foreground" aria-live="polite">
          {totals ? (
            <>
              {allDates ? m.allDatesTotal : m.weekTotal}{" "}
              <strong className="text-foreground tabular-nums">{formatDuration(totals.minutes)}</strong>{" "}
              <span className="tabular-nums" data-testid="week-decimal-hours">
                {format(m.decimalHours, {
                  value: formatDecimalHours(
                    totals.minutes,
                    intlLocaleFor(locale, navigator.languages ?? [navigator.language]),
                  ),
                })}
              </span>
              {showBillable && totals.billableMinutes !== null && (
                <>
                  {" "}
                  · {m.billableTotal}{" "}
                  <strong className="text-foreground tabular-nums" data-testid="billable-total">
                    {formatDuration(totals.billableMinutes)}
                  </strong>
                </>
              )}
            </>
          ) : (
            m.loading
          )}
        </p>
      </div>
      {!allDates && (
        <div className="grid grid-cols-4 gap-2 sm:grid-cols-7" role="group" aria-label={m.days}>
          {dates.map((iso) => {
            const minutes = minutesOn(iso);
            const label = `${formats.weekday.format(at(iso))} ${formats.dayMonth.format(at(iso))}`;
            return (
              <button
                key={iso}
                type="button"
                aria-pressed={day === iso}
                aria-current={iso === today ? "date" : undefined}
                aria-label={format(m.dayTile, { day: label, time: formatDuration(minutes) })}
                onClick={() => onDay(iso)}
                className={cn(
                  "flex flex-col items-center gap-0.5 rounded-lg border px-2 py-2 text-xs text-muted-foreground hover:bg-muted focus-visible:ring-[3px] focus-visible:ring-ring focus-visible:outline-none",
                  iso === today && "border-primary",
                  day === iso && "border-primary bg-muted font-semibold text-foreground",
                )}
              >
                <span className={cn("capitalize", iso === today && "font-semibold text-foreground")}>{label}</span>
                <span
                  className={cn(
                    "text-base font-semibold tabular-nums",
                    minutes ? "text-[var(--ds-foreground-brand)]" : "text-muted-foreground",
                  )}
                >
                  {days ? formatDuration(minutes) : "…"}
                </span>
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
}
