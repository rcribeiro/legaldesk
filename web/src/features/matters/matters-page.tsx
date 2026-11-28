import { useState } from "react";
import { Link, useSearchParams } from "react-router";

import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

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
  }[];
  total: number;
  pageSize: number;
};

/** The Matters list, optionally for one Client (?clientId=). */
export function MattersPage() {
  const { m, format, date } = useI18n(matterMessages);
  const [params, setParams] = useSearchParams();
  const [search, setSearch] = useState(params.get("search") ?? "");
  const page = Number(params.get("page") ?? "1");
  const clientId = params.get("clientId");
  const status = params.get("status") ?? "";
  const query = new URLSearchParams({
    page: String(page),
    pageSize: "25",
    ...(clientId ? { clientId } : {}),
    ...(status ? { status } : {}),
    ...(params.get("search") ? { search: params.get("search")! } : {}),
  });
  const result = useApi<MatterPage>(`/api/matters?${query}`);
  const pages = result.status === "ok" ? Math.max(1, Math.ceil(result.data.total / result.data.pageSize)) : 1;
  const go = (changes: Record<string, string>) => setParams({ ...Object.fromEntries(params), ...changes });

  return (
    <section className="flex flex-col gap-4" aria-labelledby="matters-title">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 id="matters-title" className="text-xl font-semibold">
          {clientId ? m.clientMatters : m.matters}
        </h1>
        <Button asChild data-tour="new-matter">
          <Link to={clientId ? `/matters/new?clientId=${clientId}` : "/matters/new"}>
            <Icon name="add" /> {m.newMatter}
          </Link>
        </Button>
      </div>

      <form
        className="flex flex-wrap gap-2"
        role="search"
        onSubmit={(e) => {
          e.preventDefault();
          go({ search, page: "1" });
        }}
      >
        <Input
          className="max-w-sm"
          type="search"
          placeholder={m.search}
          aria-label={m.search}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
        <Select
          className="max-w-48"
          aria-label={m.status}
          value={status}
          onChange={(e) => go({ status: e.target.value, page: "1" })}
        >
          <option value="">{m.all}</option>
          <option value="Open">{m.statusOpen}</option>
          <option value="Closed">{m.statusClosed}</option>
        </Select>
        <Button type="submit" variant="outline">
          <Icon name="search" /> <span className="sr-only">{m.search}</span>
        </Button>
      </form>

      {result.status === "loading" && <p className="text-muted-foreground">{m.loading}</p>}
      {result.status === "error" && <p role="alert">{result.message}</p>}
      {result.status === "ok" && result.data.items.length === 0 && <p className="text-muted-foreground">{m.empty}</p>}
      {result.status === "ok" && result.data.items.length > 0 && (
        <>
          <Table>
            <thead>
              <tr>
                <Th>{m.client}</Th>
                <Th>{m.number}</Th>
                <Th>{m.title}</Th>
                <Th>{m.status}</Th>
                <Th>{m.openedOn}</Th>
              </tr>
            </thead>
            <tbody>
              {result.data.items.map((x) => (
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
                    {(x.timeEntriesBlocked || x.expensesBlocked || !x.active) && (
                      <span className="block text-xs text-muted-foreground">
                        {[
                          x.timeEntriesBlocked && m.timeEntriesBlocked,
                          x.expensesBlocked && m.expensesBlocked,
                          !x.active && m.inactive,
                        ]
                          .filter(Boolean)
                          .join(" · ")}
                      </span>
                    )}
                  </Td>
                  <Td>{x.status === "Closed" ? m.statusClosed : m.statusOpen}</Td>
                  <Td className="tabular-nums">{date(x.openedOn)}</Td>
                </tr>
              ))}
            </tbody>
          </Table>
          <nav className="flex items-center justify-end gap-2 text-sm" aria-label={format(m.page, { page, pages })}>
            <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => go({ page: String(page - 1) })}>
              {m.previous}
            </Button>
            <span>{format(m.page, { page, pages })}</span>
            <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => go({ page: String(page + 1) })}>
              {m.next}
            </Button>
          </nav>
        </>
      )}
    </section>
  );
}
