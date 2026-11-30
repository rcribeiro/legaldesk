/**
 * The views of the billing-clerk and administration Widgets (admin-widgets.tsx registers them): a headline number over the
 * bars, and the migration runs with their status (an icon and a label, never colour alone).
 */
import { type BarData } from "@/components/charts/chart-data";
import { BarWidget, KpiTile, ListWidget } from "@/components/charts/visuals";
import { Badge } from "@/components/ui/badge";
import { Icon } from "@/components/ui/icon";
import { interpolate, INTL_LOCALE, type Locale } from "@/i18n/locale";

import type { RenderArgs } from "./widget-registry";

/** A headline number over the bars ("kpi + bar", spec §4). */
export function KpiAndBars({
  args,
  caption,
  header,
  countLabel,
}: {
  args: RenderArgs;
  caption: string;
  header: string;
  countLabel: (n: number) => string;
}) {
  const data = args.data as BarData;
  return (
    <div className="flex flex-col gap-4">
      <KpiTile value={data.total} unit={data.unit} caption={caption} />
      <BarWidget data={data} view={args.view} title={args.title} categoryHeader={header} countLabel={countLabel} />
    </div>
  );
}

export type MigrationRun = {
  kind: string;
  startedAt: string;
  finishedAt: string;
  status: "accepted" | "ready-for-acceptance" | "ready" | "problems" | "newer-run" | "run-in-progress";
  migrated: number;
  leftBehind: number;
  warnings: number;
  acceptedBy: string | null;
  acceptedAt: string | null;
};

const STATUS_LOOK = {
  accepted: { tone: "success", icon: "check_circle" },
  ready: { tone: "success", icon: "check_circle" },
  "ready-for-acceptance": { tone: "warning", icon: "warning" },
  problems: { tone: "danger", icon: "cancel" },
  "newer-run": { tone: "neutral", icon: "info" },
  "run-in-progress": { tone: "neutral", icon: "schedule" },
} as const;

function when(iso: string, locale: Locale) {
  return new Intl.DateTimeFormat(INTL_LOCALE[locale], { dateStyle: "short", timeStyle: "short" }).format(new Date(iso));
}

/** `messages`: the Widget's text (kind:*, status:*, migrated, leftBehind, warnings, acceptedBy). */
export function MigrationStatus({
  runs,
  locale,
  count,
  messages,
}: {
  runs: MigrationRun[];
  locale: Locale;
  count: (n: number) => string;
  messages: Readonly<Record<string, string>>;
}) {
  const m = messages as Record<string, string>;
  return (
    <ListWidget
      items={runs.map((run) => {
        const look = STATUS_LOOK[run.status];
        const figures = [
          interpolate(m.migrated!, { count: count(run.migrated) }),
          interpolate(m.leftBehind!, { count: count(run.leftBehind) }),
          interpolate(m.warnings!, { count: count(run.warnings) }),
        ].join(" · ");
        return {
          key: run.kind,
          primary: `${m[`kind:${run.kind}`] ?? run.kind} · ${when(run.finishedAt || run.startedAt, locale)}`,
          secondary: (
            <>
              {figures}
              {run.acceptedBy && run.acceptedAt && (
                <>
                  <br />
                  {interpolate(m.acceptedBy!, { name: run.acceptedBy, date: when(run.acceptedAt, locale) })}
                </>
              )}
            </>
          ),
          trailing: (
            <Badge tone={look.tone} className="gap-1" data-testid={`migration-status-${run.kind}`}>
              <Icon name={look.icon} size="sm" /> {m[`status:${run.status}`]}
            </Badge>
          ),
          link: "/migration-report",
        };
      })}
      more={0}
    />
  );
}
