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
  }[];
  total: number;
  page: number;
  pageSize: number;
  counts: { open: number; closed: number; all: number };
};

const FILTER_KEYS = ["search", "status", "stage", "kind", "withIssues"] as const;

/** Clients list, following docs/ux/reference-patterns.md (List pages). */
export function ClientsPage() {
  const { can } = useAccess();
  const { m: am } = useI18n(accessMessages);
  const { m, date } = useI18n(clientMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: dm } = useI18n(dataIssueMessages);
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
  const result = useApi<ClientPage>(`/api/clients?${query}`);
  const go = (changes: Record<string, string>) =>
    setParams(
      Object.fromEntries(Object.entries({ ...Object.fromEntries(params), ...changes }).filter(([, v]) => v !== "")),
    );
  const filtered = FILTER_KEYS.some((k) => k !== "status" && values[k]);
  const stageLabel = (s: string) => ({ Lead: m.stageLead, Prospect: m.stageProspect, Active: m.stageActive })[s] ?? s;

  return (
    <section className="flex flex-col gap-4" aria-labelledby="clients-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="clients-heading" className="mr-auto text-xl font-semibold">
          {m.clients}
        </h1>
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
        filters={[
          {
            key: "stage",
            label: m.stage,
            options: ["Lead", "Prospect", "Active"].map((v) => ({ value: v, label: stageLabel(v) })),
          },
          {
            key: "kind",
            label: m.kind,
            options: [
              { value: "Company", label: m.kindCompany },
              { value: "Individual", label: m.kindIndividual },
              { value: "Foreign", label: m.kindForeign },
            ],
          },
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
          <Table>
            <thead>
              <tr>
                <Th>{m.code}</Th>
                <Th>{m.legalName}</Th>
                <Th>{m.taxId}</Th>
                <Th>{m.stage}</Th>
                <Th>{m.status}</Th>
                <Th>{m.openedOn}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status !== "ok" ? (
                <SkeletonRows columns={7} />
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
          </Table>
          {result.status === "ok" && (
            <Pagination page={page} pageSize={pageSize} total={result.data.total} onChange={go} />
          )}
        </>
      )}
    </section>
  );
}
