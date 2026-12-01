import { useRef } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { MonthInput } from "@/components/ui/month-input";
import { firmMonth } from "@/features/billing-arrangements/firm-month";
import { useI18n } from "@/i18n/i18n";

import { adjustmentText, monthLabel, type RateRule } from "./api";
import { ruleMessages } from "./rule-messages";

/**
 * Rate Rules as rows: where each applies, whose rate, the adjustment, the months and the status, with the row "Ações" (edit, end,
 * delete). `headers` lets a page make the columns sortable; `showScope` hides the scope column on a Matter's or Client's card.
 */
export function RuleTable({
  rules,
  loading,
  canEdit,
  showScope = true,
  headers,
  onEdit,
  onChanged,
  tour,
}: {
  rules: RateRule[];
  loading?: boolean;
  canEdit: boolean;
  showScope?: boolean;
  headers?: Partial<Record<"scope" | "target" | "adjustment" | "start" | "end", React.ReactNode>>;
  onEdit: (rule: RateRule) => void;
  onChanged: (message: { kind: "ok" | "error"; text: string }) => void;
  tour?: string;
}) {
  const api = useApiClient();
  const { m, number } = useI18n(ruleMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const { confirm, dialog } = useConfirm();
  // The confirmation's month field writes here: the dialog answers after this render's closure was made.
  const lastMonth = useRef(firmMonth());

  async function end(rule: RateRule) {
    lastMonth.current = firmMonth();
    const ok = await confirm({
      title: m.endTitle,
      description: (
        <span className="flex flex-col gap-2">
          {m.endBody}
          <label className="flex flex-col gap-1 text-xs font-semibold">
            {m.endMonthLabel}
            <MonthInput defaultValue={firmMonth()} onChange={(e) => (lastMonth.current = e.target.value)} />
          </label>
        </span>
      ),
      confirmLabel: m.end,
    });
    if (!ok) return;
    const result = await api.put<RateRule>(`/api/rate-rules/${rule.id}`, {
      version: rule.version,
      scopeKind: rule.scopeKind,
      scopeId: rule.scope.id,
      targetKind: rule.targetKind,
      targetId: rule.target.id,
      adjustment: rule.adjustment,
      amount: rule.amount,
      percent: rule.percent,
      currency: rule.currency,
      combine: rule.combine,
      invoiceCategoryId: rule.invoiceCategory?.id ?? null,
      startMonth: rule.startMonth,
      endMonth: `${lastMonth.current}-01`,
      note: rule.note,
    });
    onChanged(
      result.ok
        ? { kind: "ok", text: m.ruleEnded }
        : {
            kind: "error",
            text: result.status === 409 ? pm.conflict : (result.problems[0]?.message ?? result.message),
          },
    );
  }

  async function remove(rule: RateRule) {
    const ok = await confirm({
      title: m.deleteTitle,
      description: m.deleteBody,
      confirmLabel: m.delete,
      destructive: true,
    });
    if (!ok) return;
    const result = await api.del(`/api/rate-rules/${rule.id}?version=${rule.version}`);
    onChanged(
      result.ok
        ? { kind: "ok", text: m.ruleDeleted }
        : {
            kind: "error",
            text:
              result.status === 409
                ? pm.conflict
                : result.problems.some((p) => p.code === "rule-in-use")
                  ? m.ruleInUse
                  : result.message,
          },
    );
  }

  const columns = showScope ? 7 : 6;
  return (
    <>
      {dialog}
      <Table data-tour={tour}>
        <thead>
          <tr>
            {showScope && (headers?.scope ?? <Th>{m.scope}</Th>)}
            {headers?.target ?? <Th>{m.target}</Th>}
            {headers?.adjustment ?? <Th>{m.adjustment}</Th>}
            {headers?.start ?? <Th>{m.startMonth}</Th>}
            {headers?.end ?? <Th>{m.endMonth}</Th>}
            <Th>{m.status}</Th>
            <Th>
              <span className="sr-only">{lm.actions}</span>
            </Th>
          </tr>
        </thead>
        <tbody>
          {loading ? (
            <SkeletonRows columns={columns} />
          ) : (
            rules.map((r) => (
              <tr
                key={r.id}
                className={r.status === "Ended" ? "text-muted-foreground hover:bg-muted" : "hover:bg-muted"}
              >
                {showScope && (
                  <Td>
                    <span className="text-xs text-muted-foreground">{m[`scope.${r.scopeKind}`]}</span>
                    <br />
                    <span className="font-mono">{r.scope.code}</span> {r.scope.name}
                  </Td>
                )}
                <Td>
                  <span className="text-xs text-muted-foreground">{m[`target.${r.targetKind}`]}</span>
                  <br />
                  <span className="font-mono">{r.target.code}</span> {r.target.name}
                  {r.invoiceCategory && (
                    <span className="block text-xs text-muted-foreground">
                      {m.invoiceCategory}: {r.invoiceCategory.code}
                    </span>
                  )}
                </Td>
                <Td>
                  {adjustmentText(r, number, m.useCategory)}
                  {r.combine && (
                    <span className="block text-xs text-muted-foreground">{m[`combine.${r.combine}`]}</span>
                  )}
                </Td>
                <Td>{monthLabel(r.startMonth)}</Td>
                <Td>{r.endMonth ? monthLabel(r.endMonth) : "–"}</Td>
                <Td>
                  <Badge tone={r.status === "InForce" ? "success" : "neutral"}>{m[`status.${r.status}`]}</Badge>
                </Td>
                <Td className="text-right">
                  {canEdit && (
                    <DropdownMenu>
                      <RowActionsTrigger />
                      <DropdownMenuContent>
                        <DropdownMenuItem onSelect={() => onEdit(r)}>
                          <Icon name="edit" size="sm" /> {m.edit}
                        </DropdownMenuItem>
                        {r.status !== "Ended" && (
                          <DropdownMenuItem onSelect={() => void end(r)}>
                            <Icon name="event_busy" size="sm" /> {m.end}
                          </DropdownMenuItem>
                        )}
                        {r.status === "Scheduled" && (
                          <DropdownMenuItem onSelect={() => void remove(r)}>
                            <Icon name="delete" size="sm" /> {m.delete}
                          </DropdownMenuItem>
                        )}
                      </DropdownMenuContent>
                    </DropdownMenu>
                  )}
                </Td>
              </tr>
            ))
          )}
        </tbody>
      </Table>
      {!loading && rules.length === 0 && <p className="text-sm text-muted-foreground">{m.noRules}</p>}
    </>
  );
}
