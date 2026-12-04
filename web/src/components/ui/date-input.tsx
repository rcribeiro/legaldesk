import { Popover } from "radix-ui";
import { type ComponentProps, type KeyboardEvent, useEffect, useId, useMemo, useRef, useState } from "react";

import { useI18n } from "@/i18n/i18n";
import { defineMessages, intlLocaleFor } from "@/i18n/locale";
import { cn } from "@/lib/utils";

import { Button } from "./button";
import { calendarMove, clampDate, dateOrder, dateText, daysIn, parseDate, shiftDate, weekStart } from "./date-text";
import { Input } from "./form";
import { Icon } from "./icon";

const messages = defineMessages({
  "pt-BR": {
    dmy: "dd/mm/aaaa",
    mdy: "mm/dd/aaaa",
    invalid: "Data inválida: digite no formato {pattern}.",
    before: "Escolha uma data a partir de {date}.",
    after: "Escolha uma data até {date}.",
    openCalendar: "Escolher no calendário",
    calendar: "Calendário",
    previousMonth: "Mês anterior",
    nextMonth: "Próximo mês",
  },
  en: {
    dmy: "dd/mm/yyyy",
    mdy: "mm/dd/yyyy",
    invalid: "Invalid date: type it as {pattern}.",
    before: "Choose a date on or after {date}.",
    after: "Choose a date on or before {date}.",
    openCalendar: "Choose from calendar",
    calendar: "Calendar",
    previousMonth: "Previous month",
    nextMonth: "Next month",
  },
  es: {
    dmy: "dd/mm/aaaa",
    mdy: "mm/dd/aaaa",
    invalid: "Fecha no válida: escríbela como {pattern}.",
    before: "Elige una fecha a partir del {date}.",
    after: "Elige una fecha hasta el {date}.",
    openCalendar: "Elegir en el calendario",
    calendar: "Calendario",
    previousMonth: "Mes anterior",
    nextMonth: "Mes siguiente",
  },
});

type Props = Omit<ComponentProps<"input">, "type" | "value" | "defaultValue" | "onChange" | "min" | "max"> & {
  /** The ISO date (yyyy-MM-dd), or "" for none. */
  value?: string;
  defaultValue?: string;
  /** The first and last ISO dates allowed: one outside is kept and reported, as the browser's own field did. */
  min?: string;
  max?: string;
  /** Called with the ISO date, or "" while the text is not a whole date (as the browser's own date field). */
  onChange?: (e: { target: { value: string } }) => void;
};

/**
 * A date field in the User's language. The browser's own date field writes the date in the browser's language (mm/dd/yyyy on
 * a US-English browser while the app speaks Portuguese), so this is a text field typed as the language writes dates
 * (dd/mm/aaaa in pt-BR and es, mm/dd/yyyy in en; an ISO 2026-12-31 is read too) with a calendar beside it. Drop-in for
 * `<Input type="date">`: the value stays ISO.
 */
