import * as React from "react";

import { cn } from "@/lib/utils";

/**
 * DS "grid": tertiary header band, 14 px semibold labels, 40 px rows with a hover tint (docs/ux/ds-fidelity.md).
 * `scroll="page"` when a data page's region around it scrolls (no scroller of its own, so the sticky header sticks to that
 * region); a data page's list that is itself the region is a `DataTable` (components/list/data-table.tsx). Otherwise a table only
 * scrolls sideways on a narrow screen (docs/ux/reference-patterns.md, "One scroll level").
 */
function Table({ className, scroll, ...props }: React.ComponentProps<"table"> & { scroll?: "page" }) {
  return (
    <div className={cn("w-full rounded-sm border", scroll === "page" ? "" : "overflow-x-auto")} data-scroll={scroll}>
      <table className={cn("w-full text-sm [&_tbody_tr:hover]:bg-muted", className)} {...props} />
    </div>
  );
}

function Th({ className, ...props }: React.ComponentProps<"th">) {
  return (
    <th
      className={cn(
        "sticky top-0 z-[1] h-10 border-b bg-grid-header px-3 py-2 text-left align-middle text-sm font-semibold whitespace-nowrap text-foreground",
        className,
      )}
      {...props}
    />
  );
}

function Td({ className, ...props }: React.ComponentProps<"td">) {
  return <td className={cn("h-10 border-t px-3 py-1.5 align-middle", className)} {...props} />;
}

export { Table, Td, Th };
