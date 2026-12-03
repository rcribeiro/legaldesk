import { Link, useNavigate, useSearchParams } from "react-router";

import { useAccess } from "@/auth/access";
import { DataPage } from "@/components/list/data-page";
import { DataTable } from "@/components/list/data-table";
import {
  EmptyState,
  FilterBar,
  ListError,
  Pagination,
  ResultCount,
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

import { ordered, PURPOSES, type WorkGroupPage } from "./api";
import { workGroupMessages } from "./messages";

const FILTER_KEYS = ["search", "active", "purpose"] as const;

/** Work Groups list (Administração › Grupos de trabalho), following docs/ux/reference-patterns.md (List pages). */
export function WorkGroupsPage() {
  const { m, dateTime, format } = useI18n(workGroupMessages);
  const { m: lm } = useI18n(listMessages);
  const labels = m as unknown as Record<string, string>;
  const canManage = useAccess().can("work-groups.manage");
  const navigate = useNavigate();
  const [search] = useSearchParams();
  const saved = search.get("saved");
  const { params, sort, conditions, go, setSort, isDefaultSort, clearAll, api } = useListUrl("name");
  const page = Number(params.get("page") ?? "1");
  const pageSize = Number(params.get("pageSize") ?? "25");
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""]));
  const filters = new URLSearchParams(Object.fromEntries(Object.entries(values).filter(([, v]) => v))).toString();
  const result = useApi<WorkGroupPage>(`/api/work-groups?page=${page}&pageSize=${pageSize}&${filters}${api}`);
  const purposeOptions = PURPOSES.map((p) => ({ value: p, label: labels[`purpose.${p}`] ?? p }));
  const advanced: FilterField[] = [
    { key: "name", label: m.name, type: "text" },
    { key: "active", label: m.active, type: "boolean" },
    { key: "timeEntries", label: m["purpose.TimeEntries"], type: "boolean" },
    { key: "expenses", label: m["purpose.Expenses"], type: "boolean" },
    { key: "agenda", label: m["purpose.Agenda"], type: "boolean" },
    { key: "deadlines", label: m["purpose.Deadlines"], type: "boolean" },
    { key: "vacation", label: m["purpose.Vacation"], type: "boolean" },
    { key: "hr", label: m["purpose.Hr"], type: "boolean" },
    { key: "legalTeam", label: m["purpose.LegalTeam"], type: "boolean" },
    { key: "leadersSeeLeaders", label: m.leadersSeeLeaders, type: "boolean" },
    { key: "leaders", label: m.leaders, type: "number" },
    { key: "members", label: m.members, type: "number" },
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const filtered = FILTER_KEYS.some((k) => k !== "active" && values[k]) || conditions.length > 0;
  const newButton = (
    <Button asChild data-tour="new-work-group">
      <Link to="/work-groups/new">
        <Icon name="group_add" /> {m.newWorkGroup}
      </Link>
    </Button>
  );

  return (
    <DataPage aria-labelledby="work-groups-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="work-groups-heading" className="mr-auto text-xl font-semibold">
          {m.workGroups}
        </h1>
        <ExportButton
          list="work-groups"
          query={`${filters}${api}`}
          count={result.status === "ok" ? result.data.total : null}
        />
        {canManage ? (
          newButton
        ) : (
          <span className="text-xs text-muted-foreground" title={m.adminOnly}>
            {m.adminOnly}
          </span>
        )}
      </div>
      {saved && (
        <p role="status" className="text-success">
          {format(m.saved, { name: saved })}
        </p>
      )}

      <FilterBar
        tour="work-group-search"
        search={values.search ?? ""}
        placeholder={m.search}
        values={values}
        onChange={go}
        advanced={{ fields: advanced, conditions }}
        filters={[{ key: "purpose", label: m.purposes, options: purposeOptions }]}
      />

      <StatusTabs
        value={values.active ?? ""}
        onChange={(active) => go({ active, page: "1" })}
        tabs={[
          {
            value: "true",
            label: m.statusActive,
            count: result.status === "ok" ? result.data.counts.active : undefined,
            tone: "success",
          },
          {
            value: "false",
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
        <EmptyState
          icon="diversity_3"
          title={m.firstTitle}
          body={m.firstBody}
          action={canManage ? newButton : undefined}
        />
      ) : result.status === "ok" && result.data.items.length === 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <>
          <DataTable>
            <thead>
              <tr>
                {th("name", m.name)}
                <Th>{m.purposes}</Th>
                {th("leaders", m.leaders)}
                {th("members", m.members)}
                {th("updatedAt", m.updatedAt)}
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "error" ? null : result.status !== "ok" ? (
                <SkeletonRows columns={6} />
              ) : (
                result.data.items.map((g) => (
                  <tr key={g.id} className="hover:bg-muted">
                    <Td>
                      <Link
                        to={`/work-groups/${g.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                      >
                        {g.name}
                      </Link>
                      {!g.active && (
                        <Badge tone="neutral" className="ml-2">
                          {m.inactive}
                        </Badge>
                      )}
                    </Td>
                    <Td>
                      <span className="flex flex-wrap gap-1">
                        {ordered(g.purposes, PURPOSES).map((p) => (
                          <Badge key={p} tone="neutral">
                            {labels[`purpose.${p}`]}
                          </Badge>
                        ))}
                      </span>
                    </Td>
                    <Td className="tabular-nums">{g.leaders}</Td>
                    <Td className="tabular-nums">{g.members}</Td>
                    <Td className="tabular-nums">{dateTime(g.updatedAt)}</Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => navigate(`/work-groups/${g.id}`)}>
                            <Icon name={canManage ? "edit" : "visibility"} size="sm" /> {m.edit}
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
