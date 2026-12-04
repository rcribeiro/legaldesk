import { useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { Link, UNSAFE_NavigationContext } from "react-router";

import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import { recordMessages } from "./messages";
import { currentSection, neighbourSection } from "./record-state";
import { focusField, sectionId, type RecordPageState } from "./use-record-page";

/**
 * A record page (docs/ux/reference-patterns.md, "Record pages"): a fixed header with the record and its acts, the section jump
 * on the left (a tab strip on a phone), the form as the only scroll, an optional summary on the right (≥ 1100 px) and the save
 * bar always on screen. Keys: Ctrl+S saves, Esc discards (asking first), Alt+↓/↑ go to the next or previous section (not
 * inside a text field or a combobox, which use those keys). Leaving with unsaved changes asks first. Build its state with
 * `useRecordPage`.
 */
export function RecordPage({
  page,
  header,
  summary,
  labelledBy,
  children,
}: {
  page: RecordPageState;
  header: ReactNode;
  /** Read-only facts that help decide (never inputs); shown from 1100 px wide. */
  summary?: ReactNode;
  /** The id of the record's heading, which names the scrolling form. */
  labelledBy: string;
  children: ReactNode;
}) {
  const { m } = useI18n(recordMessages);
  const root = useRef<HTMLDivElement>(null);
  const [region, setRegion] = useState<HTMLDivElement | null>(null);
  const [current, setCurrent] = useState<string | undefined>(page.sections[0]?.key);
  const keys = page.sections.map((s) => s.key).join("|");

  // A section chosen in the jump stays current while the region scrolls to it, even if it can't reach the top (a short last
  // section), until the User scrolls, clicks, types or moves the focus in the form.
  const chosen = useRef<string | null>(null);

  // Scroll-spy: the section the User is reading is marked in the jump.
  useEffect(() => {
    if (!region) return;
    let frame = 0;
    const spy = () => {
      frame = 0;
      if (chosen.current) return;
      const tops = keys
        .split("|")
        .map((key) => ({ key, top: document.getElementById(sectionId(key))?.offsetTop ?? Number.POSITIVE_INFINITY }));
      setCurrent(
        currentSection(tops, { top: region.scrollTop, height: region.clientHeight, scrollHeight: region.scrollHeight }),
      );
    };
    const onScroll = () => {
      if (!frame) frame = requestAnimationFrame(spy);
    };
    const byHand = () => {
      chosen.current = null;
    };
    spy();
    region.addEventListener("scroll", onScroll, { passive: true });
    for (const kind of ["wheel", "touchstart", "pointerdown", "keydown", "focusin"] as const)
      region.addEventListener(kind, byHand, { passive: true });
    return () => {
      cancelAnimationFrame(frame);
      region.removeEventListener("scroll", onScroll);
      for (const kind of ["wheel", "touchstart", "pointerdown", "keydown", "focusin"] as const)
        region.removeEventListener(kind, byHand);
    };
  }, [region, keys]);

  const go = useCallback(
    (key: string | undefined) => {
      const section = key ? document.getElementById(sectionId(key)) : null;
      if (!region || !section || !key) return;
      const reduce = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches ?? false;
      region.scrollTo({ top: section.offsetTop - 4, behavior: reduce ? "auto" : "smooth" });
      // Focus first: focusing inside the region counts as "by hand" and would drop the choice.
      document.getElementById(`${sectionId(key)}-title`)?.focus({ preventScroll: true });
      chosen.current = key;
      setCurrent(key);
    },
    [region],
  );

  // The latest state for the key handler, which subscribes once.
  const latest = useRef({ page, current, go });
  useEffect(() => {
    latest.current = { page, current, go };
  });
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.defaultPrevented) return;
      if (document.querySelector("[role='alertdialog'], [role='dialog'][aria-modal='true']")) return;
      const { page: state, current: at, go: jump } = latest.current;
      const target = e.target instanceof HTMLElement ? e.target : null;
      if ((e.ctrlKey || e.metaKey) && !e.altKey && e.key.toLowerCase() === "s") {
        e.preventDefault();
        state.save();
        return;
      }
      if (
        e.altKey &&
        !e.ctrlKey &&
        !e.metaKey &&
        !e.shiftKey &&
        (e.key === "ArrowDown" || e.key === "ArrowUp") &&
        !(target && ownsArrows(target))
      ) {
        const next = neighbourSection(
          state.sections.map((s) => s.key),
          at,
          e.key === "ArrowDown" ? 1 : -1,
        );
        if (next) {
          e.preventDefault();
          jump(next);
        }
        return;
      }
      if (
        e.key === "Escape" &&
        state.changes.length > 0 &&
        target &&
        root.current?.contains(target) &&
        target.tagName !== "SELECT" &&
        target.getAttribute("aria-expanded") !== "true"
      ) {
        e.preventDefault();
        state.discard();
      }
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, []);

  return (
    <div
      ref={root}
      data-page="record"
      // Fills the shell's content box like a data page: only the form scrolls (one scroll level); a floor keeps a usable form
      // on a short screen, where <main> then scrolls as on any page.
      className="flex min-h-[26rem] flex-[1_1_0] flex-col print:block"
    >
      {header}
      <div
        className={cn(
          "flex min-h-0 flex-1 flex-col border-t md:grid md:grid-cols-[190px_minmax(0,1fr)] md:grid-rows-[minmax(0,1fr)]",
          summary && "min-[1100px]:grid-cols-[190px_minmax(0,1fr)_260px]",
        )}
      >
        <SectionJump page={page} current={current} onGo={go} />
        <div
          ref={setRegion}
          role="region"
          tabIndex={0}
          aria-labelledby={labelledBy}
          data-density="compact"
          data-testid="record-form"
          onBlur={(e) => e.target.id && page.touch(e.target.id)}
          className="relative min-h-0 flex-1 overflow-auto px-1 pb-6 focus-visible:outline-2 focus-visible:outline-ring md:px-5 print:overflow-visible"
        >
          {children}
        </div>
        {summary && (
          <aside
            aria-label={m.summary}
            data-testid="record-summary"
            className="hidden min-h-0 flex-col gap-3 overflow-auto border-l px-3 py-3 text-sm min-[1100px]:flex"
          >
            {summary}
          </aside>
        )}
      </div>
      <SaveBar page={page} />
      <LeaveGuard page={page} />
      {page.dialog}
    </div>
  );
}

