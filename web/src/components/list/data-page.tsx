import { useContext, useState, type ComponentProps, type ReactNode } from "react";
import { createPortal } from "react-dom";

import { cn } from "@/lib/utils";

import { DataPageContextValue as Context, useRestoredScroll } from "./data-page-context";

/**
 * A data page (docs/ux/reference-patterns.md, "One scroll level"): it fills the space under the header (the shell's content box is
 * a column as tall as <main>), its title, filters and tabs stay at the top, one region scrolls (the list, the grid, or a page's
 * panels with its grid), and the pager sits in a footer that is always on screen. Never a page scroll around a grid that scrolls
 * too. `aria-labelledby` (the page's heading) also names the scrolling region.
 */
export function DataPage({ className, children, ...props }: ComponentProps<"section">) {
  const [footer, setFooter] = useState<HTMLDivElement | null>(null);
  const [region, setRegion] = useState<HTMLElement | null>(null);
  return (
    <Context.Provider value={{ footer, region, setRegion, labelledBy: props["aria-labelledby"] }}>
      <section
        // A floor keeps a usable list on a short screen (the page then scrolls in <main>, as any page).
        className={cn("flex min-h-[26rem] flex-[1_1_0] flex-col gap-3 print:block print:h-auto", className)}
        data-page="data"
        {...props}
      >
        {children}
        <div
          ref={setFooter}
          className="shrink-0 border-t bg-background pt-2 empty:hidden print:hidden"
          data-testid="data-page-footer"
        />
      </section>
    </Context.Provider>
  );
}

/**
 * The data page's one scrolling region: everything inside it scrolls together; the rest of the page stays. Focusable and named
 * by the page's heading, so a keyboard User can scroll it; Back returns it to where it was.
 */
export function DataRegion({ className, ...props }: ComponentProps<"div">) {
  const context = useContext(Context);
  useRestoredScroll(context?.region ?? null);
  return (
    <div
      ref={context?.setRegion}
      role="region"
      tabIndex={0}
      aria-labelledby={context?.labelledBy}
      className={cn(
        "min-h-0 flex-1 overflow-auto focus-visible:outline-2 focus-visible:outline-ring print:overflow-visible",
        className,
      )}
      data-testid="data-region"
      {...props}
    />
  );
}

/** Puts its content (the pager, the position) in the data page's footer, always on screen; in place outside a data page. */
export function DataFooter({ children }: { children: ReactNode }) {
  const footer = useContext(Context)?.footer;
  return footer ? createPortal(children, footer) : <>{children}</>;
}
