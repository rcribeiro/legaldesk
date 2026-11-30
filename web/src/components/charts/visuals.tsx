/**
 * The standard Widget visuals (docs/specs/home-dashboard.md §2, "Charts"): KPI, progress against a target, horizontal bars
 * and a short list, each with its skeleton, empty and error states. Every chart has a text summary (role="img" with
 * aria-label, also linked by aria-describedby) and a table view with the same rows; colour never carries meaning alone.
 */
import { Bar, BarChart, Cell, LabelList, Tooltip, XAxis, YAxis } from "recharts";
import { NavLink } from "react-router";
import { useId, type ReactNode } from "react";

import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import { ChartContainer, ChartTooltipBox } from "./chart";
import { useReducedMotion } from "./use-reduced-motion";
import {
  barSummary,
  categoryLabel,
  clock,
  formatValue,
  OTHERS_KEY,
  progressGeometry,
  spokenDuration,
  type BarData,
  type ProgressData,
  type ValueUnit,
} from "./chart-data";
import { chartMessages } from "./messages";

export type ChartView = "chart" | "table";

function useFormats() {
  const i18n = useI18n(chartMessages);
  return { ...i18n, f: { count: i18n.count, money: i18n.money } };
}

/** A headline number with a caption, e.g. "42:30" over "em 12 casos". */
export function KpiTile({ value, unit, caption }: { value: number; unit: ValueUnit; caption?: ReactNode }) {
  const { f } = useFormats();
  return (
    <div className="flex flex-col gap-1">
      <span className="text-3xl leading-none font-semibold tabular-nums" data-testid="kpi-value">
        {formatValue(unit, value, f)}
      </span>
      {caption && <span className="text-sm text-muted-foreground">{caption}</span>}
    </div>
  );
}

/**
 * Recorded against the full-period target, with a tick at the target to date; the status is an icon and a label
 * ("Na meta" / "Abaixo do esperado"), never colour alone.
 */