/** The record's fixed header: the way back, its identity and state badges, and its acts (each disabled one says why). */
export function RecordHeader({
  back,
  title,
  titleId,
  badges,
  actions,
  children,
}: {
  back: { to: string; label: string };
  title: ReactNode;
  titleId: string;
  badges?: ReactNode;
  actions?: ReactNode;
  /** Notices or an inline reason form, under the header line. */
  children?: ReactNode;
}) {
  return (
    <header className="flex shrink-0 flex-col gap-2 pb-2" data-testid="record-header">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <Link to={back.to} className="text-xs text-muted-foreground hover:underline">
          <Icon name="arrow_back" size="sm" className="mr-1 align-[-3px]" />
          {back.label}
        </Link>
        <h1 id={titleId} className="flex items-center gap-2 text-lg font-semibold">
          {title}
        </h1>
        {badges}
        {actions && <div className="ml-auto flex flex-wrap gap-2">{actions}</div>}
      </div>
      {children}
    </header>
  );
}

/**
 * One section of the record's form, a target of the section jump. Fields go in two compact columns (one on a phone); a field
 * with `className="col-span-full"` (long text, a list) takes both.
 */
export function RecordSection({
  sectionKey,
  title,
  help,
  columns = true,
  className,
  children,
  ...props
}: {
  sectionKey: string;
  title: string;
  help?: ReactNode;
  /** Two columns of fields (default); false stacks the children (a list of checkboxes, a table). */
  columns?: boolean;
  className?: string;
  children: ReactNode;
  "data-tour"?: string;
}) {
  const id = sectionId(sectionKey);
  return (
    <section
      id={id}
      data-record-section={sectionKey}
      aria-labelledby={`${id}-title`}
      className="border-b py-3 last:border-b-0"
      {...props}
    >
      <h2
        id={`${id}-title`}
        tabIndex={-1}
        className="mb-2 text-xs font-semibold tracking-wide text-primary uppercase outline-none focus-visible:underline"
      >
        {title}
      </h2>
      {help && <div className="mb-2 text-[11px] text-muted-foreground">{help}</div>}
      <div
        className={cn(
          columns ? "grid grid-cols-1 gap-x-[18px] gap-y-2 md:grid-cols-2" : "flex flex-col gap-1.5",
          className,
        )}
      >
        {children}
      </div>
    </section>
  );
}