export function DateInput({
  value,
  defaultValue,
  onChange,
  min,
  max,
  className,
  disabled,
  readOnly,
  onBlur,
  ...props
}: Props) {
  const { m, format, locale, date } = useI18n(messages);
  const intl = intlLocaleFor(locale, navigator.languages ?? [navigator.language]);
  const order = dateOrder(intl);
  const pattern = m[order];
  const [text, setText] = useState(() => dateText(value ?? defaultValue ?? "", order));
  const [touched, setTouched] = useState(false);
  const [open, setOpen] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);
  // Choosing a day returns the focus to the text field; Escape (or a click outside) to the calendar button.
  const picked = useRef(false);
  const messageId = useId();
  const parsed = parseDate(text, order);

  // A value changed from outside (a reset, another row) shows; the text being typed for the same date stays as typed.
  const [shown, setShown] = useState(value);
  if (value !== shown) {
    setShown(value);
    if (value !== undefined && value !== (parsed ?? "")) setText(dateText(value, order));
  }
  // The language changed: the date is written in the new order.
  const [shownOrder, setShownOrder] = useState(order);
  if (order !== shownOrder) {
    setShownOrder(order);
    if (parsed) setText(dateText(parsed, order));
  }

  const invalid = !!text.trim() && !parsed;
  // A date that isn't one is said under the field once the User leaves it; a date out of range is the page's to explain (it
  // knows why), as with the browser's own field: here it only blocks a native form submit and greys out in the calendar.
  // When the wrapping Field already shows an error (it sets aria-invalid), that one message is the only alert.
  const problem = invalid && touched && !props["aria-invalid"] ? format(m.invalid, { pattern }) : null;
  const validity = invalid
    ? format(m.invalid, { pattern })
    : parsed && min && parsed < min
      ? format(m.before, { date: date(min) })
      : parsed && max && parsed > max
        ? format(m.after, { date: date(max) })
        : "";

  useEffect(() => {
    inputRef.current?.setCustomValidity(validity);
  }, [validity]);

  const emit = (next: string) => {
    if (next !== (parseDate(text, order) ?? "")) onChange?.({ target: { value: next } });
  };

  const describedBy = [props["aria-describedby"], problem ? messageId : null].filter(Boolean).join(" ") || undefined;
  return (
    <span className={cn("relative flex flex-col gap-1", className ?? "w-full")}>
      <span className="relative flex items-center">
        <Input
          {...props}
          ref={inputRef}
          type="text"
          inputMode="numeric"
          autoComplete="off"
          disabled={disabled}
          readOnly={readOnly}
          placeholder={props.placeholder ?? pattern}
          className="w-full pr-9"
          value={text}
          aria-invalid={props["aria-invalid"] || !!problem || undefined}
          aria-describedby={describedBy}
          onChange={(e) => {
            const next = parseDate(e.target.value, order) ?? "";
            const before = parsed ?? "";
            setText(e.target.value);
            setTouched(false);
            if (next !== before) onChange?.({ target: { value: next } });
          }}
          onBlur={(e) => {
            setTouched(true);
            if (parsed) setText(dateText(parsed, order));
            onBlur?.(e);
          }}
        />
        {!disabled && !readOnly && (
          // The WAI-ARIA date picker dialog: modal, focus trapped inside, Escape closes it.
          <Popover.Root open={open} onOpenChange={setOpen} modal>
            <Popover.Trigger asChild>
              <Button
                type="button"
                variant="ghost"
                size="icon"
                className="absolute right-0 size-[34px] text-muted-foreground"
                aria-label={m.openCalendar}
                title={m.openCalendar}
              >
                <Icon name="calendar_today" />
              </Button>
            </Popover.Trigger>
            <Popover.Portal>
              <Popover.Content
                align="end"
                sideOffset={4}
                aria-label={m.calendar}
                className="z-50 rounded-md border bg-popover p-3 text-sm text-popover-foreground shadow-[var(--ds-elevation-sm)]"
                onOpenAutoFocus={(e) => e.preventDefault()} // the grid focuses its day
                onCloseAutoFocus={(e) => {
                  if (!picked.current) return; // back to the calendar button
                  picked.current = false;
                  e.preventDefault();
                  inputRef.current?.focus();
                }}
              >
                {open && (
                  <CalendarGrid
                    intl={intl}
                    selected={parsed}
                    min={min}
                    max={max}
                    labels={m}
                    onPick={(iso) => {
                      picked.current = true;
                      setText(dateText(iso, order));
                      setTouched(true);
                      emit(iso);
                      setOpen(false);
                    }}
                  />
                )}
              </Popover.Content>
            </Popover.Portal>
          </Popover.Root>
        )}
      </span>
      {problem && (
        <span id={messageId} role="alert" className="text-xs text-destructive">
          {problem}
        </span>
      )}
    </span>
  );
}