export function ProgressTarget({ data, view, title }: { data: ProgressData; view: ChartView; title: string }) {
  const { m, format } = useFormats();
  const summaryId = useId();
  const { filled, tick } = progressGeometry(data);
  const status =
    data.status === "on-target"
      ? m.onTarget
      : `${m.behind}, ${format(m.behindBy, { time: clock(data.behindMinutes) })}`;
  const summary = `${title}: ${format(m.progressSummary, {
    recorded: spokenDuration(data.recordedMinutes),
    target: spokenDuration(data.targetMinutes),
    toDate: spokenDuration(data.targetToDateMinutes),
    status:
      data.status === "on-target"
        ? m.onTarget
        : `${m.behind}, ${format(m.behindBy, { time: spokenDuration(data.behindMinutes) })}`,
  })}`;

  const badge =
    data.status === "on-target" ? (
      <Badge tone="success" className="gap-1" data-testid="progress-status">
        <Icon name="check_circle" size="sm" /> {m.onTarget}
      </Badge>
    ) : (
      <Badge tone="warning" className="gap-1" data-testid="progress-status">
        <Icon name="warning" size="sm" /> {m.behind}
      </Badge>
    );

  if (view === "table") {
    return (
      <div className="flex flex-col gap-2">
        <Table>
          <tbody>
            <tr>
              <Th scope="row">{m.recorded}</Th>
              <Td className="text-right tabular-nums">{clock(data.recordedMinutes)}</Td>
            </tr>
            <tr>
              <Th scope="row">{m.targetToDate}</Th>
              <Td className="text-right tabular-nums">{clock(data.targetToDateMinutes)}</Td>
            </tr>
            <tr>
              <Th scope="row">{m.target}</Th>
              <Td className="text-right tabular-nums">{clock(data.targetMinutes)}</Td>
            </tr>
          </tbody>
        </Table>
        <div>{badge}</div>
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-3">
      <div className="flex items-baseline gap-2">
        <span className="text-3xl leading-none font-semibold tabular-nums" data-testid="progress-recorded">
          {clock(data.recordedMinutes)}
        </span>
        <span className="text-sm text-muted-foreground">/ {clock(data.targetMinutes)}</span>
      </div>
      <div
        role="img"
        aria-label={summary}
        aria-describedby={summaryId}
        className="relative h-3 w-full rounded-full bg-[var(--chart-track)]"
      >
        <div className="h-3 rounded-full bg-[var(--chart-1)]" style={{ width: `${filled}%` }} />
        {tick !== null && (
          <div
            className="absolute -top-1 h-5 w-0.5 rounded-full bg-foreground"
            style={{ left: `calc(${tick}% - 1px)` }}
          />
        )}
      </div>
      <p id={summaryId} className="sr-only">
        {summary}
      </p>
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
        <span>
          {m.targetToDate}: <span className="tabular-nums">{clock(data.targetToDateMinutes)}</span>
        </span>
        <span title={status}>{badge}</span>
      </div>
    </div>
  );
}

/**
 * A figure named by the title and described by the summary (not role="img": the chart inside takes focus). Horizontal bars, largest first, at most 7 plus "Outros", one colour (a single series: the bars are told apart by their
 * labels, ADR-0040 §6), values labelled at the end of each bar. Keyboard: Tab into the chart, then the arrow keys move the
 * tooltip across the bars (Recharts accessibilityLayer).
 */
export function BarWidget({
  data,
  view,
  title,
  countLabel,
  categoryHeader,
}: {
  data: BarData;
  view: ChartView;
  title: string;
  countLabel: (n: number) => string;
  categoryHeader: string;
}) {
  const { m, f } = useFormats();
  const reducedMotion = useReducedMotion();
  const summaryId = useId();
  const rows = data.categories.map((c) => ({ ...c, name: categoryLabel(c, m.others, m.unnamed) }));
  const summary = barSummary(title, data, m, f, countLabel);

  if (view === "table") {
    return (
      <Table aria-label={title} data-testid="bar-table">
        <thead>
          <tr>
            <Th scope="col">{categoryHeader}</Th>
            <Th scope="col" className="text-right">
              {m.value}
            </Th>
          </tr>
        </thead>
        <tbody>
          {rows.map((r) => (
            <tr key={r.key}>
              <Td>
                {r.link ? (
                  <NavLink className="underline-offset-2 hover:underline" to={r.link}>
                    {r.name}
                  </NavLink>
                ) : (
                  r.name
                )}
              </Td>
              <Td className="text-right tabular-nums">{formatValue(data.unit, r.value, f)}</Td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <Th scope="row">{m.total}</Th>
            <Td className="text-right font-semibold tabular-nums">{formatValue(data.unit, data.total, f)}</Td>
          </tr>
        </tfoot>
      </Table>
    );
  }

  return (
    <div role="figure" aria-label={title} aria-describedby={summaryId} data-testid="bar-chart">
      <p id={summaryId} className="sr-only">
        {summary}
      </p>
      <ChartContainer height={rows.length * 32 + 8}>
        <BarChart
          data={rows}
          layout="vertical"
          margin={{ top: 0, right: 48, bottom: 0, left: 0 }}
          accessibilityLayer
          barCategoryGap={4}
        >
          <XAxis type="number" hide domain={[0, "dataMax"]} />
          <YAxis
            type="category"
            dataKey="name"
            width={128}
            tickLine={false}
            axisLine={false}
            tick={{ fontSize: 12 }}
            tickFormatter={(v: string) => (v.length > 20 ? `${v.slice(0, 19)}…` : v)}
          />
          <Tooltip
            cursor={{ fill: "var(--muted)" }}
            isAnimationActive={!reducedMotion}
            content={({ active, payload }) => {
              const row = payload?.[0]?.payload as (typeof rows)[number] | undefined;
              return active && row ? (
                <ChartTooltipBox title={row.name} value={formatValue(data.unit, row.value, f)} />
              ) : null;
            }}
          />
          <Bar dataKey="value" radius={[0, 4, 4, 0]} isAnimationActive={!reducedMotion}>
            {rows.map((r) => (
              <Cell key={r.key} fill={r.key === OTHERS_KEY ? "var(--chart-others)" : "var(--chart-1)"} />
            ))}
            <LabelList
              dataKey="value"
              position="right"
              className="fill-foreground tabular-nums"
              formatter={(v: unknown) => formatValue(data.unit, Number(v), f)}
            />
          </Bar>
        </BarChart>
      </ChartContainer>
    </div>
  );
}

export type ListItem = { key: string; primary: ReactNode; secondary?: ReactNode; trailing?: ReactNode; link?: string };

/** A short list, newest or largest first, at most 8 rows, then "+ n". */
export function ListWidget({
  items,
  more,
  moreLabel,
  moreLink,
}: {
  items: ListItem[];
  more: number;
  moreLabel?: string;
  moreLink?: string | null;
}) {
  const { m, format, count } = useFormats();
  return (
    <div className="flex flex-col gap-1">
      <ul className="flex flex-col divide-y" data-testid="widget-list">
        {items.map((item) => (
          <li key={item.key} className="flex items-center justify-between gap-3 py-1.5 text-sm">
            <div className="flex min-w-0 flex-col">
              {item.link ? (
                <NavLink to={item.link} className="truncate font-semibold underline-offset-2 hover:underline">
                  {item.primary}
                </NavLink>
              ) : (
                <span className="truncate font-semibold">{item.primary}</span>
              )}
              {item.secondary && <span className="truncate text-xs text-muted-foreground">{item.secondary}</span>}
            </div>
            {item.trailing && <div className="shrink-0 tabular-nums">{item.trailing}</div>}
          </li>
        ))}
      </ul>
      {more > 0 &&
        (moreLink ? (
          <NavLink to={moreLink} className="text-sm underline-offset-2 hover:underline">
            {moreLabel ?? format(m.moreItems, { count: count(more) })}
          </NavLink>
        ) : (
          <span className="text-sm text-muted-foreground">
            {moreLabel ?? format(m.moreItems, { count: count(more) })}
          </span>
        ))}
    </div>
  );
}

/** The visual's shape, drawn at once from the layout while the data is on its way. */
export function WidgetSkeleton({ visual }: { visual: string }) {
  const { m } = useFormats();
  const bar = "animate-pulse rounded-xs bg-muted motion-reduce:animate-none";
  return (
    <div role="status" aria-label={m.loading} className="flex flex-col gap-2" data-testid="widget-skeleton">
      {visual === "kpi" || visual === "progress" ? (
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

/** What would appear here and the next step, e.g. "Nenhum lançamento nesta semana. Lançar horas". */
export function WidgetEmpty({ message, action }: { message: string; action?: { label: string; to: string } }) {
  return (
    <div className="flex flex-col items-start gap-2 text-sm text-muted-foreground" data-testid="widget-empty">
      <p>{message}</p>
      {action && (
        <Button asChild variant="outline" size="sm">
          <NavLink to={action.to}>{action.label}</NavLink>
        </Button>
      )}
    </div>
  );
}

/** A Widget that couldn't load: the reason in plain words and a retry, never a stack trace. */
export function WidgetError({ message, onRetry }: { message: string; onRetry?: () => void }) {
  const { m } = useFormats();
  return (
    <div role="alert" className="flex flex-col items-start gap-2 text-sm" data-testid="widget-error">
      <p className="flex items-center gap-1.5">
        <Icon name="error_outline" className="text-[var(--ds-foreground-danger)]" /> {message}
      </p>
      {onRetry && (
        <Button variant="outline" size="sm" onClick={onRetry}>
          <Icon name="refresh" /> {m.tryAgain}
        </Button>
      )}
    </div>
  );
}