function SectionJump({
  page,
  current,
  onGo,
}: {
  page: RecordPageState;
  current: string | undefined;
  onGo: (key: string) => void;
}) {
  const { m, format } = useI18n(recordMessages);
  return (
    <nav
      aria-label={m.sections}
      data-testid="section-jump"
      data-tour="record-section-jump"
      className="flex shrink-0 overflow-x-auto border-b md:flex-col md:overflow-y-auto md:border-r md:border-b-0 md:py-2"
    >
      {page.sections.map((section) => {
        const mark = page.marks.get(section.key);
        const active = section.key === current;
        return (
          <a
            key={section.key}
            href={`#${sectionId(section.key)}`}
            aria-current={active ? "location" : undefined}
            onClick={(e) => {
              e.preventDefault();
              onGo(section.key);
            }}
            className={cn(
              "flex shrink-0 items-center justify-between gap-2 border-b-[3px] border-transparent px-3 py-1.5 text-sm whitespace-nowrap text-foreground hover:bg-accent md:border-b-0 md:border-l-[3px] md:whitespace-normal",
              active && "border-primary bg-secondary font-semibold text-primary",
            )}
          >
            <span>{section.label}</span>
            {mark && mark.errors > 0 ? (
              <span
                className="rounded-full bg-destructive-surface px-1.5 text-[10px] font-bold text-[var(--ds-foreground-light)]"
                data-testid="section-errors"
              >
                {mark.errors}
                <span className="sr-only">
                  {" "}
                  {mark.errors === 1 ? m.sectionErrorsOne : format(m.sectionErrorsMany, { count: mark.errors })}
                </span>
              </span>
            ) : mark?.changed ? (
              <span data-testid="section-changed">
                <span aria-hidden="true" className="inline-block size-[7px] rounded-full bg-warning" />
                <span className="sr-only">{m.sectionChanged}</span>
              </span>
            ) : null}
          </a>
        );
      })}
    </nav>
  );
}

/** The save bar, always on screen: what is unsaved, what to fix (links that jump there), Descartar and Salvar. */
function SaveBar({ page }: { page: RecordPageState }) {
  const { m, format, time } = useI18n(recordMessages);
  const count = page.changes.length;
  const dirty = count > 0 && !page.readOnlyReason;
  const statusId = "record-save-status";
  return (
    <div
      role="region"
      aria-label={m.saveBar}
      data-testid="save-bar"
      data-tour="record-save-bar"
      data-dirty={dirty || undefined}
      className={cn(
        "flex shrink-0 flex-wrap items-center gap-x-3 gap-y-1 border-t px-3 py-2 print:hidden",
        dirty && "bg-warning-surface",
      )}
    >
      <div className="flex min-w-0 flex-1 flex-wrap items-center gap-x-3 gap-y-1 text-sm">
        {/* One live region that stays mounted, so screen readers announce each new text ("Tudo salvo às 10:42"). It is also
            the visible reason the buttons are off ("Nenhuma alteração", the read-only reason). */}
        <span
          id={statusId}
          role="status"
          data-testid="save-bar-status"
          className={cn(
            page.readOnlyReason && "text-muted-foreground",
            dirty && "font-semibold",
            !dirty && !page.readOnlyReason && page.savedAt && "text-success",
          )}
        >
          {page.readOnlyReason ? (
            <>
              <Icon name="lock" size="sm" className="mr-1 align-[-3px]" />
              {page.readOnlyReason}
            </>
          ) : dirty ? (
            count === 1 ? (
              m.changesOne
            ) : (
              format(m.changesMany, { count })
            )
          ) : page.savedAt ? (
            <>
              <Icon name="check" size="sm" className="mr-1 align-[-3px]" />
              {format(m.allSaved, { time: time(page.savedAt) })}
            </>
          ) : (
            m.noChanges
          )}
        </span>
        {page.shown.length > 0 && (
          <span className="flex flex-wrap items-center gap-x-2" data-testid="save-bar-problems">
            <span className="text-destructive">{m.problems}</span>
            {page.shown.map((p) => (
              <button
                key={p.field}
                type="button"
                className="font-semibold text-destructive underline underline-offset-2"
                onClick={() => focusField(p.field, p.section)}
              >
                {p.label}
              </button>
            ))}
          </span>
        )}
      </div>
      {!page.readOnlyReason && (
        <div className="flex gap-2">
          <Button
            type="button"
            variant="outline"
            disabled={!dirty || page.busy}
            aria-describedby={dirty ? undefined : statusId}
            onClick={page.discard}
          >
            {m.discard}
          </Button>
          <Button
            type="button"
            disabled={!dirty || page.busy}
            aria-describedby={dirty ? undefined : statusId}
            aria-keyshortcuts="Control+S"
            onClick={page.save}
          >
            <Icon name="save" />
            {page.busy ? m.saving : m.save}
            <kbd
              aria-hidden="true"
              className="hidden rounded-xs border px-1 text-[10px] font-normal opacity-80 md:inline"
            >
              Ctrl+S
            </kbd>
          </Button>
        </div>
      )}
    </div>
  );
}

