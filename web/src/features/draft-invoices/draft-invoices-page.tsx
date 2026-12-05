import { useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { DataPage } from "@/components/list/data-page";
import { DataTable } from "@/components/list/data-table";
import {
  EmptyState,
  KeysetPager,
  ListError,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { ExportButton } from "@/components/list/sort-filter";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { DateInput } from "@/components/ui/date-input";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Notice } from "@/components/ui/notice";
import { Td, Th } from "@/components/ui/table";
import { cursorStack, type CursorStack } from "@/features/prebills/api";
import { pickers } from "@/features/prebills/pickers";
import { SearchPicker } from "@/features/prebills/search-picker";
import { answerFor, useGet } from "@/features/prebills/use-get";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { documentNumber, draftQuery, stateTone, type DraftInvoicePage, type DraftTab } from "./api";
import { draftMessages } from "./messages";

const FILTER_KEYS = ["tab", "clientId", "from", "to", "number"] as const;
const PAGE_SIZE = 25;
/** At most this many Draft Invoices are issued as Invoices in one request (the server's bound). */
const ISSUE_MAX = 500;

/**
 * Faturamento › Minutas (docs/specs/invoices.md §3.14): status tabs with counts, filters as chips kept in the URL, keyset pages newest
 * first, row "Ações" (Abrir, Ver pré-fatura) and the Export. Amounts only with `billing.view-amounts` (the API sends null otherwise).
 * With `invoices.issue`, a selection of Drafts awaiting approval or approved is issued as Invoices (*Emitir faturas*, plan step 4d:
 * each one's Pre-bill's Drafts together), in the background.
 */
export function DraftInvoicesPage() {
  const navigate = useNavigate();
  const { can } = useAccess();
  const { m, format, date, money } = useI18n(draftMessages);
  const { m: lm } = useI18n(listMessages);
  const [params, setParams] = useSearchParams();
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""])) as Record<
    (typeof FILTER_KEYS)[number],
    string
  >;
  const tab = (values.tab || "awaiting") as DraftTab;
  const amounts = can("billing.view-amounts");
  const canIssue = can("invoices.issue");
  const api = useApiClient();
  const { confirm, dialog: confirmDialog } = useConfirm();
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const [issuing, setIssuing] = useState(false);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [reload, setReload] = useState(0);

  function go(changes: Record<string, string>) {
    const next = new URLSearchParams(params);
    for (const [k, v] of Object.entries(changes)) {
      if (v) next.set(k, v);
      else next.delete(k);
    }
    setParams(next, { replace: true });
  }

  const filters = { clientId: values.clientId, from: values.from, to: values.to, number: values.number };
  const filterKey = FILTER_KEYS.map((k) => values[k]).join("|");
  const [cursors, setCursors] = useState<CursorStack>([]);
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setCursors([]);
    setSelected(new Set());
  }
  const after = cursorStack.current(cursors) ?? "";
  const path = `/api/draft-invoices?${draftQuery(filters, { tab, pageSize: String(PAGE_SIZE), after })}`;
  const result = useGet<DraftInvoicePage>(path, reload);
  const clientName = useApi<{ code: string; person: { name: string } }>(
    values.clientId ? `/api/clients/${values.clientId}` : null,
  );

  // Counts come with the first page only and don't depend on the tab: they stay while the User switches tabs or pages.
  const countsFor = `${values.clientId}|${values.from}|${values.to}|${values.number}`;
  const [counts, setCounts] = useState<{ key: string; value: NonNullable<DraftInvoicePage["counts"]> } | null>(null);
  const fresh = answerFor(result, path, 0);
  if (fresh?.counts && counts?.key !== countsFor) setCounts({ key: countsFor, value: fresh.counts });
  const shown = counts?.key === countsFor ? counts.value : null;
  const tabTotal = shown ? shown[tab] : null;
  const filtered = !!(values.clientId || values.from || values.to || values.number);
  const amount = (value: number | null, currency: string) => (value === null ? m.hidden : money(value, currency));

  const chip = (key: string, label: string, text: string) => (
    <span
      key={key}
      className="inline-flex items-center gap-1 rounded-full border px-3 py-1 text-xs"
      data-testid={`drafts-chip-${key}`}
    >
      {label}: {text}
      <button
        type="button"
        aria-label={format(m.removeFilter, { name: label })}
        className="ml-1 rounded-full hover:bg-muted"
        onClick={() => go({ [key]: "" })}
      >
        <Icon name="close" size="sm" />
      </button>
    </span>
  );

  function issuable(state: string) {
    return state === "AwaitingApproval" || state === "Approved";
  }

  function toggle(id: string, on: boolean) {
    setSelected((current) => {
      const next = new Set(current);
      if (on) next.add(id);
      else next.delete(id);
      return next;
    });
  }

  async function issueSelected() {
    const ok = await confirm({
      title: format(m.issueManyTitle, { n: String(selected.size) }),
      description: m.issueBody,
      confirmLabel: m.issueInvoices,
    });
    if (!ok) return;
    setIssuing(true);
    const r = await api
      .post("/api/draft-invoices/issue-invoices", { draftIds: [...selected] })
      .finally(() => setIssuing(false));
    const code = r.ok ? undefined : (r.code ?? r.problems[0]?.code);
    setBanner(
      r.ok
        ? { kind: "ok", text: m.issueQueued }
        : {
            kind: "error",
            text:
              code === "draft-not-approved" || code === "invalid-state" || code === "items-still-marking"
                ? m[`issueError.${code}`]
                : m.actionError,
          },
    );
    if (r.ok) setSelected(new Set());
    setReload((n) => n + 1);
  }
  return (
    <DataPage aria-labelledby="drafts-heading">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <h1 id="drafts-heading" className="text-xl font-semibold">
            {m.title}
          </h1>
          <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
        </div>
        {can("invoices.view") && (
          <span data-tour="drafts-export">
            <ExportButton
              list="draft-invoices"
              query={draftQuery(filters, { tab: tab === "all" ? "" : tab })}
              count={tabTotal}
            />
          </span>
        )}
      </div>
      {!amounts && (
        <Notice icon="visibility_off" data-testid="drafts-amounts-hidden">
          {m.amountsHidden}
        </Notice>
      )}

      {/* One line of filters: every control has its label above and its help behind the (i) next to the label, so they align. */}
      <div className="flex flex-wrap items-start gap-3" data-tour="drafts-filters">
        {!values.clientId && (
          <Field id="drafts-client" label={m.clientFilter} className="w-64">
            <SearchPicker
              id="drafts-client"
              label={m.clientFilter}
              placeholder={lm.nameOrCode}
              {...pickers.clients}
              onPick={(c) => go({ clientId: c.id })}
            />
          </Field>
        )}
        <Field id="drafts-from" label={m.fromFilter} className="w-44">
          <DateInput value={values.from} onChange={(e) => go({ from: e.target.value })} />
        </Field>
        <Field id="drafts-to" label={m.toFilter} className="w-44">
          <DateInput value={values.to} onChange={(e) => go({ to: e.target.value })} />
        </Field>
        <Field id="drafts-number" label={m.numberFilter} help={m.numberFilterHelp} quietHelp className="w-40">
          <Input
            inputMode="numeric"
            defaultValue={values.number}
            onBlur={(e) => go({ number: e.target.value.replace(/\D/g, "") })}
            onKeyDown={(e) => e.key === "Enter" && go({ number: e.currentTarget.value.replace(/\D/g, "") })}
          />
        </Field>
      </div>
      {filtered && (
        <div className="flex flex-wrap gap-2">
          {values.clientId &&
            chip(
              "clientId",
              m.clientFilter,
              clientName.status === "ok" ? `${clientName.data.code} · ${clientName.data.person.name}` : "…",
            )}
          {values.from && chip("from", m.fromFilter, date(values.from))}
          {values.to && chip("to", m.toFilter, date(values.to))}
          {values.number && chip("number", m.numberFilter, values.number)}
        </div>
      )}

      {canIssue && selected.size > 0 && (
        <div className="flex flex-wrap items-center gap-3 rounded-md border p-2 text-sm" data-tour="drafts-issue-bar">
          <span>{format(m.selectedCount, { n: String(selected.size) })}</span>
          <span title={selected.size > ISSUE_MAX ? format(m.tooManySelected, { max: String(ISSUE_MAX) }) : undefined}>
            <Button
              size="sm"
              disabled={issuing || selected.size > ISSUE_MAX}
              onClick={() => void issueSelected()}
              data-testid="drafts-issue-invoices"
            >
              <Icon name="receipt_long" size="sm" /> {m.issueInvoices}
            </Button>
          </span>
          <Button size="sm" variant="outline" onClick={() => setSelected(new Set())}>
            {m.clearSelection}
          </Button>
        </div>
      )}
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}

      <StatusTabs
        value={tab}
        onChange={(t) => go({ tab: t === "awaiting" ? "" : t })}
        tabs={[
          { value: "awaiting", label: m.tabAwaiting, count: shown?.awaiting },
          { value: "approved", label: m.tabApproved, count: shown?.approved, tone: "success" },
          { value: "invoiced", label: m.tabInvoiced, count: shown?.invoiced, tone: "success" },
          { value: "canceled", label: m.tabCanceled, count: shown?.canceled, tone: "neutral" },
          { value: "all", label: m.tabAll, count: shown?.all },
        ]}
      />

      {result.status === "error" && (
        <ListError message={m.loadError} onClear={() => setParams(new URLSearchParams(), { replace: true })} />
      )}
      {result.status === "ok" && result.data.items.length === 0 ? (
        filtered ? (
          <EmptyState icon="search_off" title={m.emptyFiltered} />
        ) : (
          <EmptyState icon="request_page" title={m.emptyTitle} body={m.emptyBody} />
        )
      ) : (
        result.status !== "error" && (
          <DataTable data-tour="drafts-list">
            <thead>
              <tr>
                {canIssue && (
                  <Th className="w-8">
                    <span className="sr-only">{m.selectColumn}</span>
                  </Th>
                )}
                <Th>{m.number}</Th>
                <Th>
                  {m.client} / {m.payor}
                </Th>
                <Th>{m.prebill}</Th>
                <Th>{m.issueDate}</Th>
                <Th>{m.dueDate}</Th>
                {amounts && <Th className="text-right">{m.net}</Th>}
                <Th>{m.state}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "loading" && <SkeletonRows columns={(amounts ? 8 : 7) + (canIssue ? 1 : 0)} />}
              {result.status === "ok" &&
                result.data.items.map((row) => (
                  <tr key={row.id} className="hover:bg-muted" data-testid="draft-row">
                    {canIssue && (
                      <Td>
                        <input
                          type="checkbox"
                          className="size-4 accent-[var(--primary)]"
                          aria-label={format(m.selectDraft, { number: documentNumber(row) })}
                          title={issuable(row.state) ? undefined : m.notIssuable}
                          disabled={!issuable(row.state)}
                          checked={selected.has(row.id)}
                          onChange={(e) => toggle(row.id, e.target.checked)}
                        />
                      </Td>
                    )}
                    <Td>
                      <Link
                        to={`/draft-invoices/${row.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] tabular-nums hover:underline"
                      >
                        {documentNumber(row)}
                      </Link>
                    </Td>
                    <Td>
                      <span className="block">
                        {row.client.code} · {row.client.name}
                      </span>
                      <span className="block text-xs text-muted-foreground">{row.payorName ?? "—"}</span>
                    </Td>
                    <Td className="tabular-nums">
                      <Link to={`/prebills/${row.prebillId}`} className="hover:underline">
                        {row.prebillNumber}
                      </Link>
                    </Td>
                    <Td className="tabular-nums">{date(row.issueDate)}</Td>
                    <Td className="tabular-nums">{date(row.dueDate)}</Td>
                    {amounts && (
                      <Td className="text-right tabular-nums">
                        {amount(row.net, row.currency)}
                        {row.payorCurrency && row.payorCurrency !== row.currency && (
                          <span className="block text-xs text-muted-foreground">
                            {amount(row.netPayorCurrency, row.payorCurrency)}
                          </span>
                        )}
                      </Td>
                    )}
                    <Td>
                      <Badge tone={stateTone(row.state)}>{m[`state.${row.state}`]}</Badge>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent align="end">
                          <DropdownMenuItem onSelect={() => navigate(`/draft-invoices/${row.id}`)}>
                            <Icon name="open_in_new" size="sm" /> {m.actionOpen}
                          </DropdownMenuItem>
                          <DropdownMenuItem onSelect={() => navigate(`/prebills/${row.prebillId}`)}>
                            <Icon name="receipt_long" size="sm" /> {m.actionPrebill}
                          </DropdownMenuItem>
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                ))}
            </tbody>
          </DataTable>
        )
      )}

      {result.status === "ok" && (
        <KeysetPager
          label={m.pages}
          from={cursors.length * PAGE_SIZE + 1}
          shown={result.data.items.length}
          total={tabTotal}
          hasPrevious={cursorStack.hasPrevious(cursors)}
          hasNext={!!result.data.next}
          onPrevious={() => setCursors((c) => cursorStack.previous(c))}
          onNext={() => setCursors((c) => cursorStack.next(c, result.data.next))}
          previousLabel={m.newer}
          nextLabel={m.older}
        />
      )}
      {confirmDialog}
    </DataPage>
  );
}
