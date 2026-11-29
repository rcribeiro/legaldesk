import { Link, useNavigate, useSearchParams } from "react-router";

import {
  EmptyState,
  FilterBar,
  Pagination,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import { useAccess } from "@/auth/access";
import { accessMessages } from "@/auth/access-messages";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { dataIssueMessages } from "@/features/data-issues/messages";
import { IssuesBadge } from "@/features/data-issues/issues-badge";

import { matterMessages } from "./messages";

type MatterPage = {
  items: {
    id: string;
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
  }[];
  total: number;
  pageSize: number;
  counts: { open: number; closed: number; all: number };
};

const FILTER_KEYS = ["search", "status", "clientId", "blocked", "active", "confidential", "withIssues"] as const;

/** Matters list, optionally for one Client (?clientId=), following docs/ux/reference-patterns.md (List pages). */
export function MattersPage() {
  const { can } = useAccess();
  const { m: am } = useI18n(accessMessages);
  const records = can("time-entries.record") || can("time-entries.record-for-others");
  const { m, date } = useI18n(matterMessages);
  const { m: dm } = useI18n(dataIssueMessages);
  const { m: lm } = useI18n(listMessages);
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const page = Number(params.get("page") ?? "1");
  const pageSize = Number(params.get("pageSize") ?? "25");
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""]));
  const query = new URLSearchParams({
    page: String(page),
    pageSize: String(pageSize),
    ...Object.fromEntries(Object.entries(values).filter(([, v]) => v)),
  });
  const result = useApi<MatterPage>(`/api/matters?${query}`);
  const go = (changes: Record<string, string>) =>
    setParams(
      Object.fromEntries(Object.entries({ ...Object.fromEntries(params), ...changes }).filter(([, v]) => v !== "")),
    );
  const clientId = values.clientId ?? "";
  const filtered = FILTER_KEYS.some((k) => k !== "status" && k !== "clientId" && values[k]);
  const yesNo = [
    { value: "true", label: m.yes },
    { value: "false", label: m.no },
  ];

  return (
    <section className="flex flex-col gap-4" aria-labelledby="matters-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="matters-heading" className="mr-auto text-xl font-semibold">
          {clientId ? m.clientMatters : m.matters}
        </h1>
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
        onChange={(status) => go({ status, page: "1" })}
        tabs={[
          {
            value: "Open",
            label: m.statusOpen,
            count: result.status === "ok" ? result.data.counts.open : undefined,
            tone: "success",
          },
          {
            value: "Closed",
            label: m.statusClosed,
            count: result.status === "ok" ? result.data.counts.closed : undefined,
          },
          { value: "", label: lm.all, count: result.status === "ok" ? result.data.counts.all : undefined },
        ]}
      />

      {result.status === "error" && <p role="alert">{result.message}</p>}
      {result.status === "ok" && result.data.counts.all === 0 && !filtered ? (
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
          <Table>
            <thead>
              <tr>
                <Th>{m.client}</Th>
                <Th>{m.number}</Th>
                <Th>{m.title}</Th>
                <Th>{m.status}</Th>
                <Th>{m.openedOn}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status !== "ok" ? (
                <SkeletonRows columns={6} />
              ) : (
                result.data.items.map((x) => (
                  <tr key={x.id} className={x.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                    <Td>
                      <span className="tabular-nums">{x.clientCode}</span> · {x.clientName}
                    </Td>
                    <Td className="tabular-nums">{x.number}</Td>
                    <Td>
                      <Link
                        to={`/matters/${x.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                      >
                        {x.title}
                      </Link>
                      <IssuesBadge count={x.openIssues} />
                    </Td>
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
          </Table>
          {result.status === "ok" && (
            <Pagination page={page} pageSize={pageSize} total={result.data.total} onChange={go} />
          )}
        </>
      )}
    </section>
  );
}
