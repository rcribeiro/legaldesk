import { Fragment, useEffect, useState } from "react";
import { Link } from "react-router";

import { DataPage } from "@/components/list/data-page";
import { DataTable } from "@/components/list/data-table";
import {
  EmptyState,
  KeysetPager,
  KeysetRestartNotice,
  ListError,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import { useKeysetUrl, useListUrl } from "@/components/list/use-list-url";
import { Icon } from "@/components/ui/icon";
import { Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import {
  AMOUNT_FIELDS,
  describeDetail,
  isCheckCode,
  subjectHref,
  tabOf,
  type DetailPart,
  type IntegrityFinding,
  type IntegrityPage,
  type IntegrityTab,
} from "./findings";
import { billingIntegrityMessages } from "./messages";

type M = (typeof billingIntegrityMessages)["en"];
const has = (m: M, key: string): key is keyof M => key in m;

/**
 * Administração › Integridade do faturamento (docs/specs/billing-integrity-check.md §3): what the nightly billing integrity check
 * found, by tab (open: seen on two runs in a row; to confirm: seen once; resolved), with the last run and each finding's detail in
 * words. Read-only: no User caused a finding and none can fix it here; the page says to contact support with the check's code.
 * Keyset pages (never OFFSET, ADR-0048) in a data page: one scroll, the pager always on screen.
 */
export function BillingIntegrityPage() {
  const { m, format, dateTime, count } = useI18n(billingIntegrityMessages);
  const { params, go, clearAll } = useListUrl();
  const keyset = useKeysetUrl();
  const tab = tabOf(params.get("tab"));
  const pageSize = Math.min(100, Math.max(25, Number(params.get("pageSize")) || 50));
  const result = useApi<IntegrityPage>(
    `/api/billing/integrity-findings?tab=${tab}&pageSize=${pageSize}${keyset.after ? `&after=${encodeURIComponent(keyset.after)}` : ""}`,
  );
  const first = result.status === "ok" ? keyset.withSummary(result.data) : null;
  const [expanded, setExpanded] = useState<string | null>(null);

  // A cursor the API no longer reads (a bookmarked later page) goes back to the first page, and says so.
  const badCursor = keyset.after !== "" && result.status === "error" && result.message.includes("HTTP 400");
  const { restart } = keyset;
  useEffect(() => {
    if (badCursor) restart();
  }, [badCursor, restart]);

  const checkLabel = (code: string) => {
    if (isCheckCode(code)) return { label: m[`check.${code}`], help: m[`help.${code}`] };
    return { label: format(m.unknownCheck, { code }), help: m.unknownCheckHelp };
  };
  const kindLabel = (kind: string) => {
    const key = `kind.${kind}`;
    return has(m, key) ? m[key] : kind;
  };
  const tabs: { value: IntegrityTab; label: string; title: string; count?: number; tone?: "success" }[] = [
    { value: "open", label: m.tabOpen, title: m.tabOpenHelp, count: first?.counts?.open },
    { value: "pending", label: m.tabPending, title: m.tabPendingHelp, count: first?.counts?.pending },
    {
      value: "resolved",
      label: m.tabResolved,
      title: m.tabResolvedHelp,
      count: first?.counts?.resolved,
      tone: "success",
    },
  ];
  const empty = {
    open: { title: m.emptyOpenTitle, body: m.emptyOpenBody, icon: "task_alt" },
    pending: { title: m.emptyPendingTitle, body: m.emptyPendingBody, icon: "hourglass_empty" },
    resolved: { title: m.emptyResolvedTitle, body: m.emptyResolvedBody, icon: "history" },
  }[tab];
  const columns = tab === "resolved" ? 6 : 5;
  const lastRun = first?.lastRun ?? null;
  const noRunYet = result.status === "ok" && !keyset.hasPrevious && lastRun === null;

  return (
    <DataPage aria-labelledby="billing-integrity-heading">
      <div>
        <h1 id="billing-integrity-heading" className="text-xl font-semibold">
          {m.title}
        </h1>
        <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
      </div>

      <p
        className="flex max-w-3xl items-start gap-2 rounded-sm border bg-muted px-3 py-2 text-sm"
        data-tour="billing-integrity-note"
      >
        <Icon name="info" size="sm" className="mt-0.5 shrink-0 text-[var(--ds-foreground-brand)]" />
        <span>{m.note}</span>
      </p>

      <div data-tour="billing-integrity-last-run" role="status" className="text-sm">
        {lastRun ? (
          <>
            <p className="tabular-nums">
              {lastRun.endedAt
                ? format(m.lastRun, {
                    when: dateTime(lastRun.endedAt),
                    checked: count(lastRun.checked),
                    found: count(lastRun.found),
                    resolved: count(lastRun.resolved),
                  })
                : format(m.running, { when: dateTime(lastRun.startedAt) })}
            </p>
            {lastRun.endedAt && lastRun.dropped > 0 && (
              <p className="text-xs font-semibold text-[var(--ds-foreground-danger)]">
                {format(m.lastRunDropped, { dropped: count(lastRun.dropped) })}
              </p>
            )}
            {lastRun.endedAt && lastRun.skipped > 0 && (
              <p className="text-xs text-muted-foreground">
                {format(m.lastRunSkipped, { skipped: count(lastRun.skipped) })}
              </p>
            )}
          </>
        ) : noRunYet ? (
          <EmptyState icon="schedule" title={m.noRunTitle} body={m.noRunBody} />
        ) : result.status === "loading" ? (
          <span className="block h-4 w-96 max-w-full animate-pulse rounded-xs bg-muted" aria-hidden />
        ) : null}
      </div>

      <div data-tour="billing-integrity-tabs">
        <StatusTabs value={tab} onChange={(t) => go({ tab: t === "open" ? "" : t, page: "" })} tabs={tabs} />
      </div>

      <KeysetRestartNotice show={keyset.restarted} />
      {result.status === "error" && !badCursor && <ListError message={result.message} onClear={clearAll} />}

      {result.status === "ok" && result.data.items.length === 0 && !keyset.hasPrevious ? (
        noRunYet && tab !== "resolved" ? null : (
          <EmptyState icon={empty.icon} title={empty.title} body={empty.body} />
        )
      ) : result.status === "error" ? null : (
        <>
          <DataTable data-tour="billing-integrity-list">
            <thead>
              <tr>
                <Th>{m.check}</Th>
                <Th>{m.subject}</Th>
                <Th>{m.firstSeen}</Th>
                <Th>{m.lastSeen}</Th>
                <Th className="text-right">{m.occurrences}</Th>
                {tab === "resolved" && <Th>{m.resolvedAt}</Th>}
              </tr>
            </thead>
            <tbody>
              {result.status !== "ok" ? (
                <SkeletonRows columns={columns} />
              ) : (
                result.data.items.map((f) => {
                  const { label, help } = checkLabel(f.checkCode);
                  const open = expanded === f.id;
                  const detailId = `finding-${f.id}`;
                  return (
                    <Fragment key={f.id}>
                      <tr>
                        <Td className="py-1.5 align-top">
                          <span className="font-semibold">{label}</span>
                          <span className="block text-xs text-muted-foreground">{help}</span>
                          <span className="mt-0.5 flex flex-wrap items-center gap-2 text-xs">
                            <span className="text-muted-foreground">
                              {m.code}: <code className="font-mono">{f.checkCode}</code>
                            </span>
                            <button
                              type="button"
                              aria-expanded={open}
                              aria-controls={detailId}
                              onClick={() => setExpanded(open ? null : f.id)}
                              className="inline-flex items-center gap-0.5 text-[var(--ds-foreground-brand)] hover:underline"
                            >
                              <Icon name={open ? "expand_less" : "expand_more"} size="sm" />
                              {open ? m.hideDetails : m.showDetails}
                            </button>
                          </span>
                        </Td>
                        <Td className="py-1.5 align-top">
                          <Subject finding={f} kindLabel={kindLabel(f.subjectKind)} />
                        </Td>
                        <Td className="py-1.5 align-top tabular-nums">{dateTime(f.firstSeenAt)}</Td>
                        <Td className="py-1.5 align-top tabular-nums">{dateTime(f.lastSeenAt)}</Td>
                        <Td className="py-1.5 text-right align-top tabular-nums">{count(f.occurrences)}</Td>
                        {tab === "resolved" && (
                          <Td className="py-1.5 align-top tabular-nums">
                            {f.resolvedAt ? dateTime(f.resolvedAt) : "—"}
                          </Td>
                        )}
                      </tr>
                      {open && (
                        <tr id={detailId} className="bg-muted">
                          <Td colSpan={columns} className="py-2">
                            <section aria-label={format(m.detailsOf, { code: f.checkCode })}>
                              <Detail detail={f.detail} />
                            </section>
                          </Td>
                        </tr>
                      )}
                    </Fragment>
                  );
                })
              )}
            </tbody>
          </DataTable>
          {result.status === "ok" && (
            <KeysetPager
              from={keyset.from}
              shown={result.data.items.length}
              hasPrevious={keyset.hasPrevious}
              hasNext={result.data.next !== null}
              onPrevious={() => keyset.previous(pageSize)}
              onNext={() => {
                if (result.data.next)
                  keyset.next(result.data.next, result.data.items.length, {
                    counts: first?.counts,
                    lastRun: first?.lastRun,
                  });
              }}
              label={m.pages}
              pageSize={pageSize}
              onPageSize={(size) => go({ pageSize: String(Math.max(25, size)), page: "" })}
            />
          )}
        </>
      )}
    </DataPage>
  );
}

/** The finding's subject: its kind and number, linking to its page where there is one. */
function Subject({ finding, kindLabel }: { finding: IntegrityFinding; kindLabel: string }) {
  const { m, format } = useI18n(billingIntegrityMessages);
  const text = finding.subjectNumber !== null ? `${kindLabel} ${finding.subjectNumber}` : kindLabel;
  const href = subjectHref(finding.subjectKind, finding.subjectId);
  return href ? (
    <Link
      to={href}
      aria-label={format(m.openSubject, { subject: text })}
      className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
    >
      {text}
    </Link>
  ) : (
    <span className="font-semibold">{text}</span>
  );
}

/** A finding's detail in words: amounts side by side, missing numbers as a list, the rest as labelled values. */
function Detail({ detail }: { detail: unknown }) {
  const { m, format, number, count } = useI18n(billingIntegrityMessages);
  const parts = describeDetail(detail);
  if (parts.length === 0) return <p className="text-sm text-muted-foreground">{m.noDetail}</p>;
  // The detail carries no currency: amounts show with the language's decimals, as the documents they come from.
  const amount = (v: number) => number(v, 2);
  const word = (key: string) => (has(m, key) ? m[key] : key);
  const value = (p: DetailPart) => {
    switch (p.kind) {
      case "money":
        return amount(p.value);
      case "count":
        return count(p.value);
      case "number":
        return String(p.value);
      case "code":
        return word(`${p.key}.${p.value}`) === `${p.key}.${p.value}` ? p.value : word(`${p.key}.${p.value}`);
      default:
        return "value" in p ? String(p.value) : "";
    }
  };
  return (
    <div className="flex flex-col gap-3 text-sm">
      {parts.map((p, i) => {
        if (p.kind === "amounts")
          return (
            <table key={i} className="w-auto text-sm">
              <thead>
                <tr className="text-xs text-muted-foreground">
                  <th scope="col" className="pr-6 text-left font-semibold">
                    {m.amount}
                  </th>
                  <th scope="col" className="pr-6 text-right font-semibold">
                    {m.stored}
                  </th>
                  <th scope="col" className="pr-6 text-right font-semibold">
                    {p.against ? word(`against.${p.against}`) : m.compared}
                  </th>
                </tr>
              </thead>
              <tbody>
                {AMOUNT_FIELDS.map((f) => {
                  const differs = p.stored[f] !== p.sum[f];
                  return (
                    <tr key={f} className={differs ? "font-semibold" : undefined}>
                      <th scope="row" className="pr-6 text-left font-normal">
                        {m[f]}
                        {differs && (
                          <span className="ml-1 text-xs text-[var(--ds-foreground-danger)]">({m.differs})</span>
                        )}
                      </th>
                      <td className="pr-6 text-right tabular-nums">{amount(p.stored[f])}</td>
                      <td className="pr-6 text-right tabular-nums">{amount(p.sum[f])}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          );
        if (p.kind === "ranges")
          return (
            <div key={i}>
              <p className="text-xs font-semibold text-muted-foreground">{word(p.key)}</p>
              <ul className="mt-1 flex flex-wrap gap-x-3 gap-y-1 font-mono text-xs">
                {p.values.map(([from, to]) => (
                  <li key={from}>{from === to ? String(from) : `${from}–${to}`}</li>
                ))}
              </ul>
              <p className="mt-1 text-xs text-muted-foreground">
                {format(m.rangesMore, { shown: count(p.values.length), total: count(p.total) })}
              </p>
            </div>
          );
        if (p.kind === "numbers" || p.kind === "ids")
          return (
            <div key={i}>
              <p className="text-xs font-semibold text-muted-foreground">{word(p.key)}</p>
              <ul className="mt-1 flex flex-wrap gap-x-3 gap-y-1 font-mono text-xs">
                {p.values.map((v) => (
                  <li key={String(v)}>{String(v)}</li>
                ))}
              </ul>
              {p.total > p.values.length && (
                <p className="mt-1 text-xs text-muted-foreground">
                  {format(p.kind === "numbers" ? m.missingMore : m.entriesMore, {
                    shown: count(p.values.length),
                    total: count(p.total),
                  })}
                </p>
              )}
            </div>
          );
        if (p.kind === "payors")
          return (
            <div key={i}>
              <p className="text-xs font-semibold text-muted-foreground">{m.payors}</p>
              <ul className="mt-1 list-disc pl-5">
                {p.values.map((v) => (
                  <li key={v.payorPosition}>
                    {format(m.payorLine, { position: String(v.payorPosition), count: count(v.count) })}
                  </li>
                ))}
              </ul>
            </div>
          );
        return (
          <p key={i}>
            <span className="text-muted-foreground">{p.key ? `${word(p.key)}: ` : ""}</span>
            <span className={p.kind === "id" || p.kind === "other" ? "font-mono text-xs break-all" : "tabular-nums"}>
              {value(p)}
            </span>
          </p>
        );
      })}
    </div>
  );
}
