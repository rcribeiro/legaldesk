import { type ComponentProps, useState } from "react";

import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

import { Input } from "./form";
import { monthText, parseMonth } from "./month-text";

const messages = defineMessages({
  "pt-BR": { placeholder: "mm/aaaa" },
  en: { placeholder: "mm/yyyy" },
  es: { placeholder: "mm/aaaa" },
});

type Props = Omit<ComponentProps<"input">, "type" | "value" | "defaultValue" | "onChange" | "min" | "max"> & {
  /** The first month allowed (yyyy-MM): an earlier one typed becomes this one, as the browser's picker did. */
  min?: string;
  /** The ISO month (yyyy-MM), or "" for none. */
  value?: string;
  defaultValue?: string;
  /** Called with the ISO month, "" when cleared, or the text as typed when it is not a month (the save then reports it). */
  onChange?: (e: { target: { value: string } }) => void;
};

/**
 * A month field in the User's language. The browser's own month picker writes the month in the browser's language
 * ("December 2026" on a Portuguese screen), so this is a text field: typed as mm/aaaa (an ISO 2026-12 is read too), with
 * the month's name in the User's language beside it once it is a month. Drop-in for `<Input type="month">`.
 */
export function MonthInput({ value, defaultValue, onChange, min, className, ...props }: Props) {
  const { m, locale } = useI18n(messages);
  const [text, setText] = useState(() => monthText(value ?? defaultValue ?? ""));
  const parsed = parseMonth(text);
  const iso = parsed && min && parsed < min ? min : parsed;

  // A value changed from outside (a reset, another row) shows; the text being typed for the same month stays as typed.
  const [shown, setShown] = useState(value);
  if (value !== shown) {
    setShown(value);
    if (value !== undefined && value !== (parseMonth(text) ?? text.trim())) setText(monthText(value));
  }

  const name = iso
    ? new Intl.DateTimeFormat(locale, { month: "long", year: "numeric", timeZone: "UTC" }).format(
        new Date(`${iso}-01T00:00:00Z`),
      )
    : null;
  return (
    <span className="flex items-center gap-2">
      <Input
        {...props}
        type="text"
        autoComplete="off"
        placeholder={props.placeholder ?? m.placeholder}
        className={className ?? "w-28"}
        value={text}
        onChange={(e) => {
          setText(e.target.value);
          const typed = e.target.value.trim();
          const month = parseMonth(typed);
          onChange?.({ target: { value: month && min && month < min ? min : (month ?? typed) } });
        }}
        onBlur={(e) => {
          if (iso) setText(monthText(iso));
          props.onBlur?.(e);
        }}
      />
      {name && (
        <span className="text-xs whitespace-nowrap text-muted-foreground" aria-hidden="true">
          {name}
        </span>
      )}
    </span>
  );
}
