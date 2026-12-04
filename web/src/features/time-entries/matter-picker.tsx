import { useEffect, useId, useMemo, useRef, useState, type KeyboardEvent, type Ref } from "react";

import { useApiClient } from "@/api/http";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { matterCode, matterLabel, type PickedMatter } from "./api";
import { looksLikeCourtNumber } from "./matter-lookup";
import { matterPickerMessages } from "./matter-picker-messages";
import { timeEntryMessages } from "./messages";

/** A Matter as the lookup endpoints return it (docs/specs/matter-search.md). */
export type LookupMatter = PickedMatter & {
  exactCode?: boolean;
  favorite?: boolean;
  /** Why it can't take this entry: "time-entries-blocked" or "closed"; listed but disabled. */
  unavailable?: string | null;
};

type LookupClient = { id: string; code: string; name: string };

type LookupResponse = {
  recent?: LookupMatter[];
  favorites?: LookupMatter[];
  mine?: LookupMatter[];
  items: LookupMatter[];
  more: boolean;
  client: LookupClient | null;
  clients: LookupClient[];
  clientCount: number;
  favoritesAllowed?: boolean;
};

/** The time-entry context of the picker: whose Recent and Favourites, and the day the entry is for. */
export type TimeLookup = { professionalId?: string; workedOn?: string };

type Row =
  | { kind: "heading"; key: string; label: string }
  | { kind: "matter"; key: string; matter: LookupMatter }
  | { kind: "client"; key: string; client: LookupClient };

const DEBOUNCE_MS = 200;
const PAGE = 20;

/**
 * The Matter picker: one box that understands a Matter code (1023/7, any separator), a client code and a separator (1023/,
 * which narrows to that Client with a chip), a CNPJ or CPF, or words of the Matter or its Client. With `forTime`, the empty
 * box shows the Professional's Recentes, Favoritos and Meus casos, rows can be starred, and Matters that can't take an
 * entry on the day are listed disabled with the reason. A WAI-ARIA combobox; receives `id` and the aria attributes from
 * `Field`.
 */
