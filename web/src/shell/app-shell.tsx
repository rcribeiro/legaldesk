import { Popover } from "radix-ui";
import type { RefObject } from "react";
import { lazy, Suspense, useCallback, useEffect, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { Link, useLocation, useNavigate, useNavigationType } from "react-router";

import { appMessages } from "@/app-messages";
import { useAccess } from "@/auth/access";
import { useCurrentUser } from "@/auth/current-user";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { ExportToasts } from "@/features/exports/export-toasts";
import { NotificationBell } from "@/features/notifications/notification-bell";
import { notificationMessages } from "@/features/notifications/messages";
import { ProfileSwitcher } from "@/features/profiles/profile-switcher";
import { AssistanceProvider } from "@/help/assistance";
import { useAssistance } from "@/help/assistance-context";
import { helpMessages } from "@/help/messages";
import { useI18n } from "@/i18n/i18n";
import { LanguageSelect } from "@/i18n/language-select";
import { ThemeToggle } from "@/theme/theme-toggle";

import { PreferencesProvider } from "./preferences";
import { usePreferences } from "./preferences-context";
import { Sidebar, SIDEBAR_PREFERENCE } from "./sidebar";
import { useWide } from "./use-wide";

/** The header Timer, its store and texts load after the shell, outside the entry bundle (docs/specs/timesheet-productivity.md §3.1). */
const TimerButton = lazy(() =>
  import("@/features/time-entries/timer-button").then((m) => ({ default: m.TimerButton })),
);

/**
 * The signed-in layout (juriTIs DS Core template "Workarea"; docs/ux/ds-fidelity.md): a 50 px brand header and the
 * navigation menu stay in place while only the content scrolls, at every width. On small screens the menu is a drawer.
 */
export function AppShell({ onSignOut, children }: { onSignOut: () => void; children: ReactNode }) {
  return (
    <PreferencesProvider>
      <AssistanceProvider>
        <Layout onSignOut={onSignOut}>{children}</Layout>
      </AssistanceProvider>
    </PreferencesProvider>
  );
}

function Layout({ onSignOut, children }: { onSignOut: () => void; children: ReactNode }) {
  const { m } = useI18n(appMessages);
  const preferences = usePreferences();
  const location = useLocation();
  const { pathname } = location;
  const navigationType = useNavigationType();
  const [drawerOpen, setDrawerOpen] = useState(false);
  const main = useRef<HTMLElement>(null);
  const menuButton = useRef<HTMLButtonElement>(null);
  const wide = useWide();
  // The icon rail is for wide screens; small screens always get the full menu, as a drawer.
  const rail = wide && preferences.values[SIDEBAR_PREFERENCE] === "rail";

  // Opening a page closes the drawer.
  const [path, setPath] = useState(pathname);
  if (path !== pathname) {
    setPath(pathname);
    setDrawerOpen(false);
  }
  const openDrawer = useCallback(() => setDrawerOpen(true), []);
  const closeDrawer = useCallback((restoreFocus = false) => {
    setDrawerOpen(false);
    if (restoreFocus) window.setTimeout(() => menuButton.current?.focus(), 0);
  }, []);
  useEffect(() => {
    if (!drawerOpen) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") closeDrawer(true);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [drawerOpen, closeDrawer]);

  // A new page starts at the top, and Back returns to where the User was. Only the pathname counts: filters and pages
  // of a list change the query string and keep the position.
  const scrolls = useRef(new Map<string, number>());
  const scrollKey = useRef(location.key);
  const shownPath = useRef<string | null>(null);
  useLayoutEffect(() => {
    scrollKey.current = location.key;
    const element = main.current;
    if (!element || shownPath.current === pathname) return;
    const firstPage = shownPath.current === null;
    shownPath.current = pathname;
    const saved = navigationType === "POP" ? scrolls.current.get(location.key) : undefined;
    element.scrollTop = 0;
    if (saved) {
      // The list may still be loading: try for a moment until it is tall enough.
      let tries = 0;
      const restore = () => {
        element.scrollTop = saved;
        if (element.scrollTop < saved && ++tries < 20) window.setTimeout(restore, 50);
      };
      restore();
    }
    // Screen readers and keyboard users land on the new page's title (not on a field the page focused itself).
    if (!firstPage) {
      window.requestAnimationFrame(() => {
        if (element.contains(document.activeElement) && document.activeElement !== element) return;
        const heading = element.querySelector<HTMLElement>("h1");
        if (heading) {
          heading.tabIndex = -1;
          heading.focus({ preventScroll: true });
        } else {
          element.focus({ preventScroll: true });
        }
      });
    }
  }, [location.key, pathname, navigationType]);

  const toggleMenu = () => {
    if (wide) {
      preferences.set(SIDEBAR_PREFERENCE, rail ? "expanded" : "rail");
    } else {
      setDrawerOpen((open) => !open);
    }
  };

  return (
    <div className="flex h-svh flex-col overflow-hidden print:block print:h-auto print:overflow-visible">
      <a
        href="#main"
        className="sr-only z-[70] bg-background p-2 focus:not-sr-only focus:fixed focus:top-1 focus:left-1 focus:rounded-sm focus:ring-[3px] focus:ring-ring"
      >
        {m.skipToContent}
      </a>
      <Header
        rail={rail}
        wide={wide}
        drawerOpen={drawerOpen}
        menuButton={menuButton}
        onToggleMenu={toggleMenu}
        onSignOut={onSignOut}
      />
      <div className="relative flex min-h-0 flex-1 print:block">
        <Sidebar
          rail={rail}
          wide={wide}
          drawerOpen={drawerOpen}
          onOpenDrawer={openDrawer}
          onCloseDrawer={closeDrawer}
        />
        <main
          id="main"
          ref={main}
          tabIndex={-1}
          // While the drawer covers it on small screens, the page can't be reached by keyboard or screen reader.
          inert={drawerOpen && !wide}
          onScroll={(e) => scrolls.current.set(scrollKey.current, e.currentTarget.scrollTop)}
          className="min-w-0 flex-1 overflow-y-auto bg-background outline-none print:overflow-visible"
        >
          {/* A column as tall as <main> at least, so a data page can fill it (docs/ux/reference-patterns.md, "One scroll level"). */}
          <div className="flex min-h-full w-full flex-col px-4 py-4 md:px-6 md:py-5 print:block print:p-0">
            {children}
          </div>
        </main>
      </div>
      <ExportToasts />
    </div>
  );
}

function Header({
  rail,
  wide,
  drawerOpen,
  menuButton,
  onToggleMenu,
  onSignOut,
}: {
  rail: boolean;
  wide: boolean;
  drawerOpen: boolean;
  menuButton: RefObject<HTMLButtonElement | null>;
  onToggleMenu: () => void;
  onSignOut: () => void;
}) {
  const { m } = useI18n(appMessages);
  const { m: hm } = useI18n(helpMessages);
  const { m: nm, locale } = useI18n(notificationMessages);
  const preferences = usePreferences();
  // The language also goes to the User's preferences, so e-mails the worker sends them are in it (ADR-0047 §10).
  useEffect(() => {
    if (preferences.loaded && preferences.values.locale !== locale) preferences.set("locale", locale);
  }, [preferences, locale]);
  const navigate = useNavigate();
  const { user } = useCurrentUser();
  const { setHelpOpen } = useAssistance();
  const { can } = useAccess();
  const toggleLabel = wide ? (rail ? m.expandMenu : m.collapseMenu) : drawerOpen ? m.closeMenu : m.openMenu;

  return (
    <header className="z-50 flex h-[50px] shrink-0 items-stretch bg-header text-header-foreground print:hidden">
      <Button
        ref={menuButton}
        variant="header"
        className="h-[50px] w-[50px] p-0"
        aria-label={toggleLabel}
        title={toggleLabel}
        aria-controls="app-nav"
        aria-expanded={wide ? !rail : drawerOpen}
        data-tour="menu-toggle"
        onClick={onToggleMenu}
      >
        <Icon name="apps" size="lg" />
      </Button>
      <Link
        to="/"
        className="flex items-center px-2 text-base font-semibold tracking-[0.2em] uppercase outline-none focus-visible:ring-[3px] focus-visible:ring-header-foreground focus-visible:ring-inset max-sm:hidden"
      >
        {m.productName}
      </Link>

      {/* On a phone (390 px) every action stays on screen: the brand gives way, the icon buttons narrow, and the profile
          switcher moves into the account menu, so the header never scrolls sideways. */}
      <div className="ml-auto flex min-w-0 items-stretch">
        <div className="flex items-center px-1 sm:px-2">
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button
                size="sm"
                className="h-[34px] border border-header-foreground bg-transparent text-header-foreground hover:bg-header-hover focus-visible:ring-header-foreground"
                data-tour="new-anything"
              >
                <Icon name="add" /> <span className="max-sm:sr-only">{m.new}</span> <Icon name="expand_more" />
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent>
              {can("clients.edit") && (
                <DropdownMenuItem onSelect={() => navigate("/clients/new")}>
                  <Icon name="person_add" size="sm" /> {m.client}
                </DropdownMenuItem>
              )}
              {can("matters.edit") && (
                <DropdownMenuItem onSelect={() => navigate("/matters/new")}>
                  <Icon name="create_new_folder" size="sm" /> {m.matter}
                </DropdownMenuItem>
              )}
              {(can("time-entries.record") || can("time-entries.record-for-others")) && (
                <DropdownMenuItem onSelect={() => navigate("/time-entries/new")}>
                  <Icon name="more_time" size="sm" /> {m.timeEntry}
                </DropdownMenuItem>
              )}
              {can("professionals.manage") && (
                <DropdownMenuItem onSelect={() => navigate("/professionals/new")}>
                  <Icon name="badge" size="sm" /> {m.professional}
                </DropdownMenuItem>
              )}
            </DropdownMenuContent>
          </DropdownMenu>
        </div>

        {/* The Active Profile and the switch to another (ADR-0036; DS "menu-perfil", LegalDesk 12's Perfil combo). */}
        {wide && (
          <div data-slot="profile-switcher" className="flex items-center px-2 empty:hidden">
            <ProfileSwitcher />
          </div>
        )}

        {/* Timers (docs/specs/timesheet-productivity.md §3.1): for Users who record their own time. */}
        {can("time-entries.record") && (
          // Loaded after the shell (the entry bundle budget): the header slot stays empty for that moment.
          <Suspense fallback={null}>
            <TimerButton enabled />
          </Suspense>
        )}

        <NotificationBell />

        <Button
          variant="header"
          className="h-[50px] w-11 p-0 sm:w-[50px]"
          aria-label={hm.help}
          aria-haspopup="dialog"
          title={hm.help}
          data-tour="help-button"
          onClick={() => setHelpOpen(true)}
        >
          <Icon name="help_outline" size="lg" />
        </Button>

        <Popover.Root>
          <Popover.Trigger asChild>
            <Button
              variant="header"
              className="h-[50px] gap-1 px-2 sm:px-3"
              aria-label={m.account}
              title={m.account}
              data-testid="account-menu"
              // Below md the profile switcher is inside this menu: the profiles tour points here instead.
              data-tour={wide ? undefined : "profile-switcher-phone"}
            >
              <Icon name="account_circle" size="lg" />
              <span className="max-w-40 truncate text-sm font-normal max-lg:hidden">{user.login}</span>
            </Button>
          </Popover.Trigger>
          <Popover.Portal>
            <Popover.Content
              align="end"
              sideOffset={0}
              className="z-50 flex w-64 flex-col gap-3 rounded-b-lg border bg-popover p-3 text-sm text-popover-foreground shadow-[var(--ds-elevation-sm)]"
            >
              <div className="flex items-center gap-2 border-b pb-3">
                <Icon name="account_circle" size="lg" className="text-[var(--ds-foreground-brand)]" />
                <span className="truncate font-semibold">{user.login}</span>
              </div>
              {/* Below the md breakpoint the Active Profile is chosen here (there is no room for it in the header). */}
              {!wide && (
                <div data-slot="profile-switcher" className="flex items-center empty:hidden">
                  <ProfileSwitcher />
                </div>
              )}
              <LanguageSelect className="self-start" />
              <Link
                to="/exports"
                className="text-primary underline-offset-2 hover:underline"
                data-tour="my-exports-link"
              >
                {m.myExports}
              </Link>
              <Link to="/preferences/notifications" className="text-primary underline-offset-2 hover:underline">
                {nm.preferencesLink}
              </Link>
              <ThemeToggle className="self-start" />
              <Button variant="outline" onClick={onSignOut}>
                <Icon name="logout" /> {m.signOut}
              </Button>
            </Popover.Content>
          </Popover.Portal>
        </Popover.Root>
      </div>
    </header>
  );
}
