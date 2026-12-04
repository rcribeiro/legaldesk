import { useEffect, useId, useMemo, useRef, useState } from "react";
import { Link } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { defineMessages, intlLocaleFor } from "@/i18n/locale";
import { cn } from "@/lib/utils";

import {
  currencyOptions,
  exactCurrency,
  filterCurrencies,
  type CurrencyOption,
  type TenantCurrency,
} from "./currency-options";

const messages = defineMessages({
  "pt-BR": {
    noResults: "Nenhuma moeda ativa com esse código ou nome.",
    failed: "Não foi possível carregar as moedas. Tente de novo.",
    unavailable: "(indisponível)",
    clear: "Limpar moeda",
    activateMore: "Ativar outras moedas em Cotações e índices",
  },
  en: {
    noResults: "No active currency has that code or name.",
    failed: "The currencies could not be loaded. Try again.",
    unavailable: "(unavailable)",
    clear: "Clear currency",
    activateMore: "Activate more currencies in Exchange rates and indexes",
  },
  es: {
    noResults: "Ninguna moneda activa tiene ese código o nombre.",
    failed: "No se pudieron cargar las monedas. Inténtalo de nuevo.",
    unavailable: "(no disponible)",
    clear: "Borrar moneda",
    activateMore: "Activar otras monedas en Tipos de cambio e índices",
  },
});

/** Where a Tenant Admin activates currencies (Indicators' currencies tab). */
export const CURRENCIES_PAGE = "/indicators?tab=currencies";

// The Tenant's currencies, shared by every picker on the screen (tens of rows): one request per minute at most, so a
// currency activated in Indicators shows within a minute (and at once after a reload).
let cache: { at: number; load: Promise<TenantCurrency[]> } | null = null;
const CACHE_MS = 60_000;

function useTenantCurrencies() {
  const api = useApiClient();
  const [state, setState] = useState<{ status: "loading" | "ok" | "error"; data: TenantCurrency[] }>({
    status: "loading",
    data: [],
  });
  useEffect(() => {
    let current = true;
    if (!cache || Date.now() - cache.at > CACHE_MS) {
      const load = api.get<TenantCurrency[]>("/api/currencies").then((r) => {
        if (!r.ok) throw new Error(r.message);
        return r.data;
      });
      cache = { at: Date.now(), load };
      load.catch(() => {
        if (cache?.load === load) cache = null; // a failure is never cached
      });
    }
    cache.load.then(
      (data) => current && setState({ status: "ok", data }),
      () => current && setState({ status: "error", data: [] }),
    );
    return () => {
      current = false;
    };
  }, [api]);
  return state;
}

/**
 * Pick a Billing currency (billing-methods-m3b.md §3.5): a searchable list of the Tenant's active ISO 4217 currencies, shown as
 * "BRL — Real brasileiro" in the app's language. Type a code or part of a name; arrow keys move, Enter picks, Escape closes and
 * puts the chosen value back (WAI-ARIA combobox). The value the record holds always shows, even when no longer offered.
 * `optional` lets the field be emptied (an override that falls back to `placeholder`). Tenant Admins who manage Indicators get a
 * link to activate more. `id` goes on the input, so a `<Field>` label points at it.
 */
