import { Link, useNavigate } from "react-router";

import { useAccess } from "@/auth/access";
import { accessMessages } from "@/auth/access-messages";
import { DataPage } from "@/components/list/data-page";
import { DataTable } from "@/components/list/data-table";
import {
  EmptyState,
  FilterBar,
  ListError,
  NoAccess,
  KeysetPager,
  KeysetRestartNotice,
  ResultCount,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import { isForbidden, type FilterField } from "@/components/list/list-query";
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

import { ClientPicker } from "@/features/matters/client-picker";
import { entryLabel, type ReferenceEntryPage } from "@/features/reference-lists/reference-lists";

import { feeTypeName, type ArrangementPage, type ArrangementStatus, type FeeType } from "./api";
import { billingMessages } from "./messages";
import { paymentTermsMessages } from "./payment-terms-messages";

const FILTER_KEYS = ["search", "status", "clientId", "feeTypeId"] as const;

const TONES: Record<ArrangementStatus, "success" | "warning" | "neutral"> = {
  Ready: "success",
  Incomplete: "warning",
  Inactive: "neutral",
};

/** Billing Arrangements (docs/specs/billing-arrangements.md §7), optionally for one Client (?clientId=); docs/ux/reference-patterns.md. */
export function ArrangementsPage() {
  const { can } = useAccess();
  const { m: am } = useI18n(accessMessages);
  const { m, locale, count } = useI18n(billingMessages);
  const { m: tm } = useI18n(paymentTermsMessages);
  const { m: lm } = useI18n(listMessages);
  const navigate = useNavigate();
  const { params, sort, conditions, go, setSort, isDefaultSort, clearAll, api } = useListUrl("name,code");
  const keyset = useKeysetUrl();
  const pageSize = Number(params.get("pageSize") ?? "25");
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""]));
  const filters = new URLSearchParams(Object.fromEntries(Object.entries(values).filter(([, v]) => v))).toString();
  const result = useApi<ArrangementPage>(
    `/api/billing-arrangements?pageSize=${pageSize}&${filters}${api}${keyset.api}`,
  );
  // The total and tab counts come with the first page only (ADR-0048): later pages take the first page's.
  const first = result.status === "ok" ? keyset.withSummary(result.data) : null;
  const recovery = useCursorRecovery(result, keyset);
  const feeTypes = useApi<FeeType[]>("/api/fee-types");
  // A firm has a few dozen offices: one page of them, inactive ones included (an arrangement may keep one).
  const offices = useApi<ReferenceEntryPage>("/api/reference-lists/offices?pageSize=100&sort=name");
  const clientName = useApi<{ code: string; person: { name: string } }>(
    values.clientId ? `/api/clients/${values.clientId}` : null,
  );
  const clientId = values.clientId ?? "";
  const filtered = FILTER_KEYS.some((k) => k !== "status" && k !== "clientId" && values[k]) || conditions.length > 0;
  const canEdit = can("billing-arrangements.edit");
  const typeOptions =
    feeTypes.status === "ok" ? feeTypes.data.map((t) => ({ value: t.id, label: feeTypeName(t, locale) })) : [];
  const officeOptions =
    offices.status === "ok" ? offices.data.items.map((o) => ({ value: o.id, label: entryLabel(o, locale) })) : [];
  const advanced: FilterField[] = [
    { key: "code", label: m.code, type: "code" },
    { key: "name", label: m.name, type: "text" },
    { key: "feeTypeId", label: m.feeType, type: "reference", options: typeOptions, nullable: true },
    { key: "billingOfficeId", label: m.billingOffice, type: "reference", options: officeOptions, nullable: true },
    { key: "currency", label: m.currency, type: "code" },
    { key: "active", label: m.active, type: "boolean" },
    { key: "instalmentsNeedApproval", label: m.instalmentsNeedApproval, type: "boolean" },
    {
      key: "exchangeRateDate",
      label: m.exchangeRateDate,
      type: "enum",
      options: (["IssueDate", "PrebillDate"] as const).map((v) => ({
        value: v,
        label: m[`exchangeRateDateValue.${v}`],
      })),
    },
    { key: "hasPaymentTerms", label: tm.hasPaymentTerms, type: "boolean" },
    { key: "billingStopped", label: m.billingStopped, type: "boolean" },
    { key: "fixedCurrency", label: m.fixedCurrencyLabel, type: "code", nullable: true },
    { key: "fixedFirstDueDate", label: m.fixedFirstDueDate, type: "date", nullable: true },
    { key: "fixedReferenceEnd", label: m.fixedReferenceEnd, type: "date", nullable: true },
    { key: "fixedCorrectionIndex", label: m.fixedCorrectionIndex, type: "code", nullable: true },
    { key: "fixedCorrectionRateFrom", label: m.fixedCorrectionRateFrom, type: "code", nullable: true },
    { key: "fixedCorrectionRateTo", label: m.fixedCorrectionRateTo, type: "code", nullable: true },
    { key: "capCurrency", label: m.capCurrency, type: "code", nullable: true },
    // Amounts: filtering by them needs billing.view-amounts (the server refuses otherwise).
    ...(can("billing.view-amounts")
      ? ([
          { key: "capReserved", label: m.capReserved, type: "number" },
          { key: "carriedBalance", label: m.carriedBalance, type: "number" },
        ] satisfies FilterField[])
      : []),
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const newLink = clientId ? `/billing-arrangements/new?clientId=${clientId}` : "/billing-arrangements/new";

  // Without billing-arrangements.view (a direct link): say so, with nothing to filter, export or create.
  if (isForbidden(result))
    return (
      <section className="flex flex-col gap-4" aria-labelledby="arrangements-heading">
        <h1 id="arrangements-heading" className="text-xl font-semibold">
          {m.arrangements}
        </h1>
        <NoAccess />
      </section>
    );

  return (
    <DataPage aria-labelledby="arrangements-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="arrangements-heading" className="mr-auto text-xl font-semibold">
          {m.arrangements}
        </h1>
        <ExportButton list="billing-arrangements" query={`${filters}${api}`} count={first?.total ?? null} />
        {canEdit ? (
          <Button asChild data-tour="new-arrangement">
            <Link to={newLink}>
              <Icon name="add" /> {m.newArrangement}
            </Link>
          </Button>
        ) : (
          <span className="flex items-center gap-2" data-tour="new-arrangement">
            <Button disabled aria-describedby="new-arrangement-reason">
              <Icon name="add" /> {m.newArrangement}
            </Button>
            <span id="new-arrangement-reason" className="text-xs text-muted-foreground">
              {am.notPermitted}
            </span>
          </span>
        )}
      </div>
      <p className="text-sm text-muted-foreground">{m.arrangementsIntro}</p>

      <FilterBar
        search={values.search ?? ""}
        placeholder={m.searchArrangements}
        values={values}
        onChange={go}
        advanced={{ fields: advanced, conditions }}
        filters={[{ key: "feeTypeId", label: m.feeType, options: typeOptions }]}
      />

      <div className="flex flex-wrap items-center gap-2">
        {clientId && (
          <span
            className="inline-flex items-center gap-1 rounded-full border px-3 py-1 text-xs"
            data-testid="client-chip"
          >
            {m.clientFilter}:{" "}
            {clientName.status === "ok" ? `${clientName.data.code} · ${clientName.data.person.name}` : "…"}
            <button
              type="button"
              aria-label={m.removeClientFilter}
              className="ml-1 rounded-full hover:bg-muted"
              onClick={() => go({ clientId: "", page: "" })}
            >
              <Icon name="close" size="sm" />
            </button>
          </span>
        )}
        {!clientId && (
          <div className="w-64">
            <ClientPicker
              id="arrangements-client"
              label={m.clientFilter}
              onPick={(c) => go({ clientId: c.id, page: "" })}
            />
          </div>
        )}
      </div>

      <StatusTabs
        value={values.status ?? ""}
        onChange={(status) => go({ status, page: "" })}
        tabs={[
          {
            value: "Ready",
            label: m["status.Ready"],
            count: first?.counts?.ready,
            tone: "success",
          },
          {
            value: "Incomplete",
            label: m["status.Incomplete"],
            count: first?.counts?.incomplete,
          },
          {
            value: "Inactive",
            label: m["status.Inactive"],
            count: first?.counts?.inactive,
          },
          { value: "", label: m.all, count: first?.counts?.all },
        ]}
      />

      <KeysetRestartNotice show={recovery.restarted} />
      {result.status === "error" && !recovery.invalid && (
        <ListError message={result.message} problems={result.problems} onClear={clearAll} />
      )}
      <ResultCount count={first?.total ?? null} />
      {result.status === "ok" && first?.counts?.all === 0 && !filtered ? (
        <EmptyState icon="request_quote" title={m.arrangementsEmptyTitle} body={m.arrangementsEmptyBody} />
      ) : result.status === "ok" && result.data.items.length === 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <>
          <DataTable data-tour="arrangements-list">
            <thead>
              <tr>
                {th("code", m.code)}
                {th("name", m.name)}
                <Th>{m.client}</Th>
                <Th>{m.feeType}</Th>
                <Th>{m.billingOffice}</Th>
                {th("currency", m.currency)}
                <Th>{m.mattersInForce}</Th>
                <Th>{m.status}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "error" ? null : result.status !== "ok" ? (
                <SkeletonRows columns={9} />
              ) : (
                result.data.items.map((x) => (
                  <tr key={x.id} className={x.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                    <Td className="tabular-nums">{x.code}</Td>
                    <Td>
                      <Link
                        to={`/billing-arrangements/${x.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                      >
                        {x.name}
                      </Link>
                    </Td>
                    <Td>
                      <span className="tabular-nums">{x.client.code}</span> · {x.client.name}
                    </Td>
                    <Td>{x.feeType ? feeTypeName(x.feeType, locale) : "—"}</Td>
                    <Td>{x.billingOffice ? entryLabel(x.billingOffice, locale) : "—"}</Td>
                    <Td>{x.currency}</Td>
                    <Td className="tabular-nums">{count(x.matters)}</Td>
                    <Td>
                      <Badge tone={TONES[x.status]}>{m[`status.${x.status}`]}</Badge>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => navigate(`/billing-arrangements/${x.id}`)}>
                            <Icon name="edit" size="sm" /> {m.open}
                          </DropdownMenuItem>
                          <DropdownMenuItem onSelect={() => navigate(`/billing-arrangements?clientId=${x.client.id}`)}>
                            <Icon name="request_quote" size="sm" /> {m.clientArrangements} · {x.client.code}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={!canEdit || !x.active}
                            onSelect={() => navigate(`/billing-arrangements/${x.id}?deactivate=1`)}
                          >
                            <Icon name="block" size="sm" /> {m.deactivate}
                            {!canEdit && <span className="text-xs">— {am.notPermitted}</span>}
                            {canEdit && !x.active && <span className="text-xs">— {m["status.Inactive"]}</span>}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={!canEdit}
                            onSelect={() => navigate(`/billing-arrangements/new?clientId=${x.client.id}`)}
                          >
                            <Icon name="add" size="sm" /> {m.newArrangement}
                            {!canEdit && <span className="text-xs">— {am.notPermitted}</span>}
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
              total={first?.total}
              hasPrevious={keyset.hasPrevious}
              hasNext={result.data.next !== null}
              onPrevious={() => keyset.previous(pageSize)}
              onNext={() => {
                if (result.data.next)
                  keyset.next(result.data.next, result.data.items.length, {
                    total: first?.total,
                    counts: first?.counts,
                  });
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
