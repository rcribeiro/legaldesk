import { useState } from "react";
import { Link } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { useAccess } from "@/auth/access";
import { accessMessages } from "@/auth/access-messages";
import { Button } from "@/components/ui/button";
import { Field, InlineForm, InlineFormActions, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { MonthInput } from "@/components/ui/month-input";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { ITEM_KINDS, type ArrangementPage, type ItemKind, type MatterCoverage } from "./api";
import { billingMessages } from "./messages";
import { firmMonth } from "./firm-month";

/**
 * A Matter's Billing card (spec §7): for each kind of item, the Billing Arrangement that bills it this month, or "not covered",
 * and "Change arrangement…", which moves the kind to another arrangement of the same Client from a month (spec §2 rule 6).
 * A child Matter (with a Parent Matter) is billed by its parent's arrangements (spec §2 rule 16): the card is read-only.
 */
export function MatterBillingCard({
  matterId,
  clientId,
  parent,
}: {
  matterId: string;
  clientId: string;
  parent?: { id: string; label: string } | null;
}) {
  const api = useApiClient();
  const { can } = useAccess();
  const { m: am } = useI18n(accessMessages);
  const { m, format, date } = useI18n(billingMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const coverage = useApi<MatterCoverage>(`/api/matters/${matterId}/billing-coverage?r=${refresh}`);
  const [moving, setMoving] = useState<ItemKind | null>(null);
  const arrangements = useApi<ArrangementPage>(
    moving ? `/api/billing-arrangements?clientId=${clientId}&pageSize=100&f=active:eq:true` : null,
  );
  const [target, setTarget] = useState("");
  const [from, setFrom] = useState(firmMonth);
  const [reason, setReason] = useState("");
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const canEdit = can("billing-arrangements.edit") && !parent;
  const message = (p: ApiProblem) => problemText(p, pm, date);

  async function move() {
    if (!moving) return;
    setBusy(true);
    const result = await api
      .post<MatterCoverage>(`/api/matters/${matterId}/billing-coverage/move`, {
        itemKind: moving,
        arrangementId: target || null,
        fromMonth: `${from}-01`,
        reason: reason.trim() || null,
      })
      .finally(() => setBusy(false));
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setBanner({ kind: "error", text: result.problems.length ? pm.attention : result.message });
      return;
    }
    setErrors({});
    setMoving(null);
    setReason("");
    setTarget("");
    setBanner({ kind: "ok", text: m.moved });
    setRefresh((r) => r + 1);
  }

  return (
    <section className="flex flex-col gap-3 rounded-lg border p-4" aria-labelledby="matter-billing-heading">
      <h2 id="matter-billing-heading" className="text-base font-semibold">
        {m.billingCard}
      </h2>
      <p className="text-xs text-muted-foreground">{m.billingCardHelp}</p>
      {parent && (
        <p className="text-sm" data-testid="child-of-parent">
          <Link to={`/matters/${parent.id}`} className="hover:underline">
            {format(m.childOfParent, { parent: parent.label })}
          </Link>
          <span className="block text-xs text-muted-foreground">{m.childOfParentHelp}</span>
        </p>
      )}
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      {coverage.status === "ok" && (
        <dl className="grid gap-2 sm:grid-cols-2">
          {ITEM_KINDS.map((kind) => {
            const current = coverage.data.kinds.find((k) => k.itemKind === kind)?.arrangement ?? null;
            return (
              <div key={kind} className="flex flex-col gap-1 rounded-sm border p-2">
                <dt className="text-xs font-semibold text-muted-foreground">{m[`kind.${kind}`]}</dt>
                <dd className="flex flex-wrap items-center justify-between gap-2 text-sm">
                  {current ? (
                    <Link to={`/billing-arrangements/${current.id}`} className="hover:underline">
                      {current.code} · {current.name}
                    </Link>
                  ) : (
                    <span className="text-destructive">{m.notCovered}</span>
                  )}
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    disabled={!canEdit}
                    title={parent ? m.childOfParentHelp : canEdit ? undefined : am.notPermitted}
                    aria-label={`${m.changeArrangement} ${m[`kind.${kind}`]}`}
                    onClick={() => setMoving(kind)}
                  >
                    <Icon name="swap_horiz" size="sm" /> {m.changeArrangement}
                  </Button>
                </dd>
              </div>
            );
          })}
        </dl>
      )}
      {coverage.status === "ok" && coverage.data.uncovered.length > 0 && (
        <div role="alert" className="rounded-sm border border-destructive p-2 text-sm" data-testid="uncovered">
          <p className="font-semibold text-destructive">{m.uncoveredTitle}</p>
          <ul className="list-disc pl-5">
            {coverage.data.uncovered.map((u) => (
              <li key={`${u.itemKind}-${u.month}`}>
                {format(m.uncoveredItem, {
                  kind: m[`kind.${u.itemKind}`],
                  month: `${u.month.slice(5, 7)}/${u.month.slice(0, 4)}`,
                  count: String(u.items),
                })}
              </li>
            ))}
          </ul>
          <p className="text-xs text-muted-foreground">{m.uncoveredHelp}</p>
          {can("billing-issues.view") && (
            <Link
              to={`/billing-issues?state=Open&f=matterId:in:${matterId}`}
              className="text-xs text-[var(--ds-foreground-brand)] hover:underline"
              data-testid="uncovered-issues-link"
            >
              {m.uncoveredIssues}
            </Link>
          )}
        </div>
      )}
      {!canEdit && !parent && <p className="text-xs text-muted-foreground">{am.notPermittedLong}</p>}
      {moving && (
        <InlineForm
          className="rounded-lg border p-3"
          aria-label={`${m.changeArrangement} ${m[`kind.${moving}`]}`}
          onSubmit={(e) => {
            e.preventDefault();
            void move();
          }}
        >
          <Field
            id="move-arrangement"
            label={`${m.moveTo} (${m[`kind.${moving}`]})`}
            required
            error={errors.arrangementId}
            className="min-w-64 flex-1"
          >
            <Select value={target} onChange={(e) => setTarget(e.target.value)}>
              <option value="" />
              {arrangements.status === "ok" &&
                arrangements.data.items.map((a) => (
                  <option key={a.id} value={a.id}>
                    {a.code} · {a.name}
                  </option>
                ))}
            </Select>
          </Field>
          <Field id="move-from" label={m.moveFrom} help={m.moveHelp} error={errors.fromMonth}>
            <MonthInput value={from} onChange={(e) => setFrom(e.target.value)} />
          </Field>
          <Field id="move-reason" label={m.reason} required error={errors.reason} className="min-w-48 flex-1">
            <Input value={reason} onChange={(e) => setReason(e.target.value)} />
          </Field>
          <InlineFormActions>
            <Button type="submit" disabled={busy}>
              {m.confirm}
            </Button>
            <Button type="button" variant="ghost" onClick={() => setMoving(null)}>
              {m.cancel}
            </Button>
          </InlineFormActions>
        </InlineForm>
      )}
    </section>
  );
}

/** A Client's Billing Arrangements, for the Client screen (spec §7 "Billing arrangements" tab). */
export function ClientArrangements({ clientId }: { clientId: string }) {
  const { m } = useI18n(billingMessages);
  const { can } = useAccess();
  const list = useApi<ArrangementPage>(`/api/billing-arrangements?clientId=${clientId}&pageSize=100`);
  return (
    <section className="flex flex-col gap-2 rounded-lg border p-4" aria-labelledby="client-arrangements-heading">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="client-arrangements-heading" className="text-base font-semibold">
          {m.clientArrangements}
        </h2>
        <div className="flex gap-2">
          <Button asChild variant="outline" size="sm">
            <Link to={`/billing-arrangements?clientId=${clientId}`}>
              <Icon name="list" size="sm" /> {m.all}
            </Link>
          </Button>
          {can("billing-arrangements.edit") && (
            <Button asChild variant="outline" size="sm">
              <Link to={`/billing-arrangements/new?clientId=${clientId}`}>
                <Icon name="add" size="sm" /> {m.newArrangement}
              </Link>
            </Button>
          )}
        </div>
      </div>
      {list.status === "ok" && list.data.items.length === 0 && (
        <p className="text-sm text-muted-foreground">{m.clientArrangementsEmpty}</p>
      )}
      {list.status === "ok" && list.data.items.length > 0 && (
        <ul className="flex flex-col gap-1 text-sm">
          {list.data.items.map((a) => (
            <li key={a.id}>
              <Link to={`/billing-arrangements/${a.id}`} className="hover:underline">
                {a.code} · {a.name}
              </Link>{" "}
              <span className="text-xs text-muted-foreground">{m[`status.${a.status}`]}</span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
