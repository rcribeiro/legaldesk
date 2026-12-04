import { Link, useNavigate } from "react-router";

import { DataPage } from "@/components/list/data-page";
import { DataTable } from "@/components/list/data-table";
import {
  EmptyState,
  FilterBar,
  ListError,
  ResultCount,
  KeysetPager,
  KeysetRestartNotice,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import { useAccess } from "@/auth/access";
import { accessMessages } from "@/auth/access-messages";
import type { FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useCursorRecovery, useKeysetUrl, useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { dataIssueMessages } from "@/features/data-issues/messages";
import { IssuesBadge } from "@/features/data-issues/issues-badge";

import type { ItemKind } from "@/features/billing-arrangements/api";
import { billingMessages } from "@/features/billing-arrangements/messages";
import { useArrangementFilter } from "@/features/billing-arrangements/use-arrangement-filter";
import { useProfessionalFilter, type ProfessionalRef } from "@/features/professionals/professional-ref";
import { useMatterFilter } from "@/features/time-entries/matter-filter";
import { entryName } from "@/features/reference-lists/reference-lists";
import type { EntryRef } from "@/features/reference-lists/entry-ref";
import { useEntryFilter } from "@/features/reference-lists/use-entry-filter";

import { matterMessages } from "./messages";

type MatterPage = {
  /** A search of common words only (a surname): the matches among the first Matters its words find, not all of them. */
  partial?: boolean;
  items: {
    id: string;
    code: string;
    number: string;
    title: string;
    clientId: string;
    clientCode: string;
    clientName: string;
    status: string;
    active: boolean;
    timeEntriesBlocked: boolean;
    expensesBlocked: boolean;
    openedOn: string;
    openIssues: number;
    responsiblePartner: ProfessionalRef | null;
    requestingProfessional: ProfessionalRef | null;
    originatingProfessional: ProfessionalRef | null;
    reviewerProfessional: ProfessionalRef | null;
    office: EntryRef | null;
    practiceArea: EntryRef | null;
    practiceSubarea: EntryRef | null;
    /** The Parent Matter ("Caso principal"): a child is billed by its parent's arrangements. */
    parentMatter: { id: string; code: string; title: string } | null;
    /** Only with billing-arrangements.view: the arrangements that bill the Matter this month, with the kinds each bills. */
    billingArrangements?: { id: string; code: string; name: string; active: boolean; kinds: ItemKind[] }[] | null;
  }[];
  /** Counted on the first page only (or with count=true): null on the next ones, which keep the first page's. */
  total: number | null;
  /** The cursor of the next page (after=), null on the last one: keyset pages, never OFFSET (ADR-0048). */
  next: string | null;
  pageSize: number;
  counts: { open: number; closed: number; all: number } | null;
};

const FILTER_KEYS = ["search", "status", "clientId", "blocked", "active", "confidential", "withIssues"] as const;

/** Matters list, optionally for one Client (?clientId=), following docs/ux/reference-patterns.md (List pages). */
export function MattersPage() {
  const { can } = useAccess();
  const { m: am } = useI18n(accessMessages);
  const records = can("time-entries.record") || can("time-entries.record-for-others");
  const { m, date, locale } = useI18n(matterMessages);
  const name = (entry: EntryRef | null) => (entry ? entryName(entry, locale) : "");
  const { m: dm } = useI18n(dataIssueMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: bm } = useI18n(billingMessages);
  const arrangements = can("billing-arrangements.view");
  const navigate = useNavigate();
  const { params, sort, conditions, go, setSort, isDefaultSort, clearAll, api } =
    useListUrl("clientName,clientCode,number");
  const referenceFilters = {
    responsiblePartnerId: useProfessionalFilter("responsiblePartnerId", m.responsiblePartner, conditions),
    requestingProfessionalId: useProfessionalFilter("requestingProfessionalId", m.requestingProfessional, conditions),
    originatingProfessionalId: useProfessionalFilter(
      "originatingProfessionalId",
      m.originatingProfessional,
      conditions,
    ),
    reviewerProfessionalId: useProfessionalFilter("reviewerProfessionalId", m.reviewerProfessional, conditions),
    // Responsible Partner, Matter Reviewer or Other Reviewer (time-review-by-matter.md §3.1).
    reviewerAny: { ...useProfessionalFilter("reviewerAny", m.reviewerAny, conditions), nullable: false },
    officeId: useEntryFilter("offices", "officeId", m.office, conditions),
    practiceAreaId: useEntryFilter("practice-areas", "practiceAreaId", m.practiceArea, conditions),
    practiceSubareaId: useEntryFilter("practice-subareas", "practiceSubareaId", m.practiceSubarea, conditions),
  };
  const parentFilter = { ...useMatterFilter("parentMatterId", m.parentMatter, conditions), nullable: true };
  const arrangementFilter = useArrangementFilter("billingArrangementId", m.billingArrangements, conditions);
  const keyset = useKeysetUrl();
  const pageSize = Number(params.get("pageSize") ?? "25");
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""]));
  const filters = new URLSearchParams(Object.fromEntries(Object.entries(values).filter(([, v]) => v))).toString();
  const result = useApi<MatterPage>(`/api/matters?pageSize=${pageSize}&${filters}${api}${keyset.api}`);
  const page = result.status === "ok" ? keyset.withSummary(result.data) : null;
  const recovery = useCursorRecovery(result, keyset);
  const partial = result.status === "ok" && result.data.partial === true;
  const clientId = values.clientId ?? "";
  const filtered = FILTER_KEYS.some((k) => k !== "status" && k !== "clientId" && values[k]) || conditions.length > 0;
  const yesNo = [
    { value: "true", label: m.yes },
    { value: "false", label: m.no },
  ];
  const advanced: FilterField[] = [
    { key: "code", label: m.code, type: "code" },
    { key: "number", label: m.number, type: "code" },
    { key: "title", label: m.title, type: "text" },
    { key: "clientCode", label: `${m.client} (${lm.code})`, type: "code" },
    { key: "clientName", label: m.client, type: "text" },
    { key: "openedOn", label: m.openedOn, type: "date" },
    { key: "closedOn", label: m.closedOn, type: "date", nullable: true },
    { key: "active", label: m.active, type: "boolean" },
    { key: "timeEntriesBlocked", label: m.timeEntriesBlocked, type: "boolean" },
    { key: "expensesBlocked", label: m.expensesBlocked, type: "boolean" },
    { key: "confidential", label: m.confidential, type: "boolean" },
    { key: "openIssues", label: dm.issuesFilter, type: "number" },
    ...Object.values(referenceFilters),
    parentFilter,
    ...(arrangements ? [arrangementFilter] : []),
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );

  return (
    <DataPage aria-labelledby="matters-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="matters-heading" className="mr-auto text-xl font-semibold">
          {clientId ? m.clientMatters : m.matters}
        </h1>
        <ExportButton list="matters" query={`${filters}${api}`} count={page ? page.total : null} />
        {can("matters.edit") && (
          <Button asChild data-tour="new-matter">
            <Link to={clientId ? `/matters/new?clientId=${clientId}` : "/matters/new"}>
              <Icon name="add" /> {m.newMatter}
            </Link>
          </Button>
        )}
      </div>

      <FilterBar
        search={values.search ?? ""}
        placeholder={m.search}
        values={values}
        onChange={go}
        advanced={{ fields: advanced, conditions }}
        filters={[
          {
            key: "blocked",
            label: m.blockedFilter,
            options: [
              { value: "true", label: m.withBlock },
              { value: "false", label: m.withoutBlock },
            ],
          },
          { key: "active", label: m.activeFilter, options: yesNo },
          { key: "confidential", label: m.confidential, options: yesNo },
          { key: "withIssues", label: dm.issuesFilter, options: [{ value: "true", label: dm.withIssues }] },
        ]}
      />

      <StatusTabs
        value={values.status ?? ""}
        onChange={(status) => go({ status, page: "" })}
        tabs={[
          {
            value: "Open",
            label: m.statusOpen,
            count: page?.counts?.open,
            atLeast: partial,
            tone: "success",
          },
          {
            value: "Closed",
            label: m.statusClosed,
            count: page?.counts?.closed,
            atLeast: partial,
          },
          {
            value: "",
            label: lm.all,
            count: page?.counts?.all,
            atLeast: partial,
          },
        ]}
      />

      <KeysetRestartNotice show={recovery.restarted} />
      {result.status === "error" && !recovery.invalid && (
        <ListError message={result.message} problems={result.problems} onClear={clearAll} />
      )}
      <ResultCount count={page ? page.total : null} atLeast={partial} />
      {partial && <p className="text-sm text-muted-foreground">{m.partialSearch}</p>}
      {page?.counts?.all === 0 && !filtered ? (
        <EmptyState
          icon="create_new_folder"
          title={m.firstTitle}
          body={m.firstBody}
          action={
            can("matters.edit") && (
              <Button asChild>
                <Link to={clientId ? `/matters/new?clientId=${clientId}` : "/matters/new"}>
                  <Icon name="add" /> {m.newMatter}
                </Link>
              </Button>
            )
          }
        />
      ) : result.status === "ok" && result.data.items.length === 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <>
          <DataTable>
            <thead>
              <tr>
                {th("clientName", m.client)}
                {th("code", m.code)}
                {th("title", m.title)}
                {th("parentMatterId", m.parentMatter)}
                <Th>{m.responsiblePartner}</Th>
                {th("officeId", m.office)}
                {th("practiceAreaId", m.practiceArea)}
                {arrangements && <Th>{m.billingArrangements}</Th>}
                {th("status", m.status)}
                {th("openedOn", m.openedOn)}
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "error" ? null : result.status !== "ok" ? (
                <SkeletonRows columns={arrangements ? 11 : 10} />
              ) : (
                result.data.items.map((x) => (
                  <tr key={x.id} className={x.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                    <Td>
                      <span className="tabular-nums">{x.clientCode}</span> · {x.clientName}
                    </Td>
                    <Td className="tabular-nums">{x.code}</Td>
                    <Td>
                      <Link
                        to={`/matters/${x.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                      >
                        {x.title}
                      </Link>
                      <IssuesBadge count={x.openIssues} />
                    </Td>
                    <Td className="tabular-nums" title={x.parentMatter?.title}>
                      {x.parentMatter && (
                        <Link to={`/matters/${x.parentMatter.id}`} className="hover:underline">
                          {x.parentMatter.code}
                        </Link>
                      )}
                    </Td>
                    <Td title={x.responsiblePartner?.name}>{x.responsiblePartner?.initials}</Td>
                    <Td>{name(x.office)}</Td>
                    <Td>
                      {name(x.practiceArea)}
                      {x.practiceSubarea && (
                        <span className="block text-xs text-muted-foreground">{name(x.practiceSubarea)}</span>
                      )}
                    </Td>
                    {arrangements && (
                      <Td>
                        {x.billingArrangements?.length ? (
                          <ul className="flex flex-col gap-0.5">
                            {x.billingArrangements.map((a) => (
                              <li key={a.id}>
                                <Link
                                  to={`/billing-arrangements/${a.id}`}
                                  className={a.active ? "hover:underline" : "text-muted-foreground hover:underline"}
                                >
                                  {a.name}
                                </Link>
                                {x.billingArrangements!.length > 1 && (
                                  <span className="text-xs text-muted-foreground">
                                    {" "}
                                    ({a.kinds.map((k) => bm[`kind.${k}`]).join(", ")})
                                  </span>
                                )}
                              </li>
                            ))}
                          </ul>
                        ) : (
                          <span className="text-muted-foreground">{m.noArrangement}</span>
                        )}
                      </Td>
                    )}
                    <Td>
                      <span className="flex flex-wrap gap-1">
                        <Badge tone={x.status === "Closed" ? "neutral" : "success"}>
                          {x.status === "Closed" ? m.statusClosed : m.statusOpen}
                        </Badge>
                        {x.timeEntriesBlocked && <Badge tone="warning">{m.timeEntriesBlocked}</Badge>}
                        {x.expensesBlocked && <Badge tone="warning">{m.expensesBlocked}</Badge>}
                        {!x.active && <Badge>{m.inactive}</Badge>}
                      </span>
                    </Td>
                    <Td className="tabular-nums">{date(x.openedOn)}</Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => navigate(`/matters/${x.id}`)}>
                            <Icon name="edit" size="sm" /> {m.open}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={x.timeEntriesBlocked || !records}
                            onSelect={() => navigate(`/time-entries/new?matterId=${x.id}`)}
                          >
                            <Icon name="more_time" size="sm" /> {m.recordTime}
                            {(x.timeEntriesBlocked || !records) && (
                              <span className="text-xs">— {records ? m.recordTimeBlocked : am.notPermitted}</span>
                            )}
                          </DropdownMenuItem>
                          <DropdownMenuItem onSelect={() => navigate(`/matters?clientId=${x.clientId}`)}>
                            <Icon name="folder_open" size="sm" /> {m.clientMatters}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={!can("matters.edit")}
                            onSelect={() => navigate(`/matters/new?clientId=${x.clientId}`)}
                          >
                            <Icon name="create_new_folder" size="sm" /> {m.newMatter}
                            {!can("matters.edit") && <span className="text-xs">— {am.notPermitted}</span>}
                          </DropdownMenuItem>
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                ))
              )}
            </tbody>
          </DataTable>
          {result.status === "ok" && (
            <KeysetPager
              from={keyset.from}
              shown={result.data.items.length}
              total={page?.total}
              hasPrevious={keyset.hasPrevious}
              hasNext={result.data.next !== null}
              onPrevious={() => keyset.previous(pageSize)}
              onNext={() => {
                if (result.data.next)
                  keyset.next(result.data.next, result.data.items.length, { total: page?.total, counts: page?.counts });
              }}
              label={lm.pages}
              pageSize={pageSize}
              onPageSize={(size) => go({ pageSize: String(size), page: "" })}
            />
          )}
        </>
      )}
    </DataPage>
  );
}