export function CurrencyPicker({
  id,
  value,
  onChange,
  optional,
  placeholder,
  disabled,
  className,
  required,
  "aria-invalid": invalid,
  "aria-describedby": describedBy,
  "aria-label": ariaLabel,
}: {
  id?: string;
  value: string;
  onChange: (code: string) => void;
  optional?: boolean;
  placeholder?: string;
  disabled?: boolean;
  className?: string;
  /** From `Field`: marks the box as required for screen readers and the help panel. */
  required?: boolean;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
  "aria-label"?: string;
}) {
  const { m, locale } = useI18n(messages);
  const { can } = useAccess();
  const currencies = useTenantCurrencies();
  const intl = intlLocaleFor(locale, navigator.languages ?? [navigator.language]);
  const held = value.trim().toUpperCase();
  const options = useMemo(() => currencyOptions(currencies.data, intl, [held]), [currencies.data, intl, held]);
  const selected = options.find((o) => o.code === held) ?? null;
  const selectedText = selected ? `${selected.label}${selected.unavailable ? ` ${m.unavailable}` : ""}` : held;

  const [open, setOpen] = useState(false);
  // What was typed since the field took focus; null shows the chosen value (and every option when the list opens).
  const [typed, setTyped] = useState<string | null>(null);
  const [active, setActive] = useState(-1);
  const listId = useId();
  const statusId = useId();
  const box = useRef<HTMLDivElement>(null);

  const shown = open ? filterCurrencies(options, typed ?? "") : [];
  // The record's own currency, no longer offered, shows at the end of the full list, marked and not choosable.
  const heldUnavailable = open && typed === null && selected?.unavailable ? selected : null;
  const listed = shown.length > 0 || heldUnavailable !== null;
  const canActivate = can("indicators.manage");

  const close = () => {
    setOpen(false);
    setTyped(null);
    setActive(-1);
  };
  const pick = (o: CurrencyOption) => {
    onChange(o.code);
    close();
  };
  const commitTyped = () => {
    // Leaving the field: an exact code or label typed picks it, an emptied optional field clears it, anything else is undone.
    if (typed !== null) {
      const exact = exactCurrency(options, typed);
      if (exact) onChange(exact.code);
      else if (optional && typed.trim() === "") onChange("");
    }
    close();
  };

  return (
    <div
      ref={box}
      className={cn("relative flex flex-col gap-1", className)}
      onBlur={(e) => {
        if (!box.current?.contains(e.relatedTarget as Node | null)) commitTyped();
      }}
    >
      <div className="flex items-center gap-1">
        <Input
          id={id}
          role="combobox"
          aria-expanded={open && listed}
          aria-controls={open && listed ? listId : undefined}
          aria-autocomplete="list"
          aria-activedescendant={active >= 0 && shown[active] ? `${listId}-${active}` : undefined}
          aria-invalid={invalid}
          aria-required={required || undefined}
          aria-describedby={[describedBy, open ? statusId : null].filter(Boolean).join(" ") || undefined}
          aria-label={ariaLabel}
          autoComplete="off"
          spellCheck={false}
          disabled={disabled}
          placeholder={placeholder}
          value={typed ?? selectedText}
          onFocus={(e) => e.currentTarget.select()}
          onClick={() => !disabled && setOpen(true)}
          onChange={(e) => {
            setTyped(e.target.value);
            setOpen(true);
            setActive(0);
          }}
          onKeyDown={(e) => {
            if (e.key === "ArrowDown") {
              e.preventDefault();
              if (!open) {
                setOpen(true);
                setActive(0);
              } else if (shown.length) setActive((a) => (a + 1) % shown.length);
            } else if (e.key === "ArrowUp" && open && shown.length) {
              e.preventDefault();
              setActive((a) => (a <= 0 ? shown.length - 1 : a - 1));
            } else if (e.key === "Enter" && open) {
              e.preventDefault();
              const target = shown[active] ?? exactCurrency(options, typed ?? "");
              if (target) pick(target);
              else if (optional && (typed ?? "").trim() === "") {
                onChange("");
                close();
              }
            } else if (e.key === "Escape" && open) {
              e.stopPropagation();
              close();
            }
          }}
        />
        {optional && held && !disabled && (
          <Button
            type="button"
            variant="ghost"
            size="icon"
            aria-label={m.clear}
            title={m.clear}
            onClick={() => {
              onChange("");
              close();
            }}
          >
            <Icon name="close" />
          </Button>
        )}
      </div>
      {open && (
        <div className="absolute top-full z-20 mt-1 w-full min-w-64 rounded-sm border bg-popover text-sm text-popover-foreground shadow-md">
          {listed && (
            <ul id={listId} role="listbox" aria-label={ariaLabel ?? placeholder} className="max-h-60 overflow-y-auto">
              {shown.map((o, i) => (
                <li
                  key={o.code}
                  id={`${listId}-${i}`}
                  role="option"
                  aria-selected={o.code === held}
                  className={cn(
                    "cursor-pointer px-3 py-1.5",
                    i === active && "bg-accent",
                    o.code === held && "font-semibold",
                  )}
                  onMouseEnter={() => setActive(i)}
                  // mousedown, not click: the input keeps focus, so its blur never undoes the choice first.
                  onMouseDown={(e) => {
                    e.preventDefault();
                    pick(o);
                  }}
                >
                  {o.label}
                </li>
              ))}
              {heldUnavailable && (
                <li
                  id={`${listId}-unavailable`}
                  role="option"
                  aria-selected
                  aria-disabled
                  className="px-3 py-1.5 font-semibold text-muted-foreground"
                >
                  {heldUnavailable.label} {m.unavailable}
                </li>
              )}
            </ul>
          )}
          <p
            id={statusId}
            role="status"
            className={cn("px-3 py-1.5 text-xs text-muted-foreground", shown.length > 0 && "sr-only")}
          >
            {currencies.status === "error"
              ? m.failed
              : currencies.status === "ok" && shown.length === 0
                ? m.noResults
                : ""}
          </p>
          {canActivate && (
            <Link
              to={CURRENCIES_PAGE}
              className="block border-t px-3 py-1.5 text-xs text-primary underline-offset-2 hover:underline"
            >
              {m.activateMore}
            </Link>
          )}
        </div>
      )}
    </div>
  );
}
