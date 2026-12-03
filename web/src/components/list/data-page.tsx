import { useContext, useState, type ComponentProps, type ReactNode } from "react";
import { createPortal } from "react-dom";

import { cn } from "@/lib/utils";

import { DataPageContextValue as Context } from "./data-page-context";

/**
 * A data page (docs/ux/reference-patterns.md, "One scroll level"): it fills the viewport under the header, its title, filters and
 * tabs stay at the top, one region scrolls (the list, the grid, or a page's panels with its grid), and the pager sits in a footer
 * that is always on screen. Never a page scroll around a grid that scrolls too.
 */
export function DataPage({ className, children, ...props }: ComponentProps<"section">) {
  const [footer, setFooter] = useState<HTMLDivElement | null>(null);
  const [region, setRegion] = useState<HTMLElement | null>(null);
  return (
    <Context.Provider value={{ footer, region, setRegion }}>
      <section
        // The viewport less the 50 px header and the shell's padding (py-4, md:py-5); a floor keeps a usable list on a short screen.
        className={cn(
          "flex h-[calc(100svh-50px-2rem)] min-h-[26rem] flex-col gap-3 md:h-[calc(100svh-50px-2.5rem)] print:block print:h-auto",
          className,
        )}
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

/** The data page's one scrolling region: everything inside it scrolls together; the rest of the page stays. */
export function DataRegion({ className, ...props }: ComponentProps<"div">) {
  const context = useContext(Context);
  return (
    <div
      ref={context?.setRegion}
      className={cn("min-h-0 flex-1 overflow-auto print:overflow-visible", className)}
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
