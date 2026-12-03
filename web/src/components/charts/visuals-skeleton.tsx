import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import { chartMessages } from "./messages";

/** The visual's shape, drawn at once from the layout while the data is on its way ("kpi-bars": a headline number over bars). */
export function WidgetSkeleton({ visual }: { visual: string }) {
  const { m } = useI18n(chartMessages);
  const bar = "animate-pulse rounded-xs bg-muted motion-reduce:animate-none";
  return (
    <div role="status" aria-label={m.loading} className="flex flex-col gap-2" data-testid="widget-skeleton">
      {visual === "kpi-bars" ? (
        <>
          <span className={cn(bar, "h-8 w-28")} />
          {[80, 60, 45].map((w) => (
            <span key={w} className={cn(bar, "h-5")} style={{ width: `${w}%` }} />
          ))}
        </>
      ) : visual === "kpi" || visual === "progress" ? (
        <>
          <span className={cn(bar, "h-8 w-28")} />
          {visual === "progress" && <span className={cn(bar, "h-3 w-full rounded-full")} />}
          <span className={cn(bar, "h-3 w-40")} />
        </>
      ) : visual === "list" ? (
        [0, 1, 2].map((i) => <span key={i} className={cn(bar, "h-8 w-full")} />)
      ) : (
        [80, 60, 45, 30].map((w) => <span key={w} className={cn(bar, "h-5")} style={{ width: `${w}%` }} />)
      )}
    </div>
  );
}