type NavigatorLike = { push: (...args: unknown[]) => void; replace: (...args: unknown[]) => void };

/**
 * Routes the router's `push` and `replace` through `check`, which calls `go` to let the move happen; returns the undo. The
 * navigator is the router's own object (BrowserRouter's history), shared by every `navigate()` and `<Link>`.
 */
function wrapNavigator(router: NavigatorLike, check: (args: unknown[], go: () => void) => void) {
  const { push, replace } = router;
  router.push = (...args) => check(args, () => push.apply(router, args));
  router.replace = (...args) => check(args, () => replace.apply(router, args));
  return () => {
    router.push = push;
    router.replace = replace;
  };
}

/** Where a router navigation goes (`navigator.push`'s first argument: a path string or a `{ pathname, search, hash }`). */
function destination(to: unknown): URL {
  if (typeof to === "string") return new URL(to, window.location.href);
  const path = (to ?? {}) as { pathname?: string; search?: string; hash?: string };
  const url = new URL(window.location.href);
  url.pathname = path.pathname ?? url.pathname;
  url.search = path.search ?? "";
  url.hash = path.hash ?? "";
  return url;
}

/**
 * Asks before leaving the record with unsaved changes, with the app's dialog, without the data router (~17 kB gzip):
 * - every in-app move (links, the shell's Novo menu, menu search, any `navigate()`) goes through the router's navigator, which
 *   this wraps while the page is open: a move to another page waits for the answer;
 * - Back and Forward: the browser's Navigation API cancels the traversal, asks, then traverses again (where the API is
 *   missing, they move without asking);
 * - closing or reloading the tab: `useRecordPage`'s `beforeunload`.
 */
function LeaveGuard({ page }: { page: RecordPageState }) {
  const { m, format } = useI18n(recordMessages);
  const { navigator } = useContext(UNSAFE_NavigationContext);
  const latest = useRef({ page, m, format });
  useEffect(() => {
    latest.current = { page, m, format };
  });

  useEffect(() => {
    const ask = () => {
      const { page: state, m: words, format: fill } = latest.current;
      const count = state.changes.length;
      return state.confirm({
        title: words.leaveTitle,
        description: count === 1 ? words.leaveBodyOne : fill(words.leaveBodyMany, { count }),
        confirmLabel: words.leave,
        cancelLabel: words.keepEditing,
        destructive: true,
      });
    };
    const leaves = (url: URL) => url.pathname !== window.location.pathname || url.search !== window.location.search;

    const restore = wrapNavigator(navigator as unknown as NavigatorLike, (args, go) => {
      if (!latest.current.page.mustAsk() || !leaves(destination(args[0]))) return go();
      void ask().then((ok) => {
        if (!ok) return;
        latest.current.page.allowLeave();
        go();
      });
    });

    const history = "navigation" in window ? window.navigation : null;
    const onNavigate = (e: NavigateEvent) => {
      if (e.navigationType !== "traverse" || !e.cancelable || !latest.current.page.mustAsk()) return;
      const key = e.destination.key;
      e.preventDefault();
      void ask().then((ok) => {
        if (!ok) return;
        latest.current.page.allowLeave();
        void history?.traverseTo(key);
      });
    };
    history?.addEventListener("navigate", onNavigate);
    return () => {
      restore();
      history?.removeEventListener("navigate", onNavigate);
    };
  }, [navigator]);
  return null;
}

/** Elements that use Alt+↑/↓ themselves: text fields (Option+↑/↓ on a Mac), comboboxes and lists (APG: Alt+↓ opens). */
function ownsArrows(target: HTMLElement) {
  return (
    target.tagName === "INPUT" ||
    target.tagName === "TEXTAREA" ||
    target.tagName === "SELECT" ||
    target.isContentEditable ||
    target.closest("[role='combobox'], [role='listbox']") !== null
  );
}
