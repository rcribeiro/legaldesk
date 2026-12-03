/**
 * The "Pendências de cadastro" Widget's bars (admin-widgets.tsx), named as the Data Issues screen names them. A chunk of its own:
 * the Data Issues messages (every code's text in three languages) load when this Widget renders, never with the board, which
 * keeps the Home Dashboard under its bundle budget (scripts/check-bundle-budget.mjs).
 */
import { type BarData } from "@/components/charts/chart-data";
import { dataIssueMessages, describeIssue, entityLabel, issueKey } from "@/features/data-issues/messages";
import { type Locale } from "@/i18n/locale";

import { KpiAndBars } from "./admin-widget-views";
import { type RenderArgs } from "./widget-registry";

/**
 * The server's bars are per record type and wording (codes that share one, like the "truncated-*" codes, are already one bar
 * with one link); the browser names them as the Data Issues screen does, and joins any that still share a wording.
 */
function issueBars(data: BarData, locale: Locale): BarData {
  const m = dataIssueMessages[locale];
  const joined = new Map<string, BarData["categories"][number]>();
  for (const c of data.categories) {
    if (c.key === "__others__") {
      joined.set(c.key, c);
      continue;
    }
    const [entity = "", code = ""] = c.key.split(":");
    const key = `${entity}:${issueKey(code)}`;
    const label = `${entityLabel(m, entity)} · ${describeIssue(m, code).label}`;
    const seen = joined.get(key);
    joined.set(key, seen ? { ...seen, value: seen.value + c.value } : { ...c, key, label });
  }
  return { ...data, categories: [...joined.values()] };
}

export default function DataIssueBars({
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
  return (
    <KpiAndBars
      args={{ ...args, data: issueBars(args.data as BarData, args.locale) }}
      caption={caption}
      header={header}
      countLabel={countLabel}
    />
  );
}
