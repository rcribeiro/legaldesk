import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { Link, useNavigate } from "react-router";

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
 * bar always on screen. Keys: Ctrl+S saves, Esc discards (asking first), Alt+1…9 jump to a section, Alt+↓/↑ to the next or
 * previous one. Leaving with unsaved changes asks first. Build its state with `useRecordPage`.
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

  const { save, discard, changes, sections } = page;
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.defaultPrevented) return;
      if (document.querySelector("[role='alertdialog'], [role='dialog'][aria-modal='true']")) return;
      const target = e.target instanceof HTMLElement ? e.target : null;
      if ((e.ctrlKey || e.metaKey) && !e.altKey && e.key.toLowerCase() === "s") {
        e.preventDefault();
        save();
        return;
      }
      if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey) {
        const digit = /^Digit([1-9])$/.exec(e.code);
        if (digit) {
          const section = sections[Number(digit[1]) - 1];
          if (section) {
            e.preventDefault();
            go(section.key);
          }
          return;
        }
        if ((e.key === "ArrowDown" || e.key === "ArrowUp") && target?.tagName !== "SELECT") {
          const next = neighbourSection(
            sections.map((s) => s.key),
            current,
            e.key === "ArrowDown" ? 1 : -1,
          );
          if (next) {
            e.preventDefault();
            go(next);
          }
        }
        return;
      }
      if (
        e.key === "Escape" &&
        changes.length > 0 &&
        target &&
        root.current?.contains(target) &&
        target.tagName !== "SELECT" &&
        target.getAttribute("aria-expanded") !== "true"
      ) {
        e.preventDefault();
        discard();
      }
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [save, discard, changes.length, sections, current, go]);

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
      {page.sections.map((section, index) => {
        const mark = page.marks.get(section.key);
        const active = section.key === current;
        return (
          <a
            key={section.key}
            href={`#${sectionId(section.key)}`}
            aria-current={active ? "location" : undefined}
            aria-keyshortcuts={index < 9 ? `Alt+${index + 1}` : undefined}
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
                className="rounded-full bg-destructive px-1.5 text-[10px] font-bold text-[var(--ds-foreground-light)]"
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
            ) : index < 9 ? (
              <span aria-hidden="true" className="hidden text-[10px] text-muted-foreground md:inline">
                Alt+{index + 1}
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
        {page.readOnlyReason ? (
          <span className="text-muted-foreground" data-testid="save-bar-status">
            <Icon name="lock" size="sm" className="mr-1 align-[-3px]" />
            {page.readOnlyReason}
          </span>
        ) : dirty ? (
          <strong data-testid="save-bar-status">{count === 1 ? m.changesOne : format(m.changesMany, { count })}</strong>
        ) : (
          <span role="status" data-testid="save-bar-status" className={page.savedAt ? "text-success" : undefined}>
            {page.savedAt ? (
              <>
                <Icon name="check" size="sm" className="mr-1 align-[-3px]" />
                {format(m.allSaved, { time: time(page.savedAt) })}
              </>
            ) : (
              m.noChanges
            )}
          </span>
        )}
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
          <Button type="button" variant="outline" disabled={!dirty || page.busy} onClick={page.discard}>
            {m.discard}
          </Button>
          <Button
            type="button"
            disabled={!dirty || page.busy}
            title={dirty ? undefined : m.nothingToSave}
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

/**
 * Asks before a link would leave the record with unsaved changes (closing or reloading the tab is `useRecordPage`'s
 * `beforeunload`). It watches clicks on links in the capture phase, ahead of React Router's own handler, rather than using
 * `useBlocker`: that needs the data router, which costs ~17 kB gzip on the entry bundle for this one use.
 */
function LeaveGuard({ page }: { page: RecordPageState }) {
  const { m, format } = useI18n(recordMessages);
  const navigate = useNavigate();
  const { mustAsk, confirm, allowLeave, changes } = page;
  const count = changes.length;
  useEffect(() => {
    const onClick = (e: MouseEvent) => {
      if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
      const link = e.target instanceof Element ? e.target.closest("a[href]") : null;
      if (
        !(link instanceof HTMLAnchorElement) ||
        (link.target && link.target !== "_self") ||
        link.hasAttribute("download")
      )
        return;
      const url = new URL(link.href, window.location.href);
      // Another site: the tab's own question (beforeunload) applies. The same page (a section link): nothing is lost.
      if (url.origin !== window.location.origin) return;
      if (url.pathname === window.location.pathname && url.search === window.location.search) return;
      if (!mustAsk()) return;
      e.preventDefault();
      e.stopPropagation();
      void confirm({
        title: m.leaveTitle,
        description: count === 1 ? m.leaveBodyOne : format(m.leaveBodyMany, { count }),
        confirmLabel: m.leave,
        cancelLabel: m.keepEditing,
        destructive: true,
      }).then((ok) => {
        if (!ok) return;
        allowLeave();
        navigate(`${url.pathname}${url.search}${url.hash}`);
      });
    };
    document.addEventListener("click", onClick, true);
    return () => document.removeEventListener("click", onClick, true);
  }, [mustAsk, confirm, allowLeave, navigate, count, m, format]);
  return null;
}