export function MatterPicker({
  id,
  value,
  onChange,
  inputRef,
  clientId,
  forTime,
  required,
  "aria-invalid": invalid,
  "aria-describedby": describedBy,
}: {
  id?: string;
  value: PickedMatter | null;
  onChange: (matter: PickedMatter | null) => void;
  inputRef?: Ref<HTMLInputElement>;
  /** Only this Client's Matters (e.g. the Vacation Matter of the Complementary Time Client); the chip can't be removed. */
  clientId?: string;
  /** Picking a Matter for a time entry: Recent and Favourites of this Professional, eligibility on this day. */
  forTime?: TimeLookup;
  /** From `Field`: marks the search box as required for screen readers and the help panel. */
  required?: boolean;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) {
  const api = useApiClient();
  const { m: tm } = useI18n(timeEntryMessages);
  const { m, format, date, count } = useI18n(matterPickerMessages);
  const listId = useId();
  const [text, setText] = useState("");
  const [open, setOpen] = useState(false);
  const [chip, setChip] = useState<LookupClient | null>(null);
  const [limit, setLimit] = useState(PAGE);
  const [active, setActive] = useState(-1);
  const [result, setResult] = useState<{ key: string; data: LookupResponse } | null>(null);
  const [favoriteError, setFavoriteError] = useState<string | null>(null);
  const [favoriteOverrides, setFavoriteOverrides] = useState<Record<string, boolean>>({});
  // Bumped after a star changes in the empty box, so Favoritos is read again.
  const [refresh, setRefresh] = useState(0);
  const containerRef = useRef<HTMLDivElement>(null);

  const query = text.trim();
  const narrowTo = clientId ?? chip?.id;
  const professionalId = forTime?.professionalId;
  const workedOn = forTime?.workedOn;
  const timeMode = !!forTime;
  const wants = open && !value && (query.length >= 2 || !!narrowTo || (timeMode && query.length === 0));
  const requestKey = JSON.stringify([query, narrowTo, limit, professionalId, workedOn, refresh]);

  useEffect(() => {
    if (!wants) return;
    const controller = new AbortController();
    const params = new URLSearchParams();
    if (query) params.set("q", query);
    if (narrowTo) params.set("clientId", narrowTo);
    if (narrowTo && !query) params.set("limit", String(limit));
    if (timeMode && professionalId) params.set("professionalId", professionalId);
    if (timeMode && workedOn) params.set("workedOn", workedOn);
    const path = timeMode ? "/api/time-entries/matter-lookup" : "/api/matters/lookup";
    const timer = setTimeout(
      () => {
        void api.get<LookupResponse>(`${path}?${params}`, controller.signal).then((r) => {
          // An answer to an older query is ignored (a newer keystroke aborted it or changed the key).
          if (!r.ok || controller.signal.aborted) return;
          if (r.data.client && !clientId) {
            setChip(r.data.client);
            setText("");
            setLimit(PAGE);
          }
          setResult({ key: requestKey, data: r.data });
          setActive(-1);
        });
      },
      query.length === 0 ? 0 : DEBOUNCE_MS,
    );
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [api, wants, query, narrowTo, limit, timeMode, professionalId, workedOn, clientId, requestKey]);

  const current = wants && result?.key === requestKey ? result.data : null;
  const isFavorite = (x: LookupMatter) => favoriteOverrides[x.id] ?? !!x.favorite;
  const groupsMode = timeMode && query.length === 0 && !narrowTo;

  const rows = useMemo<Row[]>(() => {
    if (!current) return [];
    const list: Row[] = [];
    if (groupsMode) {
      const groups: [string, LookupMatter[] | undefined][] = [
        ["recent", current.recent],
        ["favorites", current.favorites],
        ["mine", current.mine],
      ];
      for (const [key, items] of groups) {
        if (!items?.length) continue;
        list.push({ kind: "heading", key: `h-${key}`, label: m[key as "recent" | "favorites" | "mine"] });
        for (const x of items) list.push({ kind: "matter", key: `${key}-${x.id}`, matter: x });
      }
      return list;
    }
    for (const x of current.items) list.push({ kind: "matter", key: `i-${x.id}`, matter: x });
    if (current.clients.length > 0) {
      list.push({
        kind: "heading",
        key: "h-clients",
        label:
          current.clientCount === 1 ? m.clientsFoundOne : format(m.clientsFound, { count: count(current.clientCount) }),
      });
      for (const c of current.clients) list.push({ kind: "client", key: `c-${c.id}`, client: c });
    }
    return list;
  }, [current, groupsMode, m, format, count]);

  const selectable = rows.flatMap((r, i) =>
    (r.kind === "matter" && !r.matter.unavailable) || r.kind === "client" ? [i] : [],
  );
  const matterCount = rows.filter((r) => r.kind === "matter").length;

  function close() {
    setOpen(false);
    setActive(-1);
  }

  function pick(row: Row) {
    if (row.kind === "client") {
      setChip(row.client);
      setText("");
      setLimit(PAGE);
      return;
    }
    if (row.kind !== "matter" || row.matter.unavailable) return;
    const x = row.matter;
    setText("");
    close();
    onChange({
      id: x.id,
      code: x.code,
      number: x.number,
      title: x.title,
      clientId: x.clientId,
      clientCode: x.clientCode,
      clientName: x.clientName,
      closed: x.closed,
      closedOn: x.closedOn,
      timeEntriesBlocked: x.timeEntriesBlocked,
    });
  }

  async function toggleFavorite(x: LookupMatter) {
    if (!professionalId) return;
    const next = !isFavorite(x);
    const path = `/api/professionals/${professionalId}/favorite-matters/${x.id}`;
    const r = next ? await api.put(path, {}) : await api.del(path);
    if (r.ok) {
      setFavoriteOverrides((o) => ({ ...o, [x.id]: next }));
      setFavoriteError(null);
      if (groupsMode) setRefresh((n) => n + 1);
    } else {
      setFavoriteError(format(m.favoriteFailed, { message: r.message }));
    }
  }

  function onKeyDown(e: KeyboardEvent<HTMLInputElement>) {
    if (e.key === "ArrowDown" || e.key === "ArrowUp") {
      e.preventDefault();
      setOpen(true);
      if (!selectable.length) return;
      const at = selectable.indexOf(active);
      const next = e.key === "ArrowDown" ? Math.min(selectable.length - 1, at + 1) : Math.max(0, at - 1);
      setActive(selectable[next] ?? -1);
    } else if (e.key === "Enter") {
      const row = rows[active];
      if (open && row) {
        e.preventDefault();
        pick(row);
      }
    } else if (e.key === "Escape") {
      if (open) {
        e.preventDefault();
        close();
      }
    } else if (e.key === "Backspace" && text === "" && chip && !clientId) {
      setChip(null);
    }
  }

  if (value) {
    return (
      <div className="relative">
        <Input
          id={id}
          ref={inputRef}
          readOnly
          value={`${matterLabel(value)} — ${value.clientName}`}
          aria-invalid={invalid}
          aria-required={required || undefined}
          aria-describedby={describedBy}
          className="pr-9"
        />
        <button
          type="button"
          aria-label={tm.changeMatter}
          className="absolute top-1/2 right-2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
          onClick={() => onChange(null)}
        >
          <Icon name="close" size="sm" />
        </button>
      </div>
    );
  }

  const showList = open && rows.length > 0;
  const nothing =
    open && current && rows.length === 0 && (query.length >= 2 || !!narrowTo)
      ? narrowTo && !query
        ? m.noneForClient
        : format(m.none, { text: query })
      : null;
  const canShowMore = !!narrowTo && !query && !!current && current.items.length >= limit && limit < 100;
  const chipClient = chip ?? null;

  return (
    <div
      ref={containerRef}
      className="relative flex flex-col gap-1"
      data-tour="matter-picker"
      onBlur={(e) => {
        if (!containerRef.current?.contains(e.relatedTarget as Node | null)) close();
      }}
    >
      <div className="flex items-center gap-1 rounded-sm">
        {chipClient && !clientId && (
          <span className="inline-flex shrink-0 items-center gap-1 rounded-sm bg-secondary px-2 py-1 text-xs text-secondary-foreground">
            {format(m.clientChip, { client: `${chipClient.code} – ${chipClient.name}` })}
            <button
              type="button"
              aria-label={m.removeClient}
              className="text-muted-foreground hover:text-foreground"
              onClick={() => {
                setChip(null);
                setLimit(PAGE);
              }}
            >
              <Icon name="close" size="sm" />
            </button>
          </span>
        )}
        <Input
          id={id}
          ref={inputRef}
          type="search"
          role="combobox"
          autoComplete="off"
          placeholder={m.placeholder}
          value={text}
          aria-invalid={invalid}
          aria-required={required || undefined}
          aria-describedby={describedBy}
          aria-expanded={showList}
          aria-controls={listId}
          aria-autocomplete="list"
          aria-activedescendant={active >= 0 && rows[active] ? `${listId}-${active}` : undefined}
          onFocus={() => setOpen(true)}
          onChange={(e) => {
            setText(e.target.value);
            setOpen(true);
            setLimit(PAGE);
          }}
          onKeyDown={onKeyDown}
        />
      </div>
      <ul
        id={listId}
        role="listbox"
        aria-label={tm.matter}
        hidden={!showList}
        className="max-h-80 overflow-y-auto rounded-sm border bg-card text-sm shadow-sm"
      >
        {rows.map((row, i) => {
          if (row.kind === "heading") {
            return (
              <li
                key={row.key}
                role="presentation"
                className="px-3 pt-2 pb-1 text-xs font-medium text-muted-foreground"
              >
                {row.label}
              </li>
            );
          }
          const isActive = i === active;
          if (row.kind === "client") {
            return (
              <li
                key={row.key}
                id={`${listId}-${i}`}
                role="option"
                aria-selected={isActive}
                className={`cursor-pointer px-3 py-1.5 ${isActive ? "bg-accent" : "hover:bg-accent"}`}
                onMouseDown={(e) => e.preventDefault()}
                onClick={() => pick(row)}
              >
                <Icon name="filter_list" size="sm" className="mr-1 align-[-3px] text-muted-foreground" />
                {format(m.seeClientMatters, { client: `${row.client.code} – ${row.client.name}` })}
              </li>
            );
          }
          const x = row.matter;
          const reason =
            x.unavailable === "time-entries-blocked"
              ? m.blocked
              : x.unavailable === "closed"
                ? x.closedOn
                  ? format(m.closedOn, { date: date(x.closedOn) })
                  : m.closed
                : null;
          const label = matterCode(x);
          return (
            <li key={row.key} role="presentation" className={`flex items-start ${isActive ? "bg-accent" : ""}`}>
              <div
                id={`${listId}-${i}`}
                role="option"
                aria-selected={isActive}
                aria-disabled={!!x.unavailable}
                className={`min-w-0 flex-1 px-3 py-1.5 ${x.unavailable ? "cursor-not-allowed text-muted-foreground" : "cursor-pointer hover:bg-accent"}`}
                onMouseDown={(e) => e.preventDefault()}
                onClick={() => pick(row)}
              >
                <span className="font-medium tabular-nums">{label}</span> · {x.title}{" "}
                <span className="text-muted-foreground">— {x.clientName}</span>
                {x.closed && !reason && <span className="ml-2 text-xs text-muted-foreground">({m.closed})</span>}
                {reason && <span className="block text-xs">{reason}</span>}
              </div>
              {timeMode && professionalId && current?.favoritesAllowed && (
                <button
                  type="button"
                  aria-pressed={isFavorite(x)}
                  aria-label={format(isFavorite(x) ? m.unfavorite : m.favorite, { matter: label })}
                  className="shrink-0 px-2 py-1.5 text-muted-foreground hover:text-foreground focus-visible:outline-2 focus-visible:outline-ring"
                  onMouseDown={(e) => e.preventDefault()}
                  onClick={() => void toggleFavorite(x)}
                >
                  <Icon name={isFavorite(x) ? "star" : "star_border"} size="sm" />
                </button>
              )}
            </li>
          );
        })}
        {canShowMore && (
          <li role="presentation" className="border-t px-3 py-1.5">
            <button
              type="button"
              className="text-primary underline-offset-2 hover:underline"
              onClick={() => setLimit((l) => Math.min(100, l + PAGE))}
            >
              {m.showMore}
            </button>
          </li>
        )}
      </ul>
      {open && current?.more && <p className="text-xs text-muted-foreground">{m.tooMany}</p>}
      {nothing && (
        <p className="text-xs text-muted-foreground">
          {nothing} {looksLikeCourtNumber(query) && m.courtNumber}
        </p>
      )}
      {open && groupsMode && current && rows.length === 0 && (
        <p className="text-xs text-muted-foreground">{m.emptyHint}</p>
      )}
      {favoriteError && (
        <p role="alert" className="text-xs text-destructive">
          {favoriteError}
        </p>
      )}
      <p role="status" className="sr-only">
        {open && current
          ? matterCount === 1
            ? m.countOne
            : format(m.count, { count: count(matterCount) })
          : open && wants
            ? m.loading
            : ""}
      </p>
    </div>
  );
}
