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

import { useProfessionalFilter, type ProfessionalRef } from "@/features/professionals/professional-ref";
import { entryName } from "@/features/reference-lists/reference-lists";
import type { EntryRef } from "@/features/reference-lists/entry-ref";
import { useEntryFilter } from "@/features/reference-lists/use-entry-filter";

import { formatTaxId } from "./fields";
import { clientMessages } from "./messages";

type ClientPage = {
  items: {
    id: string;
    code: string;
    name: string;
    tradeName: string | null;
    taxId: string | null;
    stage: string;
    status: string;
    openedOn: string;
    openIssues: number;
    responsiblePartner: ProfessionalRef | null;
    clientGroup: EntryRef | null;
  }[];
  /** Counted on the first page only (or with count=true): null on the next ones, which keep the first page's. */
  total: number | null;
  /** The cursor of the next page (after=), null on the last one: keyset pages, never OFFSET (ADR-0048). */
  next: string | null;
  pageSize: number;
  counts: { open: number; closed: number; all: number } | null;
};

const FILTER_KEYS = ["search", "status", "stage", "kind", "withIssues"] as const;

/** Clients list, following docs/ux/reference-patterns.md (List pages). */
export function ClientsPage() {
  const { can } = useAccess();
  const seesCpfs = can("persons.view-tax-ids");
  const { m: am } = useI18n(accessMessages);
  const { m, date, locale } = useI18n(clientMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: dm } = useI18n(dataIssueMessages);
  const navigate = useNavigate();
  const { params, sort, conditions, go, setSort, isDefaultSort, clearAll, api } = useListUrl("name,code");
  const partnerFilter = useProfessionalFilter("responsiblePartnerId", m.responsiblePartner, conditions);
  const groupFilter = useEntryFilter("client-groups", "clientGroupId", m.clientGroup, conditions);
  const keyset = useKeysetUrl();
  const pageSize = Number(params.get("pageSize") ?? "25");
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""]));
  const filters = new URLSearchParams(Object.fromEntries(Object.entries(values).filter(([, v]) => v))).toString();
  const result = useApi<ClientPage>(`/api/clients?pageSize=${pageSize}&${filters}${api}${keyset.api}`);
  const page = result.status === "ok" ? keyset.withSummary(result.data) : null;
  const recovery = useCursorRecovery(result, keyset);
  const filtered = FILTER_KEYS.some((k) => k !== "status" && values[k]) || conditions.length > 0;
  const stageLabel = (s: string) => ({ Lead: m.stageLead, Prospect: m.stageProspect, Active: m.stageActive })[s] ?? s;
  const kinds = [
    { value: "Company", label: m.kindCompany },
    { value: "Individual", label: m.kindIndividual },
    { value: "Foreign", label: m.kindForeign },
  ];
  const stages = ["Lead", "Prospect", "Active"].map((v) => ({ value: v, label: stageLabel(v) }));
  const advanced: FilterField[] = [
    { key: "code", label: m.code, type: "code" },
    { key: "name", label: m.legalName, type: "text" },
    { key: "tradeName", label: m.tradeName, type: "text" },
    // Filtering by tax ID would reveal CPFs: only for who sees them (persons.view-tax-ids, ADR-0036 §11).
    ...(seesCpfs ? [{ key: "taxId", label: m.taxId, type: "text" as const }] : []),
    { key: "email", label: m.email, type: "text" },
    { key: "phone", label: m.phone, type: "text" },
    { key: "kind", label: m.kind, type: "enum", options: kinds },
    { key: "stage", label: m.stage, type: "enum", options: stages },
    { key: "openedOn", label: m.openedOn, type: "date" },
    { key: "closedOn", label: m.closedOn, type: "date", nullable: true },
    { key: "confidential", label: m.confidential, type: "boolean" },
    { key: "acceptsNewMatters", label: m.acceptsNewMatters, type: "boolean" },
    { key: "openIssues", label: dm.issuesFilter, type: "number" },
    partnerFilter,
    groupFilter,
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );

  return (
    <DataPage aria-labelledby="clients-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="clients-heading" className="mr-auto text-xl font-semibold">
          {m.clients}
        </h1>
        <ExportButton list="clients" query={`${filters}${api}`} count={page ? page.total : null} />
        {can("clients.edit") && (
          <Button asChild data-tour="new-client">
            <Link to="/clients/new">
              <Icon name="add" /> {m.newClient}
            </Link>
          </Button>
        )}
      </div>

      <FilterBar
        tour="client-search"
        search={values.search ?? ""}
        placeholder={m.search}
        values={values}
        onChange={go}
        advanced={{ fields: advanced, conditions }}
        filters={[
          { key: "stage", label: m.stage, options: stages },
          { key: "kind", label: m.kind, options: kinds },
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
            tone: "success",
          },
          {
            value: "Closed",
            label: m.statusClosed,
            count: page?.counts?.closed,
          },
          { value: "", label: lm.all, count: page?.counts?.all },
        ]}
      />

      <KeysetRestartNotice show={recovery.restarted} />
      {result.status === "error" && !recovery.invalid && (
        <ListError message={result.message} problems={result.problems} onClear={clearAll} />
      )}
      <ResultCount count={page ? page.total : null} />
      {page?.counts?.all === 0 && !filtered ? (
        <EmptyState
          icon="group_add"
          title={m.firstTitle}
          body={m.firstBody}
          action={
            can("clients.edit") && (
              <Button asChild>
                <Link to="/clients/new">
                  <Icon name="add" /> {m.newClient}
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
                {th("code", m.code)}
                {th("name", m.legalName)}
                {seesCpfs ? th("taxId", m.taxId) : <Th>{m.taxId}</Th>}
                <Th>{m.responsiblePartner}</Th>
                {th("clientGroupId", m.clientGroup)}
                {th("stage", m.stage)}
                {th("status", m.status)}
                {th("openedOn", m.openedOn)}
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "error" ? null : result.status !== "ok" ? (
                <SkeletonRows columns={9} />
              ) : (
                result.data.items.map((c) => (
                  <tr key={c.id} className="hover:bg-muted">
                    <Td className="tabular-nums">{c.code}</Td>
                    <Td>
                      <Link
                        to={`/clients/${c.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                      >
                        {c.name}
                      </Link>
                      {c.tradeName && <span className="block text-xs text-muted-foreground">{c.tradeName}</span>}
                      <IssuesBadge count={c.openIssues} />
                    </Td>
                    <Td className="tabular-nums">{formatTaxId(c.taxId)}</Td>
                    <Td title={c.responsiblePartner?.name}>{c.responsiblePartner?.initials}</Td>
                    <Td>{c.clientGroup ? entryName(c.clientGroup, locale) : ""}</Td>
                    <Td>{stageLabel(c.stage)}</Td>
                    <Td>
                      <Badge tone={c.status === "Closed" ? "neutral" : "success"}>
                        {c.status === "Closed" ? m.statusClosed : m.statusOpen}
                      </Badge>
                    </Td>
                    <Td className="tabular-nums">{date(c.openedOn)}</Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => navigate(`/clients/${c.id}`)}>
                            <Icon name="edit" size="sm" /> {m.edit}
                          </DropdownMenuItem>
                          <DropdownMenuItem onSelect={() => navigate(`/matters?clientId=${c.id}`)}>
                            <Icon name="folder_open" size="sm" /> {m.matters}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={c.status === "Closed" || !can("matters.edit")}
                            reason={can("matters.edit") ? m.closedReason : am.notPermitted}
                            onSelect={() => navigate(`/matters/new?clientId=${c.id}`)}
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
