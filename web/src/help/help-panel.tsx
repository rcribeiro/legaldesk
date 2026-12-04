import { Dialog } from "radix-ui";
import { Fragment, useEffect, useMemo, useState, type ReactNode } from "react";
import { Link } from "react-router";

import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { usePreferences } from "@/shell/preferences-context";

import { useAssistance } from "./assistance-context";
import { playableTour } from "./find-target";
import { isSafeHref, parseMarkdown, section, type Block, type Inline } from "./markdown";
import { helpMessages } from "./messages";
import { SINGLE_KEY_PREFERENCE } from "./types";
import { tourUnavailableMessages, tourUnavailableReason, type TourUnavailableReason } from "./panel-messages";

type FieldHelp = { id: string; label: string; help: string; required: boolean };

/**
 * Field help as the page shows it: every `Field` (components/ui/form.tsx) on screen, with its label and help text.
 * Read from the page itself, so it can never drift from the form.
 */
function fieldsOnPage(): FieldHelp[] {
  return [...document.querySelectorAll<HTMLElement>("main [data-field]")].flatMap((field) => {
    const id = field.dataset.field!;
    const label = field.querySelector("label")?.textContent?.replace(/\*$/, "").trim() ?? "";
    const help = document.getElementById(`${id}-help`)?.textContent?.trim() ?? "";
    const required = !!field.querySelector("[required], [aria-required='true']");
    return label ? [{ id, label, help, required }] : [];
  });
}

