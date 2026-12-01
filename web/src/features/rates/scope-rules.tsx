import { useState } from "react";

import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type { RateRef, RateRule, RateRulePage, RateScope } from "./api";
import { RuleEditor } from "./rule-editor";
import { ruleMessages } from "./rule-messages";
import { RuleTable } from "./rule-table";

/**
 * The Rate Rules section of a Matter's or a Client's card: on a Matter, every rule that can apply to it with where it comes from
 * (`GET /api/matters/{id}/rate-rules`); on a Client, its own rules. New rules are created on this scope.
 */
export function ScopeRules({
  kind,
  scope,
  canEdit,
}: {
  kind: Extract<RateScope, "Client" | "Matter">;
  scope: RateRef;
  canEdit: boolean;
}) {
  const { m } = useI18n(ruleMessages);
  const [refresh, setRefresh] = useState(0);
  const [editing, setEditing] = useState<RateRule | "new" | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const forMatter = useApi<RateRule[]>(kind === "Matter" ? `/api/matters/${scope.id}/rate-rules?r=${refresh}` : null);
  const forClient = useApi<RateRulePage>(
    kind === "Client" ? `/api/rate-rules?scopeKind=Client&scopeId=${scope.id}&pageSize=100&r=${refresh}` : null,
  );
  const state = kind === "Matter" ? forMatter : forClient;
  const rules =
    kind === "Matter"
      ? forMatter.status === "ok"
        ? forMatter.data
        : []
      : forClient.status === "ok"
        ? forClient.data.items
        : [];
  const headingId = `${kind.toLowerCase()}-rules-heading`;

  return (
    <section className="flex flex-col gap-2" aria-labelledby={headingId} data-tour={`${kind.toLowerCase()}-rate-rules`}>
      <div className="flex flex-wrap items-center gap-2">
        <h3 id={headingId} className="mr-auto text-sm font-semibold">
          {kind === "Matter" ? m.matterRules : m.clientRules}
        </h3>
        {canEdit && !editing && (
          <Button variant="outline" size="sm" onClick={() => setEditing("new")}>
            <Icon name="add" /> {m.newRule}
          </Button>
        )}
      </div>
      <p className="text-xs text-muted-foreground">{kind === "Matter" ? m.matterRulesHelp : m.clientRulesHelp}</p>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      {editing && (
        <RuleEditor
          key={editing === "new" ? "new" : editing.id}
          rule={editing === "new" ? undefined : editing}
          fixedScope={editing === "new" ? { kind, ref: scope } : undefined}
          onCancel={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            setBanner({ kind: "ok", text: m.ruleSaved });
            setRefresh((r) => r + 1);
          }}
        />
      )}
      <RuleTable
        rules={rules}
        loading={state.status === "loading"}
        canEdit={canEdit}
        showScope={kind === "Matter"}
        onEdit={(rule) => setEditing(rule)}
        onChanged={(b) => {
          setBanner(b);
          setRefresh((r) => r + 1);
        }}
      />
    </section>
  );
}
