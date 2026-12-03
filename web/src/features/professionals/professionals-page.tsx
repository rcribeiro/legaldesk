import { Link, useNavigate } from "react-router";

import { useAccess } from "@/auth/access";
import { DataPage } from "@/components/list/data-page";
import { DataTable } from "@/components/list/data-table";
import {
  EmptyState,
  FilterBar,
  ListError,
  ResultCount,
  Pagination,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { dataIssueMessages } from "@/features/data-issues/messages";
import { IssuesBadge } from "@/features/data-issues/issues-badge";

import type { CategoryOption } from "./fields";
import type { EntryRef } from "@/features/reference-lists/entry-ref";
import { entryLabel, entryName, type ReferenceEntryPage } from "@/features/reference-lists/reference-lists";
import { useEntryFilter } from "@/features/reference-lists/use-entry-filter";

import { professionalMessages } from "./messages";

type ProfessionalPage = {
  items: {
    id: string;
    initials: string;
    name: string;
    displayName: string | null;
    barNumber: string | null;
    login: string | null;
    category: { id: string; code: string; name: string };
    partner: boolean;
    status: "Active" | "Inactive";
    startedOn: string;
    leftOn: string | null;
    openIssues: number;
    office: EntryRef | null;
    practiceGroup: EntryRef | null;
  }[];
  total: number;
  page: number;
  pageSize: number;
  counts: { active: number; inactive: number; all: number };
};

const FILTER_KEYS = ["search", "status", "categoryId", "partner", "withLogin", "withIssues"] as const;

/** Professionals list, following docs/ux/reference-patterns.md (List pages), like Clients. */
export function ProfessionalsPage() {
  const { m, date, locale } = useI18n(professionalMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: dm } = useI18n(dataIssueMessages);
  const isAdmin = useAccess().can("professionals.manage");
  const navigate = useNavigate();
  const { params, sort, conditions, go, setSort, isDefaultSort, clearAll, api } = useListUrl("name");
  const officeFilter = useEntryFilter("offices", "officeId", m.office, conditions);
  const practiceGroupFilter = useEntryFilter("practice-groups", "practiceGroupId", m.practiceGroup, conditions);
  const page = Number(params.get("page") ?? "1");
  const pageSize = Number(params.get("pageSize") ?? "25");
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""]));
  const filters = new URLSearchParams(Object.fromEntries(Object.entries(values).filter(([, v]) => v))).toString();
  const result = useApi<ProfessionalPage>(`/api/professionals?page=${page}&pageSize=${pageSize}&${filters}${api}`);
  const categories = useApi<CategoryOption[]>("/api/professional-categories");
  // "Mais filtros" offers the Offices and Practice Groups too, as conditions of the advanced filter (walkthrough I-17).
  const offices = useApi<ReferenceEntryPage>("/api/reference-lists/offices?pageSize=50&sort=name&active=true");
  const practiceGroups = useApi<ReferenceEntryPage>(
    "/api/reference-lists/practice-groups?pageSize=50&sort=name&active=true",
  );
  const entryOptions = (page: typeof offices) =>
    (page.status === "ok" ? page.data.items : []).map((e) => ({ value: e.id, label: entryLabel(e, locale) }));
  const categoryOptions = (categories.status === "ok" ? categories.data : []).map((c) => ({
    value: c.id,
    label: `${c.name} (${c.code})`,
  }));
  const advanced: FilterField[] = [
    { key: "initials", label: m.initials, type: "text" },
    { key: "name", label: m.name, type: "text" },
    { key: "displayName", label: m.displayName, type: "text" },
    { key: "barNumber", label: m.barNumber, type: "text" },
    { key: "login", label: m.login, type: "text" },
    { key: "categoryId", label: m.category, type: "reference", options: categoryOptions },
    { key: "partner", label: m.partner, type: "boolean" },
    { key: "reviewer", label: m.reviewer, type: "boolean" },
    { key: "dailyHours", label: m.dailyHours, type: "number" },
    officeFilter,
    practiceGroupFilter,
    { key: "startedOn", label: m.startedOn, type: "date" },
    { key: "leftOn", label: m.leftOn, type: "date", nullable: true },
    { key: "openIssues", label: dm.issuesFilter, type: "number" },
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const filtered = FILTER_KEYS.some((k) => k !== "status" && values[k]) || conditions.length > 0;
  const newButton = (
    <Button asChild data-tour="new-professional">
      <Link to="/professionals/new">
        <Icon name="person_add" /> {m.newProfessional}
      </Link>
    </Button>
  );

  return (
    <DataPage aria-labelledby="professionals-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="professionals-heading" className="mr-auto text-xl font-semibold">
          {m.professionals}
        </h1>
        <ExportButton
          list="professionals"
          query={`${filters}${api}`}
          count={result.status === "ok" ? result.data.total : null}
        />
        {isAdmin ? (
          newButton
        ) : (
          <span className="text-xs text-muted-foreground" title={m.adminOnly}>
            {m.adminOnly}
          </span>
        )}
      </div>

      <FilterBar
        tour="professional-search"
        search={values.search ?? ""}
        placeholder={m.search}
        values={values}
        onChange={go}
        advanced={{ fields: advanced, conditions }}
        filters={[
          { key: "categoryId", label: m.category, options: categoryOptions },
          {
            key: "partner",
            label: m.partner,
            options: [
              { value: "true", label: m.yes },
              { value: "false", label: m.no },
            ],
          },
          {
            key: "withLogin",
            label: m.loginFilter,
            options: [
              { value: "true", label: m.withLogin },
              { value: "false", label: m.withoutLogin },
            ],
          },
          { key: "officeId", label: m.office, options: entryOptions(offices), asCondition: true },
          { key: "practiceGroupId", label: m.practiceGroup, options: entryOptions(practiceGroups), asCondition: true },
          { key: "withIssues", label: dm.issuesFilter, options: [{ value: "true", label: dm.withIssues }] },
        ]}
      />

      <StatusTabs
        value={values.status ?? ""}
        onChange={(status) => go({ status, page: "1" })}
        tabs={[
          {
            value: "Active",
            label: m.statusActive,
            count: result.status === "ok" ? result.data.counts.active : undefined,
            tone: "success",
          },
          {
            value: "Inactive",
            label: m.statusInactive,
            count: result.status === "ok" ? result.data.counts.inactive : undefined,
          },
          { value: "", label: lm.all, count: result.status === "ok" ? result.data.counts.all : undefined },
        ]}
      />

      {result.status === "error" && (
        <ListError message={result.message} problems={result.problems} onClear={clearAll} />
      )}
      <ResultCount count={result.status === "ok" ? result.data.total : null} />
      {result.status === "ok" && result.data.counts.all === 0 && !filtered ? (
        <EmptyState icon="badge" title={m.firstTitle} body={m.firstBody} action={isAdmin ? newButton : undefined} />
      ) : result.status === "ok" && result.data.items.length === 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <>
          <DataTable>
            <thead>
              <tr>
                {th("initials", m.initials)}
                {th("name", m.name)}
                {th("category", m.category)}
                {th("officeId", m.office)}
                {th("practiceGroupId", m.practiceGroup)}
                {th("barNumber", m.barNumber)}
                {th("login", m.login)}
                {th("status", m.status)}
                {th("startedOn", m.startedOn)}
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "error" ? null : result.status !== "ok" ? (
                <SkeletonRows columns={10} />
              ) : (
                result.data.items.map((p) => (
                  <tr key={p.id} className="hover:bg-muted">
                    <Td className="font-semibold tabular-nums">{p.initials}</Td>
                    <Td>
                      <Link
                        to={`/professionals/${p.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                      >
                        {p.displayName ?? p.name}
                      </Link>
                      {p.displayName && <span className="block text-xs text-muted-foreground">{p.name}</span>}
                      <IssuesBadge count={p.openIssues} />
                    </Td>
                    <Td>
                      {p.category.name}
                      {p.partner && (
                        <Badge tone="neutral" className="ml-2">
                          {m.partner}
                        </Badge>
                      )}
                    </Td>
                    <Td>{p.office ? entryName(p.office, locale) : ""}</Td>
                    <Td>{p.practiceGroup ? entryName(p.practiceGroup, locale) : ""}</Td>
                    <Td>{p.barNumber}</Td>
                    <Td>{p.login}</Td>
                    <Td>
                      <Badge tone={p.status === "Active" ? "success" : "neutral"}>
                        {p.status === "Active" ? m.statusActive : m.statusInactive}
                      </Badge>
                    </Td>
                    <Td className="tabular-nums">{date(p.startedOn)}</Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => navigate(`/professionals/${p.id}`)}>
                            <Icon name="edit" size="sm" /> {m.edit}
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
            <Pagination page={page} pageSize={pageSize} total={result.data.total} onChange={go} />
          )}
        </>
      )}
    </DataPage>
  );
}