/** The help panel (header "Ajuda" button): this page's Guided Tours, field help and Feature Guide. */
export function HelpPanel() {
  const { current, helpOpen, setHelpOpen, playTour, resetTours, autoTours, setAutoTours } = useAssistance();
  const preferences = usePreferences();
  const singleKeys = preferences.values[SINGLE_KEY_PREFERENCE] !== "off";
  const { m, format, locale } = useI18n(helpMessages);
  const { m: um } = useI18n(tourUnavailableMessages);
  const [fields, setFields] = useState<FieldHelp[]>([]);
  // The tours with a step on screen, read when the panel opens or the page's tours arrive (a no-access page has none: its tour
  // is disabled, with why).
  const tours = current?.tours;
  // Read again while the panel is open and a tour can't play yet: a page still loading behind the panel becomes playable,
  // and the reason follows what the page says (no access, no Professional, failed, or still loading).
  const [check, setCheck] = useState(0);
  const { playable, unavailable } = useMemo(
    () => ({
      playable: new Set(helpOpen ? (tours ?? []).filter((t) => playableTour(t.steps)).map((t) => t.id) : []),
      unavailable: helpOpen ? tourUnavailableReason() : ("loading" as TourUnavailableReason),
    }),
    // `check` re-reads the page.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [helpOpen, tours, check],
  );
  const someUnplayable = !!tours?.some((t) => !playable.has(t.id));
  useEffect(() => {
    if (!helpOpen || !someUnplayable) return;
    let tries = 0;
    const timer = window.setInterval(() => {
      setCheck((c) => c + 1);
      if (++tries >= 20) window.clearInterval(timer);
    }, 500);
    return () => window.clearInterval(timer);
  }, [helpOpen, someUnplayable]);
  const [resetDone, setResetDone] = useState(false);

  const [doc, setDoc] = useState<{ key: string; text: string } | null>(null);
  const load = current ? (current.guide.docs[locale] ?? current.guide.docs["pt-BR"]) : undefined;
  const docKey = current ? `${current.guide.feature}.${locale}` : "";

  // The guide's text loads when the panel opens.
  useEffect(() => {
    if (!helpOpen || !load) return;
    let cancelled = false;
    void load().then((text) => {
      if (!cancelled) setDoc({ key: docKey, text });
    });
    return () => {
      cancelled = true;
    };
  }, [helpOpen, load, docKey]);

  const blocks = parseMarkdown(doc?.key === docKey ? doc.text : "");
  const title = blocks.find((b) => b.kind === "heading" && b.level === 1);
  const sectionId = current?.section?.[locale];
  const pageSection = sectionId ? section(blocks, sectionId) : [];
  // On a page with its own section, the title names that section, with the Feature below it.
  const sectionHeading = pageSection[0]?.kind === "heading" ? pageSection[0].text : undefined;
  const feature = title?.kind === "heading" ? title.text : undefined;
  const heading = sectionHeading ?? feature;
  const close = () => setHelpOpen(false);

  return (
    <Dialog.Root
      open={helpOpen}
      onOpenChange={(open) => {
        if (open) setFields(fieldsOnPage());
        setResetDone(false);
        setHelpOpen(open);
      }}
    >
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-50 bg-[color-mix(in_srgb,var(--ds-background-backdrop)_30%,transparent)]" />
        <Dialog.Content
          data-testid="help-panel"
          onOpenAutoFocus={() => setFields(fieldsOnPage())}
          className="fixed inset-y-0 right-0 z-50 flex w-full max-w-md flex-col border-l bg-background shadow-[var(--ds-elevation-sm)] outline-none"
        >
          <div className="flex h-[50px] shrink-0 items-center gap-2 border-b bg-surface px-4">
            <Icon name="help_outline" size="lg" className="text-[var(--ds-foreground-brand)]" />
            <div className="mr-auto flex min-w-0 flex-col">
              <Dialog.Title
                className="truncate text-base leading-tight font-semibold"
                data-testid="help-title"
                title={heading ? format(m.helpFor, { topic: heading }) : undefined}
              >
                {heading ? format(m.helpFor, { topic: heading }) : m.help}
              </Dialog.Title>
              {sectionHeading && feature && (
                <p className="truncate text-xs text-muted-foreground" data-testid="help-feature" title={feature}>
                  {feature}
                </p>
              )}
            </div>
            <Dialog.Close asChild>
              <Button variant="ghost" size="icon" aria-label={m.close} title={m.close}>
                <Icon name="close" size="lg" />
              </Button>
            </Dialog.Close>
          </div>
          <Dialog.Description className="sr-only">{m.guide}</Dialog.Description>

          <div className="flex flex-1 flex-col gap-6 overflow-y-auto p-4">
            {!current && <p className="text-muted-foreground">{m.noGuide}</p>}

            {current && current.tours.length > 0 && (
              <section className="flex flex-col gap-2" aria-labelledby="help-tours">
                <h3 id="help-tours" className="text-xs font-semibold tracking-wide text-muted-foreground uppercase">
                  {m.tours}
                </h3>
                {current.tours.map((tour) => (
                  <Button
                    key={tour.id}
                    variant="outline"
                    className="justify-start"
                    disabled={!playable.has(tour.id)}
                    aria-describedby={playable.has(tour.id) ? undefined : "help-tour-unavailable"}
                    data-testid="play-tour"
                    onClick={() => playTour(current.guide, tour)}
                  >
                    <Icon name="tour" />
                    {current.tours.length > 1
                      ? format(m.playTourNamed, { name: tour.steps[0]?.title[locale] ?? tour.id })
                      : m.playTour}
                  </Button>
                ))}
                {someUnplayable && (
                  <p id="help-tour-unavailable" className="text-xs text-muted-foreground" data-reason={unavailable}>
                    {um[unavailable]}
                  </p>
                )}
              </section>
            )}

            {fields.length > 0 && (
              <section className="flex flex-col gap-2" aria-labelledby="help-fields">
                <h3 id="help-fields" className="text-xs font-semibold tracking-wide text-muted-foreground uppercase">
                  {m.fields}
                </h3>
                <p className="text-xs text-muted-foreground">{m.fieldsIntro}</p>
                <dl className="flex flex-col divide-y rounded-sm border" data-testid="help-fields">
                  {fields.map((f) => (
                    <div key={f.id} className="flex flex-col gap-0.5 px-3 py-2">
                      <dt className="text-sm font-semibold">
                        {f.label}
                        {f.required && (
                          <span className="ml-1 text-xs font-normal text-muted-foreground">({m.required})</span>
                        )}
                      </dt>
                      {f.help && <dd className="text-sm text-muted-foreground">{f.help}</dd>}
                    </div>
                  ))}
                </dl>
              </section>
            )}

            {current && (
              <article
                className="flex flex-col gap-3 text-sm leading-relaxed"
                aria-label={m.guide}
                data-testid="help-guide"
              >
                {pageSection.length > 0 ? (
                  <>
                    {/* A long guide opens at the section about this page; the whole guide stays one click away. */}
                    <section
                      className="flex flex-col gap-3"
                      aria-labelledby="help-page-section"
                      data-testid="help-page-section"
                    >
                      {/* A label, not a heading: the section's own heading follows it. */}
                      <p
                        id="help-page-section"
                        className="text-xs font-semibold tracking-wide text-muted-foreground uppercase"
                      >
                        {m.onThisPage}
                      </p>
                      {renderBlocks(pageSection, close, false, m.table)}
                    </section>
                    <details className="border-t pt-3" data-testid="help-whole-guide">
                      <summary className="cursor-pointer text-sm font-semibold text-[var(--ds-foreground-emphasis)]">
                        {m.wholeGuide}
                      </summary>
                      <div className="mt-3 flex flex-col gap-3">{renderBlocks(blocks, close, true, m.table)}</div>
                    </details>
                  </>
                ) : (
                  renderBlocks(blocks, close, true, m.table)
                )}
              </article>
            )}

            <div className="mt-auto flex flex-col gap-1 border-t pt-4">
              <label className="flex items-center gap-2 px-3 py-1.5 text-sm">
                <Checkbox checked={!autoTours} onChange={(e) => setAutoTours(!e.target.checked)} />
                {m.autoTours}
              </label>
              <label className="flex items-center gap-2 px-3 py-1.5 text-sm" title={m.singleKeysHelp}>
                <Checkbox
                  checked={singleKeys}
                  onChange={(e) => preferences.set(SINGLE_KEY_PREFERENCE, e.target.checked ? null : "off")}
                  data-testid="help-single-keys"
                />
                {m.singleKeys}
              </label>
              <Button
                variant="ghost"
                className="justify-start"
                onClick={() => {
                  resetTours();
                  setResetDone(true);
                }}
              >
                <Icon name="replay" /> {m.resetTours}
              </Button>
              {resetDone && (
                <p role="status" className="text-xs text-success">
                  {m.resetToursDone}
                </p>
              )}
            </div>
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}

/** A guide's blocks as elements; `anchors` gives headings their ids (only once per panel, for the guide's #links). */
function renderBlocks(blocks: Block[], close: () => void, anchors: boolean, tableLabel: string): ReactNode {
  return blocks.map((block, i) => {
    if (block.kind === "heading") {
      if (block.level === 1) return null;
      const Tag = block.level === 2 ? "h3" : "h4";
      return (
        <Tag key={i} id={anchors ? `guide-${block.id}` : undefined} className="mt-2 text-base font-semibold">
          {block.text}
        </Tag>
      );
    }
    if (block.kind === "paragraph") return <p key={i}>{inline(block.content, close)}</p>;
    if (block.kind === "table") {
      // Compact; a wide table scrolls sideways inside the panel (focusable, so the keyboard scrolls it too).
      const align = (j: number) =>
        block.align[j] === "right" ? "text-right" : block.align[j] === "center" ? "text-center" : "text-left";
      return (
        <div
          key={i}
          role="region"
          aria-label={tableLabel}
          tabIndex={0}
          className="max-w-full overflow-x-auto rounded-sm border outline-none focus-visible:ring-[3px] focus-visible:ring-ring"
        >
          <table className="w-full border-collapse text-xs">
            <thead className="bg-muted">
              <tr>
                {block.header.map((cell, j) => (
                  <th key={j} scope="col" className={`px-2 py-1 align-bottom font-semibold ${align(j)}`}>
                    {inline(cell, close)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody className="divide-y">
              {block.rows.map((row, r) => (
                <tr key={r}>
                  {row.map((cell, j) => (
                    <td key={j} className={`px-2 py-1 align-top ${align(j)}`}>
                      {inline(cell, close)}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      );
    }
    const List = block.ordered ? "ol" : "ul";
    return (
      <List key={i} className={`flex flex-col gap-1 pl-5 ${block.ordered ? "list-decimal" : "list-disc"}`}>
        {block.items.map((item, j) => (
          <li key={j}>{inline(item, close)}</li>
        ))}
      </List>
    );
  });
}

function inline(parts: Inline[], close: () => void): ReactNode {
  return parts.map((part, i) => {
    switch (part.kind) {
      case "strong":
        return <strong key={i}>{part.text}</strong>;
      case "em":
        return <em key={i}>{part.text}</em>;
      case "code":
        return (
          <code key={i} className="rounded-xs bg-muted px-1 text-xs">
            {part.text}
          </code>
        );
      case "link": {
        const className = "text-[var(--ds-foreground-emphasis)] underline underline-offset-2";
        // Only app paths, #headings, https and mailto are links; any other address shows as text.
        if (!isSafeHref(part.href)) return <Fragment key={i}>{part.text}</Fragment>;
        if (part.href.startsWith("#")) {
          return (
            <a
              key={i}
              href={part.href}
              className={className}
              onClick={(e) => {
                e.preventDefault();
                const target = document.getElementById(`guide-${part.href.slice(1)}`);
                // From the page's section, the heading is in the whole guide: open it first.
                const details = target?.closest("details");
                if (details) details.open = true;
                target?.scrollIntoView({ block: "start" });
              }}
            >
              {part.text}
            </a>
          );
        }
        if (part.href.startsWith("/")) {
          return (
            <Link key={i} to={part.href} className={className} onClick={close}>
              {part.text}
            </Link>
          );
        }
        return (
          <a key={i} href={part.href} target="_blank" rel="noreferrer" className={className}>
            {part.text}
          </a>
        );
      }
      default:
        return <Fragment key={i}>{part.text}</Fragment>;
    }
  });
}
