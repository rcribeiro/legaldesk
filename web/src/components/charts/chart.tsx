/**
 * Recharts (MIT) container themed from the DS chart tokens (ADR-0040 §6). Adapted from shadcn/ui's `chart` component (MIT):
 * the series colours come from `--chart-*` tokens, text from text tokens, and animation stops under
 * prefers-reduced-motion. Only the Home Dashboard route imports this file, so Recharts loads only there.
 */
import * as React from "react";
import { ResponsiveContainer } from "recharts";

import { cn } from "@/lib/utils";

/** Fills its parent with a responsive Recharts surface; axis and grid text take the muted text token. */
export function ChartContainer({
  className,
  height,
  children,
  ...props
}: React.ComponentProps<"div"> & { height: number; children: React.ReactElement }) {
  return (
    <div
      data-slot="chart"
      className={cn(
        "w-full text-xs [&_.recharts-cartesian-axis-tick_text]:fill-muted-foreground [&_.recharts-label]:fill-foreground [&_.recharts-surface]:outline-hidden [&_.recharts-wrapper]:outline-hidden",
        className,
      )}
      style={{ height }}
      {...props}
    >
      <ResponsiveContainer width="100%" height="100%" minWidth={0}>
        {children}
      </ResponsiveContainer>
    </div>
  );
}

/**
 * Tooltip body: the category and its formatted value, in text tokens (never the series colour). A polite live region, so
 * the bar reached with the arrow keys (Recharts accessibilityLayer) is read out.
 */
export function ChartTooltipBox({ title, value }: { title: string; value: string }) {
  return (
    <div
      role="status"
      aria-live="polite"
      className="rounded-sm border bg-card px-2.5 py-1.5 text-xs text-card-foreground shadow-xs"
    >
      <div className="font-semibold">{title}</div>
      <div className="tabular-nums">{value}</div>
    </div>
  );
}
