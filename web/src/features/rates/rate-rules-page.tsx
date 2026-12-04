import { useState } from "react";

import { useAccess } from "@/auth/access";
import {
  EmptyState,
  FilterBar,
  ListError,
  KeysetPager,
  KeysetRestartNotice,
  ResultCount,
  StatusTabs,
} from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useCursorRecovery, useKeysetUrl, useListUrl } from "@/components/list/use-list-url";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { Banner } from "@/components/ui/banner";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { RATE_ADJUSTMENTS, RATE_SCOPES, type RateCategory, type RateRule, type RateRulePage } from "./api";
import { RuleEditor } from "./rule-editor";
import { ruleMessages } from "./rule-messages";
import { RuleTable } from "./rule-table";

const FILTER_KEYS = ["status", "scopeKind"] as const;

/**
 * Faturamento › Exceções de honorários (docs/specs/rates-and-valuation.md, Screens): every Rate Rule, with status tabs and counts
 * (in force, scheduled, ended), filters, sort, export, and the rule editor.
 */
export function RateRulesPage() {
  const { can } = useAccess();
  const { m } = useI18n(ruleMessages);
  const { m: lm } = useI18n(listMessages);
  const canEdit = can("rates.edit");
  const { params, sort, conditions, go, setSort, isDefaultSort, clearAll, api } = useListUrl("-startMonth");
  const keyset = useKeysetUrl();
  const pageSize = Number(params.get("pageSize") ?? "25");
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""]));
  const filters = new URLSearchParams(Object.fromEntries(Object.entries(values).filter(([, v]) => v))).toString();
  const [refresh, setRefresh] = useState(0);
  const result = useApi<RateRulePage>(
    `/api/rate-rules?pageSize=${pageSize}&${filters}${api}${keyset.api}&r=${refresh}`,
  );
  // The total and tab counts come with the first page only (ADR-0048): later pages take the first page's.
  const first = result.status === "ok" ? keyset.withSummary(result.data) : null;
  const recovery = useCursorRecovery(result, keyset);
  const categories = useApi<RateCategory[]>("/api/rate-tables/categories");
  const [editing, setEditing] = useState<RateRule | "new" | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const filtered = !!values.scopeKind || conditions.length > 0;
  const advanced: FilterField[] = [
    {
      key: "targetKind",
      label: m.target,
      type: "enum",
      options: [
        { value: "Category", label: m["target.Category"] },
        { value: "Professional", label: m["target.Professional"] },
      ],
    },
    {
      key: "targetId",
      label: m["target.Category"],
      type: "reference",
      options:
        categories.status === "ok" ? categories.data.map((c) => ({ value: c.id, label: `${c.code} – ${c.name}` })) : [],
    },
    {
      key: "adjustment",
      label: m.adjustment,
      type: "enum",
      options: RATE_ADJUSTMENTS.map((value) => ({ value, label: m[`adjustment.${value}`] })),
    },
    { key: "currency", label: m.currency, type: "code" },
    { key: "startMonth", label: m.startMonth, type: "date" },
    { key: "endMonth", label: m.endMonth, type: "date" },
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const counts = first?.counts ?? null;

  return (
    <section className="flex flex-col gap-4" aria-labelledby="rate-rules-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="rate-rules-heading" className="mr-auto text-xl font-semibold">
          {m.rules}
        </h1>
        <ExportButton list="rate-rules" query={`${filters}${api}`.replace(/^&/, "")} count={first?.total ?? null} />
        {canEdit && (
          <Button onClick={() => setEditing("new")} data-tour="new-rate-rule">
            <Icon name="add" /> {m.newRule}
          </Button>
        )}
      </div>
      <p className="text-sm text-muted-foreground">{m.rulesIntro}</p>
      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}
      {editing && (
        <RuleEditor
          key={editing === "new" ? "new" : editing.id}
          rule={editing === "new" ? undefined : editing}
          onCancel={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            setBanner({ kind: "ok", text: m.ruleSaved });
            setRefresh((r) => r + 1);
          }}
        />
      )}

      <FilterBar
        filters={[
          {
            key: "scopeKind",
            label: m.scope,
            options: RATE_SCOPES.map((value) => ({ value, label: m[`scope.${value}`] })),
          },
        ]}
        values={values}
        onChange={go}
        advanced={{ fields: advanced, conditions }}
      />
      <StatusTabs
        value={values.status ?? ""}
        onChange={(status) => go({ status, page: "" })}
        tabs={[
          { value: "InForce", label: m["status.InForce"], count: counts?.inForce, tone: "success" },
          { value: "Scheduled", label: m["status.Scheduled"], count: counts?.scheduled },
          { value: "Ended", label: m["status.Ended"], count: counts?.ended },
          { value: "", label: m.all, count: counts?.all },
        ]}
      />

      <KeysetRestartNotice show={recovery.restarted} />
      {result.status === "error" && !recovery.invalid && (
        <ListError message={result.message} problems={result.problems} onClear={clearAll} />
      )}
      <ResultCount count={first?.total ?? null} />
      {result.status === "ok" && counts?.all === 0 && !filtered ? (
        <EmptyState
          icon="tune"
          title={m.emptyTitle}
          body={m.emptyBody}
          action={
            canEdit ? (
              <Button onClick={() => setEditing("new")}>
                <Icon name="add" /> {m.newRule}
              </Button>
            ) : undefined
          }
        />
      ) : result.status === "ok" && result.data.items.length === 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <>
          <RuleTable
            rules={result.status === "ok" ? result.data.items : []}
            loading={result.status !== "ok"}
            canEdit={canEdit}
            tour="rate-rules-list"
            headers={{
              start: th("startMonth", m.startMonth),
              end: th("endMonth", m.endMonth),
              adjustment: th("adjustment", m.adjustment),
              scope: th("scopeKind", m.scope),
              target: th("targetKind", m.target),
            }}
            onEdit={(rule) => setEditing(rule)}
            onChanged={(b) => {
              setBanner(b);
              setRefresh((r) => r + 1);
            }}
          />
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
    </section>
  );
}
