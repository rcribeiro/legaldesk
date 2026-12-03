import { useState, type ComponentProps } from "react";

import { cn } from "@/lib/utils";

import { useDataPageLabel, useRestoredScroll } from "./data-page-context";

/**
 * A data page's list as its scrolling region (docs/ux/reference-patterns.md, "One scroll level"): it fills the space left and
 * scrolls inside with its header on top (`Th` is sticky), focusable and named by the page's heading, its position kept for Back.
 * The DS grid look of `Table` (components/ui/table.tsx), which stays free of this so pages without lists don't load it.
 */
export function DataTable({ className, ...props }: ComponentProps<"table">) {
  const [element, setElement] = useState<HTMLDivElement | null>(null);
  useRestoredScroll(element);
  return (
    <div
      ref={setElement}
      role="region"
      tabIndex={0}
      aria-labelledby={useDataPageLabel()}
      className="min-h-0 w-full flex-1 overflow-auto rounded-sm border focus-visible:outline-2 focus-visible:outline-ring print:overflow-visible"
      data-scroll="self"
    >
      <table className={cn("w-full text-sm [&_tbody_tr:hover]:bg-muted", className)} {...props} />
    </div>
  );
}