function todayIso(): string {
  const now = new Date();
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(now.getDate()).padStart(2, "0")}`;
}

/** The calendar's labels in the User's language (`CalendarGrid` takes them), and the locale its weeks and names follow. */
export function useCalendarLabels() {
  const { m, locale } = useI18n(messages);
  return { labels: m, intl: intlLocaleFor(locale, navigator.languages ?? [navigator.language]) };
}

/**
 * A month of days to pick from (the WAI-ARIA date picker grid: arrows a day or a week, Page Up/Down a month, Home/End the week).
 * `start`: the day it opens on when none is selected (today otherwise). `autoFocus={false}`: the day takes the focus only when the
 * keyboard moves into the grid (a data grid's day editor keeps typing in its text field).
 */
export function CalendarGrid({
  intl,
  selected,
  start,
  min,
  max,
  labels,
  onPick,
  autoFocus = true,
}: {
  intl: string;
  selected: string | null;
  start?: string;
  min?: string;
  max?: string;
  labels: { calendar: string; previousMonth: string; nextMonth: string };
  onPick: (iso: string) => void;
  autoFocus?: boolean;
}) {
  const today = todayIso();
  // The one tab stop is always a day that can be chosen: a typed day in a closed period opens on the first one allowed.
  const [focus, setFocus] = useState(() => clampDate(selected ?? start ?? today, min, max));
  const gridRef = useRef<HTMLTableElement>(null);
  const moved = useRef(autoFocus);
  const [year, month] = focus.split("-").map(Number) as [number, number];
  // From the same locale as the typed order: Sunday in en-US and pt-BR, Monday in en-GB and es-AR.
  const firstDay = weekStart(intl);

  const names = useMemo(() => {
    const long = new Intl.DateTimeFormat(intl, { weekday: "long", timeZone: "UTC" });
    const narrow = new Intl.DateTimeFormat(intl, { weekday: "narrow", timeZone: "UTC" });
    // 2026-01-04 is a Sunday.
    return Array.from({ length: 7 }, (_, i) => {
      const day = new Date(Date.UTC(2026, 0, 4 + ((i + firstDay) % 7)));
      return { long: long.format(day), narrow: narrow.format(day) };
    });
  }, [intl, firstDay]);
  const title = new Intl.DateTimeFormat(intl, { month: "long", year: "numeric", timeZone: "UTC" }).format(
    new Date(Date.UTC(year, month - 1, 1)),
  );
  const dayName = new Intl.DateTimeFormat(intl, { dateStyle: "full", timeZone: "UTC" });

  const first = `${year}-${String(month).padStart(2, "0")}-01`;
  const lead = (new Date(Date.UTC(year, month - 1, 1)).getUTCDay() - firstDay + 7) % 7;
  const cells: (string | null)[] = [
    ...Array<null>(lead).fill(null),
    ...Array.from({ length: daysIn(year, month) }, (_, i) => shiftDate(first, { days: i })),
  ];
  while (cells.length % 7) cells.push(null);
  const weeks = Array.from({ length: cells.length / 7 }, (_, w) => cells.slice(w * 7, w * 7 + 7));
  const outside = (iso: string) => (!!min && iso < min) || (!!max && iso > max);

  // The day takes the focus when the calendar opens and when the keyboard moves it (not when a month button is clicked).
  useEffect(() => {
    if (moved.current) gridRef.current?.querySelector<HTMLButtonElement>(`[data-day="${focus}"]`)?.focus();
    moved.current = false;
  }, [focus]);

  const onKeyDown = (e: KeyboardEvent) => {
    const next = calendarMove(focus, e.key, firstDay, min, max);
    if (next === null) return;
    e.preventDefault();
    moved.current = true;
    if (next === focus) gridRef.current?.querySelector<HTMLButtonElement>(`[data-day="${focus}"]`)?.focus();
    else setFocus(next);
  };
  // The month buttons stop where no day can be chosen.
  const noEarlier = !!min && first <= min;
  const noLater = !!max && shiftDate(first, { months: 1 }) > max;

  return (
    <div className="flex flex-col gap-2" role="group" aria-label={labels.calendar}>
      <div className="flex items-center justify-between gap-2">
        <Button
          type="button"
          variant="ghost"
          size="icon"
          aria-label={labels.previousMonth}
          disabled={noEarlier}
          onClick={() => setFocus(clampDate(shiftDate(focus, { months: -1 }), min, max))}
        >
          <Icon name="chevron_left" />
        </Button>
        <span className="font-semibold capitalize" aria-live="polite">
          {title}
        </span>
        <Button
          type="button"
          variant="ghost"
          size="icon"
          aria-label={labels.nextMonth}
          disabled={noLater}
          onClick={() => setFocus(clampDate(shiftDate(focus, { months: 1 }), min, max))}
        >
          <Icon name="chevron_right" />
        </Button>
      </div>
      <table ref={gridRef} className="border-collapse text-center" onKeyDown={onKeyDown}>
        <thead>
          <tr>
            {names.map((n) => (
              <th key={n.long} scope="col" abbr={n.long} className="size-8 text-xs font-normal text-muted-foreground">
                {n.narrow}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {weeks.map((week, w) => (
            <tr key={w}>
              {week.map((iso, d) =>
                iso ? (
                  <td key={iso} className="p-0">
                    <button
                      type="button"
                      data-day={iso}
                      tabIndex={iso === focus ? 0 : -1}
                      disabled={outside(iso)}
                      aria-label={dayName.format(new Date(`${iso}T00:00:00Z`))}
                      aria-pressed={iso === selected}
                      aria-current={iso === today ? "date" : undefined}
                      onClick={() => onPick(iso)}
                      className={cn(
                        "size-8 rounded-sm tabular-nums outline-none hover:bg-accent focus-visible:ring-[3px] focus-visible:ring-ring disabled:pointer-events-none disabled:opacity-40",
                        iso === today && "font-bold underline",
                        iso === selected && "bg-primary text-primary-foreground hover:bg-primary-hover",
                      )}
                    >
                      {Number(iso.slice(8))}
                    </button>
                  </td>
                ) : (
                  <td key={`${w}-${d}`} />
                ),
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
