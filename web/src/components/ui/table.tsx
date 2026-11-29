import * as React from "react";

import { cn } from "@/lib/utils";

/** DS "grid": tertiary header band, 14 px semibold labels, 40 px rows with a hover tint (docs/ux/ds-fidelity.md). */
function Table({ className, ...props }: React.ComponentProps<"table">) {
  return (
    <div className="w-full overflow-x-auto rounded-sm border">
      <table className={cn("w-full text-sm [&_tbody_tr:hover]:bg-muted", className)} {...props} />
    </div>
  );
}

function Th({ className, ...props }: React.ComponentProps<"th">) {
  return (
    <th
      className={cn(
        "h-10 border-b bg-grid-header px-3 py-2 text-left align-middle text-sm font-semibold whitespace-nowrap text-foreground",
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
