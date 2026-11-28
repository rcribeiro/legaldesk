import { useState } from "react";
import { Link, useSearchParams } from "react-router";

import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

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
  }[];
  total: number;
  page: number;
  pageSize: number;
};

/** The Clients list: search, filter by status, page through (docs/specs/clients-and-matters.md). */
export function ClientsPage() {
  const { m, format, date } = useI18n(clientMessages);
  const [params, setParams] = useSearchParams();
  const [search, setSearch] = useState(params.get("search") ?? "");
  const page = Number(params.get("page") ?? "1");
  const status = params.get("status") ?? "";
  const query = new URLSearchParams({
    page: String(page),
    pageSize: "25",
    ...(status ? { status } : {}),
    ...(params.get("search") ? { search: params.get("search")! } : {}),
  });
  const result = useApi<ClientPage>(`/api/clients?${query}`);
  const pages = result.status === "ok" ? Math.max(1, Math.ceil(result.data.total / result.data.pageSize)) : 1;
  const go = (changes: Record<string, string>) => setParams({ ...Object.fromEntries(params), ...changes });

  return (
    <section className="flex flex-col gap-4" aria-labelledby="clients-title">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 id="clients-title" className="text-xl font-semibold">
          {m.clients}
        </h1>
        <Button asChild data-tour="new-client">
          <Link to="/clients/new">
            <Icon name="add" /> {m.newClient}
          </Link>
        </Button>
      </div>

      <form
        className="flex flex-wrap gap-2"
        role="search"
        data-tour="client-search"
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
                <Th>{m.code}</Th>
                <Th>{m.legalName}</Th>
                <Th>{m.taxId}</Th>
                <Th>{m.stage}</Th>
                <Th>{m.status}</Th>
                <Th>{m.openedOn}</Th>
              </tr>
            </thead>
            <tbody>
              {result.data.items.map((c) => (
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
                  </Td>
                  <Td className="tabular-nums">{formatTaxId(c.taxId)}</Td>
                  <Td>{{ Lead: m.stageLead, Prospect: m.stageProspect, Active: m.stageActive }[c.stage] ?? c.stage}</Td>
                  <Td>{c.status === "Closed" ? m.statusClosed : m.statusOpen}</Td>
                  <Td className="tabular-nums">{date(c.openedOn)}</Td>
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
