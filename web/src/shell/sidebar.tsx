import { useEffect, useMemo, useRef, useState } from "react";
import { Link, useLocation, useNavigate } from "react-router";

import { appMessages } from "@/app-messages";
import { useAccess } from "@/auth/access";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import {
  activeItem,
  disabledReason,
  filterNav,
  HOME,
  isSearchShortcut,
  NAV_GROUPS,
  searchShortcut,
  type NavItem,
} from "./nav";
import { usePreferences } from "./preferences-context";
import { useIsProfessional } from "./use-is-professional";

export const SIDEBAR_PREFERENCE = "shell.sidebar";
const CLOSED_GROUPS_PREFERENCE = "shell.nav.closed";

type Messages = (typeof appMessages)["pt-BR"];

/**
 * The navigation menu (juriTIs DS Core "menu-global-legaldesk"; LegalDesk 12's "menu global"): a search box, then the
 * areas as an accordion. On wide screens it collapses to an icon rail (remembered per User); on small screens it is a
 * drawer that opens from the header. Ctrl+K or "/" jumps to the search, which matches the translated labels without
 * accents; Enter opens the first result.
 */
export function Sidebar({
  rail,
  wide,
  drawerOpen,
  onOpenDrawer,
  onCloseDrawer,
}: {
  /** Wide screens: icons only. */
  rail: boolean;
  /** False below 768 px, where the menu is a drawer. */
  wide: boolean;
  /** Small screens: the drawer is open. */
  drawerOpen: boolean;
  onOpenDrawer: () => void;
  /** Closes the drawer; `restoreFocus` returns the focus to the header's menu button (not after opening a page). */
  onCloseDrawer: (restoreFocus?: boolean) => void;
}) {
  const { m, format } = useI18n(appMessages);
  const { can } = useAccess();
  const preferences = usePreferences();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const [query, setQuery] = useState("");
  const [peek, setPeek] = useState(false);
  const search = useRef<HTMLInputElement>(null);
  const label = (key: string) => m[key as keyof Messages] ?? key;
  const compact = rail && !peek;

  const closed = useMemo(
    () => new Set((preferences.values[CLOSED_GROUPS_PREFERENCE] ?? "").split(",").filter(Boolean)),
    [preferences.values],
  );
  const professional = useIsProfessional();
  const groups = filterNav(NAV_GROUPS, query, label, can, professional);
  const results = groups.flatMap((g) => g.items);
  const active = activeItem(pathname, [
    HOME,
    ...filterNav(NAV_GROUPS, "", label, can, professional).flatMap((g) => g.items),
  ]);
  const shortcut = searchShortcut(typeof navigator === "undefined" ? "" : navigator.platform);

  // Ctrl+K (⌘K) / "/" focuses the search from anywhere: on the rail the menu opens while searching; on small screens
  // the drawer opens.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (!isSearchShortcut(e)) return;
      e.preventDefault();
      if (!wide) {
        onOpenDrawer();
        window.setTimeout(() => search.current?.focus(), 0);
      } else if (search.current) {
        search.current.focus();
      } else {
        setPeek(true);
        window.setTimeout(() => search.current?.focus(), 0);
      }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [wide, onOpenDrawer]);

  // Opening the drawer puts the focus in its search.
  useEffect(() => {
    if (drawerOpen) window.setTimeout(() => search.current?.focus(), 0);
  }, [drawerOpen]);

  // Opening a page clears the search.
  const [path, setPath] = useState(pathname);
  if (path !== pathname) {
    setPath(pathname);
    setQuery("");
    setPeek(false);
  }

  const toggleGroup = (id: string) => {
    const next = new Set(closed);
    if (next.has(id)) next.delete(id);
    else next.add(id);
    preferences.set(CLOSED_GROUPS_PREFERENCE, [...next].join(",") || null);
  };

  const itemLink = (item: NavItem, indent: boolean) => {
    const reason = disabledReason(item, can);
    if (reason)
      // Visible but not openable: the User holds some of the Permissions the page needs; the reason shows under the name and is
      // read with it (docs/ux/reference-patterns.md, "Disabled actions explain why"), and the item still takes the focus.
      return (
        <span
          key={item.to}
          role="link"
          aria-disabled="true"
          tabIndex={0}
          data-tour={item.tour}
          aria-describedby={`nav-reason-${item.tour}`}
          className={cn(
            "flex min-h-11 cursor-not-allowed items-start gap-2 py-1 pr-3 text-sm text-muted-foreground outline-none focus-visible:ring-[3px] focus-visible:ring-ring focus-visible:ring-inset",
            indent ? "pl-[50px]" : "pl-0",
          )}
        >
          <Icon name="lock" className="mt-0.5" />
          <span className="flex min-w-0 flex-col">
            <span className="truncate">{label(item.label)}</span>
            <span id={`nav-reason-${item.tour}`} className="text-xs whitespace-normal">
              {label(reason)}
            </span>
          </span>
        </span>
      );
    return itemLinkEnabled(item, indent);
  };

  const itemLinkEnabled = (item: NavItem, indent: boolean) => (
    <Link
      key={item.to}
      to={item.to}
      data-tour={item.tour}
      aria-current={item === active ? "page" : undefined}
      onClick={() => onCloseDrawer()}
      className={cn(
        "flex min-h-11 items-center gap-2 pr-3 text-sm outline-none hover:bg-sidebar-hover focus-visible:ring-[3px] focus-visible:ring-ring focus-visible:ring-inset",
        indent ? "pl-[50px]" : "pl-0",
        item === active && "bg-sidebar-active font-semibold text-sidebar-active-foreground",
      )}
    >
      {!indent && (
        <span className="flex w-[50px] shrink-0 justify-center">
          <Icon name={item.icon} size="lg" />
        </span>
      )}
      {indent && <Icon name={item.icon} />}
      <span className="truncate">{label(item.label)}</span>
    </Link>
  );

  return (
    <>
      {drawerOpen && (
        <button
          type="button"
          aria-label={m.closeMenu}
          tabIndex={-1}
          className="fixed inset-0 top-[50px] z-30 bg-[color-mix(in_srgb,var(--ds-background-backdrop)_30%,transparent)] md:hidden"
          onClick={() => onCloseDrawer(true)}
        />
      )}
      {rail && peek && <div aria-hidden className="hidden w-[50px] shrink-0 md:block" />}
      <aside
        id="app-nav"
        aria-label={m.navigation}
        data-state={compact ? "rail" : "expanded"}
        onBlur={(e) => {
          if (!e.currentTarget.contains(e.relatedTarget as Node | null) && !query) setPeek(false);
        }}
        className={cn(
          "z-40 flex shrink-0 flex-col overflow-hidden border-r bg-sidebar text-sidebar-foreground transition-[width,transform] duration-200 motion-reduce:transition-none print:hidden",
          // Small screens: an off-canvas drawer below the header.
          "max-md:fixed max-md:top-[50px] max-md:bottom-0 max-md:left-0 max-md:w-[280px] max-md:shadow-[var(--ds-elevation-sm)]",
          drawerOpen ? "max-md:translate-x-0" : "max-md:invisible max-md:-translate-x-full",
          // Wide screens: part of the layout, full menu or icon rail; a rail that is being searched floats open.
          compact ? "md:w-[50px]" : "md:w-[280px]",
          rail && peek && "md:absolute md:inset-y-0 md:left-0 md:shadow-[var(--ds-elevation-sm)]",
        )}
      >
        {compact ? (
          <button
            type="button"
            title={`${m.menuSearch} (${format(m.menuSearchHint, { key: shortcut.label })})`}
            aria-label={m.menuSearch}
            className="flex h-[50px] w-[50px] shrink-0 items-center justify-center outline-none hover:bg-sidebar-hover focus-visible:ring-[3px] focus-visible:ring-ring focus-visible:ring-inset"
            onClick={() => {
              setPeek(true);
              window.setTimeout(() => search.current?.focus(), 0);
            }}
          >
            <Icon name="search" size="lg" />
          </button>
        ) : (
          <div
            className="relative flex h-[50px] shrink-0 items-center gap-1 pr-3"
            role="search"
            data-tour="menu-search"
          >
            <span className="flex w-[50px] shrink-0 justify-center" aria-hidden>
              <Icon name="search" size="lg" />
            </span>
            <input
              ref={search}
              type="search"
              value={query}
              placeholder={m.menuSearch}
              aria-label={m.menuSearch}
              aria-keyshortcuts={shortcut.aria}
              aria-controls="app-nav-list"
              onChange={(e) => setQuery(e.target.value)}
              onKeyDown={(e) => {
                const first = results.find((item) => !disabledReason(item, can));
                if (e.key === "Enter" && first) {
                  e.preventDefault();
                  navigate(first.to);
                  onCloseDrawer();
                } else if (e.key === "Escape") {
                  setQuery("");
                  setPeek(false);
                  e.currentTarget.blur();
                }
              }}
              className="h-[34px] min-w-0 flex-1 rounded-sm border border-sidebar-input bg-background pr-14 pl-2 text-sm text-foreground outline-none placeholder:text-muted-foreground focus-visible:ring-[3px] focus-visible:ring-ring"
            />
            {!query && (
              <kbd
                aria-hidden
                className="pointer-events-none absolute right-5 rounded-xs border border-sidebar-input px-1 font-sans text-xs text-muted-foreground"
              >
                {shortcut.label}
              </kbd>
            )}
          </div>
        )}

        <nav id="app-nav-list" className="flex min-h-0 flex-1 flex-col overflow-x-hidden overflow-y-auto pb-4">
          {!query && itemLink(HOME, false)}

          {compact
            ? groups.map((group) => {
                const holdsActive = !!active && group.items.includes(active);
                return (
                  <DropdownMenu key={group.id}>
                    <DropdownMenuTrigger asChild>
                      <button
                        type="button"
                        title={label(group.label)}
                        aria-label={label(group.label)}
                        className={cn(
                          "flex h-[50px] w-[50px] shrink-0 items-center justify-center outline-none hover:bg-sidebar-hover focus-visible:ring-[3px] focus-visible:ring-ring focus-visible:ring-inset",
                          holdsActive && "bg-sidebar-active text-sidebar-active-foreground",
                        )}
                      >
                        <Icon name={group.icon} size="lg" />
                      </button>
                    </DropdownMenuTrigger>
                    <DropdownMenuContent side="right" align="start" aria-label={label(group.label)}>
                      <p className="px-2 py-1 text-xs font-semibold">{label(group.label)}</p>
                      {group.items.map((item) => {
                        const reason = disabledReason(item, can);
                        return (
                          <DropdownMenuItem
                            key={item.to}
                            // A disabled item stays focusable and shows why, for keyboard and touch Users too.
                            aria-disabled={reason ? true : undefined}
                            onSelect={(e) => (reason ? e.preventDefault() : navigate(item.to))}
                            className={reason ? "items-start text-muted-foreground" : undefined}
                          >
                            <Icon name={reason ? "lock" : item.icon} />
                            {reason ? (
                              <span className="flex max-w-64 flex-col">
                                <span>{label(item.label)}</span>
                                <span className="text-xs whitespace-normal">{label(reason)}</span>
                              </span>
                            ) : (
                              label(item.label)
                            )}
                          </DropdownMenuItem>
                        );
                      })}
                    </DropdownMenuContent>
                  </DropdownMenu>
                );
              })
            : groups.map((group) => {
                const open = !!query || !closed.has(group.id);
                return (
                  <div key={group.id} className="flex flex-col">
                    <button
                      type="button"
                      aria-expanded={open}
                      aria-controls={`nav-group-${group.id}`}
                      disabled={!!query}
                      onClick={() => toggleGroup(group.id)}
                      className={cn(
                        "flex h-[50px] shrink-0 items-center pr-3 text-left text-sm outline-none hover:bg-sidebar-hover focus-visible:ring-[3px] focus-visible:ring-ring focus-visible:ring-inset disabled:hover:bg-transparent",
                        open && "font-semibold",
                      )}
                    >
                      <span className="flex w-[50px] shrink-0 justify-center" aria-hidden>
                        <Icon name={group.icon} size="lg" />
                      </span>
                      <span className="mr-auto truncate">{label(group.label)}</span>
                      {!query && <Icon name={open ? "expand_less" : "expand_more"} />}
                    </button>
                    <div id={`nav-group-${group.id}`} hidden={!open} className="flex flex-col pb-1">
                      {group.items.map((item) => itemLink(item, true))}
                    </div>
                  </div>
                );
              })}

          {query && results.length === 0 && (
            <p role="status" className="px-4 py-3 text-sm">
              {format(m.noMenuResults, { query })}
            </p>
          )}
        </nav>
      </aside>
    </>
  );
}
