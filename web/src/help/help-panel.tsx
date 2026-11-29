import { Dialog } from "radix-ui";
import { Fragment, useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router";

import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { useAssistance } from "./assistance-context";
import { parseMarkdown, type Inline } from "./markdown";
import { helpMessages } from "./messages";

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
  const { m, format, locale } = useI18n(helpMessages);
  const [fields, setFields] = useState<FieldHelp[]>([]);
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
            <Dialog.Title className="mr-auto truncate text-base font-semibold">
              {title?.kind === "heading" ? format(m.helpFor, { feature: title.text }) : m.help}
            </Dialog.Title>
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
                    onClick={() => playTour(current.guide, tour)}
                  >
                    <Icon name="tour" />
                    {current.tours.length > 1
                      ? format(m.playTourNamed, { name: tour.steps[0]?.title[locale] ?? tour.id })
                      : m.playTour}
                  </Button>
                ))}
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
                {blocks.map((block, i) => {
                  if (block.kind === "heading") {
                    if (block.level === 1) return null;
                    const Tag = block.level === 2 ? "h3" : "h4";
                    return (
                      <Tag key={i} id={`guide-${block.id}`} className="mt-2 text-base font-semibold">
                        {block.text}
                      </Tag>
                    );
                  }
                  if (block.kind === "paragraph") return <p key={i}>{inline(block.content, close)}</p>;
                  const List = block.ordered ? "ol" : "ul";
                  return (
                    <List
                      key={i}
                      className={`flex flex-col gap-1 pl-5 ${block.ordered ? "list-decimal" : "list-disc"}`}
                    >
                      {block.items.map((item, j) => (
                        <li key={j}>{inline(item, close)}</li>
                      ))}
                    </List>
                  );
                })}
              </article>
            )}

            <div className="mt-auto flex flex-col gap-1 border-t pt-4">
              <label className="flex items-center gap-2 px-3 py-1.5 text-sm">
                <Checkbox checked={!autoTours} onChange={(e) => setAutoTours(!e.target.checked)} />
                {m.autoTours}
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
        if (part.href.startsWith("#")) {
          return (
            <a
              key={i}
              href={part.href}
              className={className}
              onClick={(e) => {
                e.preventDefault();
                document.getElementById(`guide-${part.href.slice(1)}`)?.scrollIntoView({ block: "start" });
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
