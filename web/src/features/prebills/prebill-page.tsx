import { useState } from "react";
import { Link, useNavigate, useParams } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import { ExportButton } from "@/components/list/sort-filter";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import type { Arrangement } from "@/features/billing-arrangements/api";
import { formatDecimalHours } from "@/features/time-entries/duration";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { useGet } from "./use-get";

import {
  cursorStack,
  instalmentOf,
  minimumOf,
  monthText,
  payorAmountsOf,
  reviewStates,
  type CursorStack,
  type Prebill,
  type PrebillBatch,
  type PrebillEventPage,
  type PrebillLine,
  type PrebillLinePage,
  type PrebillSection,
  type SnapshotPayor,
} from "./api";
import { CancelPrebillDialog } from "./cancel-dialog";
import { GenerateDialog } from "./generate-dialog";
import { prebillMessages, type PrebillMessages } from "./messages";

const LINES_PAGE = 50;

/**
 * A Pre-bill (docs/specs/prebill-emission.md §3.13): header and totals, the "values changed" banner with *Cancelar e gerar de
 * novo*, the Payors as the snapshot keeps them (share, effective terms with their origin, primary Invoice Contact), Matter
 * sections with their discount lines and Payor amounts, and one section's lines at a time, 50 per page by keyset (spec §4,
 * Browser: never more than one page of lines). Amounts only with `billing.view-amounts`.
 */
export function PrebillPage() {
  const { id = "" } = useParams();
  const api = useApiClient();
  const navigate = useNavigate();
  const { can, access } = useAccess();
  const { m, format, date, dateTime, money, number, locale } = useI18n(prebillMessages);
  const [reload, setReload] = useState(0);
  // The deprecated sections and Payor amounts until the summary-first page (docs/specs/prebill-review.md §8 step 4).
  const result = useGet<Prebill>(can("prebills.view") ? `/api/prebills/${id}?include=sections` : null, reload, true);
  const history = useGet<PrebillEventPage>(can("prebills.view") ? `/api/prebills/${id}/history` : null, reload);
  const prebill = result.status === "ok" ? result.data : null;
  const seesArrangements = can("billing-arrangements.view") || can("billing-arrangements.edit");
  const arrangement = useApi<Arrangement>(
    prebill?.arrangement && seesArrangements ? `/api/billing-arrangements/${prebill.arrangement.id}` : null,
  );
  const [open, setOpen] = useState<string | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [dialog, setDialog] = useState<"cancel" | "regenerate" | "retry" | null>(null);
  // One key per page visit: retrying "Cancelar e gerar de novo" never starts two batches.
  const [regenerateKey] = useState(() => crypto.randomUUID());
  const [retry, setRetry] = useState<string | null>(null);

  if (!can("prebills.view")) return <EmptyState icon="lock" title={m.noAccess} />;
  if (result.status === "error") return <EmptyState icon="search_off" title={m.notFound} />;
  if (!prebill) {
    return (
      <Table>
        <tbody>
          <SkeletonRows columns={4} />
        </tbody>
      </Table>
    );
  }

  const canCancel = can("prebills.cancel");
  const canRun = can("prebill-batches.run");
  const inReview = prebill.state === "InReview";
  const amounts = prebill.totals !== null;
  const amount = (value: number | null, currency = prebill.currency) =>
    value === null ? m.hidden : money(value, currency);
  const payorNames = new Map(
    (arrangement.status === "ok" ? arrangement.data.payors : []).map((p) => [p.id, p.personName ?? ""]),
  );
  const contactNames = new Map(
    (arrangement.status === "ok" ? arrangement.data.payors.flatMap((p) => p.contacts) : []).map((c) => [
      c.id,
      c.personName ?? "",
    ]),
  );
  const payors = prebill.snapshot?.payors ?? [];
  const payorLabel = (payorId: string, position?: number) =>
    payorNames.get(payorId) ||
    format(m.payorN, { n: String(position ?? payors.find((p) => p.payorId === payorId)?.position ?? "?") });
  const originLabel = (origin: string | undefined) => (origin === "Payor" ? m.originPayor : m.originArrangement);
  const cancelDisabledReason = !canCancel ? m.noCancelPermission : !inReview ? m.alreadyCanceled : undefined;
  const regenerateReason =
    !canCancel || !canRun
      ? m.regenerateNeeds
      : !inReview
        ? m.alreadyCanceled
        : !prebill.arrangement?.active
          ? m.regenerateNoArrangement
          : undefined;
  // A batch is seen by whoever started it (the Pre-bill's generator) or with prebill-batches.view-all (ADR-0047 §14).
  const seesBatch = prebill.generatedBy === access?.login || can("prebill-batches.view-all");

  async function regenerate(outcome: "ok" | "changed" | "error") {
    setDialog(null);
    if (outcome !== "ok" || !prebill) {
      setBanner({ kind: "error", text: outcome === "changed" ? m.changed : m.actionError });
      setReload((n) => n + 1);
      return;
    }
    setReload((n) => n + 1);
    if (!prebill.arrangement) return; // never reached: the action is disabled without an active arrangement
    const r = await api.post<PrebillBatch>(
      "/api/prebill-batches",
      {
        arrangementIds: [prebill.arrangement.id],
        feesFrom: prebill.feesFrom,
        feesTo: prebill.feesTo,
        itemKinds: ["Fees"],
      },
      { "Idempotency-Key": regenerateKey },
    );
    if (!r.ok) {
      // The Pre-bill is canceled already: say so, and offer to generate again with the same arrangement and period.
      const text = format(m.regenerateFailed, {
        number: String(prebill.number),
        reason: r.status === 409 ? m.inBatch : m.actionError,
      });
      setBanner({ kind: "error", text });
      setRetry(text);
      return;
    }
    navigate(`/prebill-batches/${r.data.id}`, {
      state: {
        started: r.data.number,
        banner: format(m.regenerated, { number: String(prebill.number), batch: String(r.data.number) }),
      },
    });
  }

  return (
    <section className="flex flex-col gap-5" aria-labelledby="prebill-heading">
      <div className="flex flex-wrap items-start gap-3">
        <div className="mr-auto flex flex-col gap-1">
          <Link to="/prebills" className="text-sm text-[var(--ds-foreground-brand)] hover:underline">
            <Icon name="arrow_back" size="sm" /> {m.title}
          </Link>
          <h1 id="prebill-heading" className="flex items-center gap-3 text-xl font-semibold">
            {format(m.prebillTitle, { number: String(prebill.number) })}
            <Badge tone={inReview ? "warning" : "neutral"}>{inReview ? m.stateInReview : m.stateCanceled}</Badge>
          </h1>
          <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5 text-sm" data-tour="prebill-header">
            <dt className="text-muted-foreground">{m.client}</dt>
            <dd>{prebill.client ? `${prebill.client.code} · ${prebill.client.name}` : "—"}</dd>
            <dt className="text-muted-foreground">{m.arrangement}</dt>
            <dd>
              {prebill.arrangement ? (
                seesArrangements ? (
                  <Link
                    to={`/billing-arrangements/${prebill.arrangement.id}`}
                    className="text-[var(--ds-foreground-brand)] hover:underline"
                  >
                    {prebill.arrangement.code} · {prebill.arrangement.name}
                  </Link>
                ) : (
                  `${prebill.arrangement.code} · ${prebill.arrangement.name}`
                )
              ) : (
                "—"
              )}
            </dd>
            <dt className="text-muted-foreground">{m.period}</dt>
            <dd>
              {prebill.feesFrom
                ? format(m.periodFromTo, { from: date(prebill.feesFrom), to: date(prebill.feesTo) })
                : format(m.periodUpTo, { to: date(prebill.feesTo) })}
            </dd>
            <dt className="text-muted-foreground">{m.currency}</dt>
            <dd>{prebill.currency}</dd>
          </dl>
          <p className="text-xs text-muted-foreground">
            {format(m.generatedInfo, { date: dateTime(prebill.generatedAt), by: prebill.generatedBy })}
            {prebill.batchId && (
              <>
                {" · "}
                {seesBatch ? (
                  <Link
                    to={`/prebill-batches/${prebill.batchId}`}
                    className="text-[var(--ds-foreground-brand)] hover:underline"
                  >
                    {m.actionBatch}
                  </Link>
                ) : (
                  <span title={m.batchHidden}>
                    {m.actionBatch} ({m.batchHidden})
                  </span>
                )}
              </>
            )}
          </p>
          {prebill.canceledAt && (
            <p className="text-sm text-muted-foreground">
              {format(m.canceledInfo, {
                date: dateTime(prebill.canceledAt),
                by: prebill.canceledBy ?? "",
                reason: prebill.cancelReason ?? "",
              })}
            </p>
          )}
        </div>
        <span title={cancelDisabledReason}>
          <Button
            variant="outline"
            disabled={!!cancelDisabledReason}
            data-tour="prebill-cancel"
            onClick={() => {
              setBanner(null);
              setDialog("cancel");
            }}
          >
            <Icon name="cancel" size="sm" /> {m.actionCancel}
          </Button>
        </span>
      </div>
      {cancelDisabledReason && <p className="-mt-3 text-right text-xs text-muted-foreground">{cancelDisabledReason}</p>}

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
          {retry === banner.text && prebill.arrangement && canRun && (
            <Button variant="outline" size="sm" className="ml-3" onClick={() => setDialog("retry")}>
              <Icon name="replay" size="sm" /> {m.retryGenerate}
            </Button>
          )}
        </p>
      )}

      {prebill.valuesChanged && (
        <div
          role="status"
          data-testid="values-changed"
          className="flex flex-wrap items-center gap-3 rounded-sm border border-[var(--ds-border-warning-base)] bg-[var(--ds-background-warning-emphasis)] p-3 text-sm text-[var(--ds-foreground-warning)]"
        >
          <Icon name="warning" />
          <div className="mr-auto">
            <p className="font-semibold">
              {prebill.valuesChangedBy === null
                ? m.valuesChangedNoAmount
                : format(m.valuesChanged, { amount: money(prebill.valuesChangedBy, prebill.currency) })}
            </p>
            <p>{m.valuesChangedHelp}</p>
          </div>
          <span title={regenerateReason}>
            <Button variant="outline" disabled={!!regenerateReason} onClick={() => setDialog("regenerate")}>
              <Icon name="refresh" size="sm" /> {m.regenerate}
            </Button>
          </span>
        </div>
      )}

      {!amounts && <p className="text-xs text-muted-foreground">{m.amountsHidden}</p>}
      {prebill.totals && (
        <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4" data-tour="prebill-totals">
          {(
            [
              [m.feesGross, prebill.totals.feesGross],
              [m.discounts, prebill.totals.discounts],
              [m.feesNet, prebill.totals.feesNet],
              [m.total, prebill.totals.total],
            ] as const
          ).map(([label, value]) => (
            <div key={label} className="rounded-sm border p-3">
              <dt className="text-xs text-muted-foreground">{label}</dt>
              <dd className="text-lg font-semibold tabular-nums">{money(value, prebill.currency)}</dd>
            </div>
          ))}
        </dl>
      )}

      {prebill.billingIssueIds.length > 0 && prebill.batchId && (
        <p className="text-sm">
          <Icon name="assignment_late" size="sm" />{" "}
          <Link
            to={`/billing-issues?state=All&batchId=${prebill.batchId}${prebill.arrangement ? `&arrangementId=${prebill.arrangement.id}` : ""}`}
            className="text-[var(--ds-foreground-brand)] hover:underline"
          >
            {m.issuesLink}
          </Link>
        </p>
      )}

      {payors.length > 0 && (
        <section aria-labelledby="prebill-payors" data-tour="prebill-payors" className="flex flex-col gap-2">
          <h2 id="prebill-payors" className="text-base font-semibold">
            {m.payorsTitle}
          </h2>
          <Table>
            <thead>
              <tr>
                <Th>{m.payorsTitle}</Th>
                <Th className="text-right">{m.share}</Th>
                <Th>{m.payorDiscount}</Th>
                <Th>{m.payorCurrency}</Th>
                <Th>{m.payorLanguage}</Th>
                <Th>{m.primaryContact}</Th>
              </tr>
            </thead>
            <tbody>
              {payors.map((p) => (
                <PayorRow
                  key={p.payorId}
                  payor={p}
                  m={m}
                  name={payorLabel(p.payorId, p.position)}
                  contact={contactNameOf(p, contactNames)}
                  origin={originLabel}
                  share={number(p.share, p.share % 1 === 0 ? 0 : 2)}
                  percent={(v) => number(v, v % 1 === 0 ? 0 : 2)}
                />
              ))}
            </tbody>
          </Table>
        </section>
      )}

      <section aria-labelledby="prebill-sections" className="flex flex-col gap-3" data-tour="prebill-sections">
        <div className="flex flex-wrap items-center gap-3">
          <h2 id="prebill-sections" className="mr-auto text-base font-semibold">
            {m.sectionsTitle}
          </h2>
          <span data-tour="prebill-export">
            <ExportButton
              list="prebill-lines"
              query={`prebillId=${prebill.id}`}
              count={prebill.lines}
              label={m.exportLines}
            />
          </span>
        </div>
        {prebill.sectionsTruncated && <p className="text-sm text-muted-foreground">{m.sectionsTruncated}</p>}
        {prebill.sections.map((section) => (
          <SectionCard
            key={section.matterId}
            prebill={prebill}
            section={section}
            open={open === section.matterId}
            onToggle={() => setOpen((o) => (o === section.matterId ? null : section.matterId))}
            payorLabel={payorLabel}
            amount={amount}
            hours={(minutes) => formatDecimalHours(minutes, locale)}
          />
        ))}
      </section>

      <section aria-labelledby="prebill-history" className="flex flex-col gap-2">
        <h2 id="prebill-history" className="text-base font-semibold">
          {m.history}
        </h2>
        {history.status === "ok" && history.data.items.length === 0 && (
          <p className="text-sm text-muted-foreground">{m.historyEmpty}</p>
        )}
        {history.status === "ok" && history.data.items.length > 0 && (
          <ol className="flex flex-col gap-2 text-sm" data-testid="prebill-history">
            {history.data.items.map((e, n) => (
              <li key={n} className="border-l-2 pl-3">
                <span className="font-semibold">{m[`event.${e.kind}`]}</span>{" "}
                <span className="text-muted-foreground">
                  {dateTime(e.at)} · {e.by}
                </span>
                {e.reason && <span className="block">{e.reason}</span>}
              </li>
            ))}
          </ol>
        )}
      </section>

      {dialog === "cancel" && (
        <CancelPrebillDialog
          prebill={prebill}
          onClose={() => setDialog(null)}
          onDone={(outcome) => {
            setDialog(null);
            setBanner(
              outcome === "ok"
                ? { kind: "ok", text: format(m.canceled, { number: String(prebill.number) }) }
                : { kind: "error", text: outcome === "changed" ? m.changed : m.actionError },
            );
            setReload((n) => n + 1);
          }}
        />
      )}
      {dialog === "retry" && prebill.arrangement && (
        <GenerateDialog
          open
          onOpenChange={(open) => !open && setDialog(null)}
          arrangement={{
            id: prebill.arrangement.id,
            label: `${prebill.arrangement.code} · ${prebill.arrangement.name}`,
          }}
          period={{ from: prebill.feesFrom, to: prebill.feesTo }}
        />
      )}
      {dialog === "regenerate" && (
        <CancelPrebillDialog
          prebill={prebill}
          title={format(m.regenerateTitle, { number: String(prebill.number) })}
          description={m.regenerateBody}
          confirmLabel={m.regenerate}
          initialReason={m.regenerateReason}
          onClose={() => setDialog(null)}
          onDone={(outcome) => void regenerate(outcome)}
        />
      )}
    </section>
  );
}

function contactNameOf(payor: SnapshotPayor, names: Map<string, string>): string | null {
  const primary = payor.invoiceContacts?.find((c) => c.primary) ?? payor.invoiceContacts?.[0];
  return primary ? names.get(primary.contactId) || null : null;
}

function PayorRow({
  payor,
  m,
  name,
  contact,
  origin,
  share,
  percent,
}: {
  payor: SnapshotPayor;
  m: PrebillMessages;
  name: string;
  contact: string | null;
  origin: (o: string | undefined) => string;
  share: string;
  percent: (value: number) => string;
}) {
  const o = payor.overrides;
  const withOrigin = (value: string | null | undefined, from: string | undefined) =>
    value ? (
      <>
        {value} <span className="text-xs text-muted-foreground">({origin(from)})</span>
      </>
    ) : (
      <span className="text-muted-foreground">{m.none}</span>
    );
  return (
    <tr data-testid="prebill-payor">
      <Td>{name}</Td>
      <Td className="text-right tabular-nums">{share}%</Td>
      <Td>
        {withOrigin(o?.discount?.percent != null ? `${percent(o.discount.percent)}%` : null, o?.discount?.origin)}
      </Td>
      <Td>{withOrigin(o?.currency?.currencyCode, o?.currency?.origin)}</Td>
      <Td>{withOrigin(o?.invoiceLanguage?.language, o?.invoiceLanguage?.origin)}</Td>
      <Td>{contact ?? <span className="text-muted-foreground">{m.none}</span>}</Td>
    </tr>
  );
}

function SectionCard({
  prebill,
  section,
  open,
  onToggle,
  payorLabel,
  amount,
  hours,
}: {
  prebill: Prebill;
  section: PrebillSection;
  open: boolean;
  onToggle: () => void;
  payorLabel: (payorId: string, position?: number) => string;
  amount: (value: number | null, currency?: string) => string;
  hours: (minutes: number) => string;
}) {
  const { m, format, number } = useI18n(prebillMessages);
  const amounts = prebill.totals !== null;
  const payorAmounts = payorAmountsOf(prebill.payorAmounts, section.matterId);
  const panel = `prebill-section-${section.matterId}`;
  return (
    <div className="rounded-sm border" data-testid="prebill-section">
      <div className="flex flex-wrap items-center gap-3 p-3">
        <button
          type="button"
          aria-expanded={open}
          aria-controls={panel}
          onClick={onToggle}
          className="mr-auto flex items-center gap-2 text-left"
        >
          <Icon name={open ? "expand_less" : "expand_more"} />
          <span>
            <span className="font-semibold">
              {section.matterCode} · {section.matterTitle}
            </span>
            <span className="block text-xs text-muted-foreground">
              {format(m.sectionSummary, { lines: String(section.lines), hours: hours(section.minutes) })} ·{" "}
              {open ? m.hideLines : m.showLines}
            </span>
          </span>
        </button>
        {amounts && (
          <dl className="flex gap-4 text-sm tabular-nums">
            <div>
              <dt className="text-xs text-muted-foreground">{m.feesGross}</dt>
              <dd>{amount(section.feesGross)}</dd>
            </div>
            <div>
              <dt className="text-xs text-muted-foreground">{m.discounts}</dt>
              <dd>{amount(section.discounts)}</dd>
            </div>
            <div>
              <dt className="text-xs text-muted-foreground">{m.feesNet}</dt>
              <dd className="font-semibold">{amount(section.feesNet)}</dd>
            </div>
          </dl>
        )}
      </div>

      {section.discountLines.length > 0 && (
        <div className="border-t px-3 py-2">
          <h3 className="text-xs font-semibold text-muted-foreground uppercase">{m.discountLines}</h3>
          <ul className="flex flex-col gap-1 text-sm" data-testid="prebill-discounts">
            {section.discountLines.map((d) => (
              <li
                key={`${d.position}-${d.month ?? ""}-${d.payorId ?? ""}`}
                className="flex flex-wrap items-baseline gap-2"
              >
                <span className="mr-auto">
                  {d.label}
                  {d.percent !== null &&
                    ` (${format(m.discountPercent, { percent: number(d.percent, d.percent % 1 === 0 ? 0 : 2) })})`}{" "}
                  <Badge>{originOf(m, d.source)}</Badge>
                  {d.payorId && (
                    <span className="ml-1 text-xs text-muted-foreground">
                      {format(m.discountForPayor, { payor: payorLabel(d.payorId) })}
                    </span>
                  )}
                  {d.month && (
                    <span className="ml-1 text-xs text-muted-foreground" data-testid="prebill-discount-month">
                      {format(m.discountMonth, { month: monthText(d.month) })}
                    </span>
                  )}
                </span>
                {amounts && <span className="tabular-nums">−{amount(d.amount)}</span>}
              </li>
            ))}
          </ul>
        </div>
      )}

      {payorAmounts.length > 1 && amounts && (
        <div className="border-t px-3 py-2">
          <h3 className="text-xs font-semibold text-muted-foreground uppercase">{m.payorAmounts}</h3>
          <table className="w-full text-sm" data-testid="prebill-payor-amounts">
            <thead>
              <tr className="text-xs text-muted-foreground">
                <th className="text-left font-normal">{m.payorsTitle}</th>
                <th className="text-right font-normal">{m.gross}</th>
                <th className="text-right font-normal">{m.discounts}</th>
                <th className="text-right font-normal">{m.net}</th>
              </tr>
            </thead>
            <tbody>
              {payorAmounts.map((p) => (
                <tr key={`${p.payorId}-${p.itemKind}`}>
                  <td>{payorLabel(p.payorId, p.payorPosition)}</td>
                  <td className="text-right tabular-nums">{amount(p.gross)}</td>
                  <td className="text-right tabular-nums">{amount(p.discounts)}</td>
                  <td className="text-right tabular-nums">{amount(p.net)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {open && (
        <div id={panel} className="border-t p-3">
          <SectionLines prebill={prebill} matterId={section.matterId} hours={hours} />
        </div>
      )}
    </div>
  );
}

function originOf(m: PrebillMessages, source: string): string {
  switch (source) {
    case "matter":
      return m["origin.matter"];
    case "payor":
      return m["origin.payor"];
    case "invoice":
      return m["origin.invoice"];
    default:
      return m["origin.arrangement"];
  }
}

/** One section's lines, one keyset page of 50 at a time (spec §4, Browser), with the names and texts the API sends with them. */
function SectionLines({
  prebill,
  matterId,
  hours,
}: {
  prebill: Prebill;
  matterId: string;
  hours: (minutes: number) => string;
}) {
  const { m, format, date, money } = useI18n(prebillMessages);
  const [cursors, setCursors] = useState<CursorStack>([]);
  const after = cursorStack.current(cursors);
  const page = useApi<PrebillLinePage>(
    `/api/prebills/${prebill.id}/lines?matterId=${matterId}&pageSize=${LINES_PAGE}${after ? `&after=${encodeURIComponent(after)}` : ""}`,
  );
  const lines = page.status === "ok" ? page.data.items : null;

  const amounts = prebill.totals !== null;
  const kindLabel = (line: PrebillLine) => {
    if (line.kind === "TimeInFixedFee") return m.includedInFixedFee;
    if (line.kind === "ExcessAllowance") {
      const a = minimumOf(line.instalment);
      const [from, to] = (a?.period ?? "").split("/");
      return format(a?.late ? m.kindExcessLate : m.kindExcessAllowance, {
        period: from && to ? `${date(from)} – ${date(to)}` : "",
      });
    }
    if (line.kind === "InvoiceCapExcess") return m.kindInvoiceCapExcess;
    if (line.kind === "CarriedBalanceDraw") return m.kindCarriedBalanceDraw;
    if (line.kind === "OverallCapExcess") return m.kindOverallCapExcess;
    if (line.kind === "MinimumAdjustment") {
      const a = minimumOf(line.instalment);
      const [from, to] = (a?.period ?? "").split("/");
      const period = from && to ? `${date(from)} – ${date(to)}` : "";
      // Late entries of a billed period: what they add to it. Without amounts the sign isn't known: a plain minimum only ever
      // tops up; the other calculations say "adjustment".
      const label = a?.late
        ? m.kindMinimumLate
        : line.value !== null && line.value < 0
          ? a?.variant === "MinimumDiscount"
            ? m.kindMinimumDiscount
            : m.kindMinimumAdjustment
          : line.value !== null || a?.variant === "Plain"
            ? m.kindMinimumComplement
            : m.kindMinimumAdjustment;
      return format(label, { period });
    }
    if (line.kind === "Instalment") {
      const i = instalmentOf(line.instalment);
      const head = i?.number ? format(m.kindInstalment, { number: String(i.number) }) : m.kindInstalmentNoNumber;
      return i?.description ? `${head} – ${i.description}` : head;
    }
    return m.kindTime;
  };

  if (page.status === "error") return <p className="text-sm text-destructive">{m.linesError}</p>;
  if (lines && lines.length === 0 && cursors.length === 0) {
    return <p className="text-sm text-muted-foreground">{m.linesEmpty}</p>;
  }
  return (
    <div className="flex flex-col gap-2">
      <Table data-testid="prebill-lines">
        <thead>
          <tr>
            <Th>{m.lineDay}</Th>
            <Th>{m.lineItem}</Th>
            <Th>{m.lineProfessional}</Th>
            <Th className="text-right">{m.lineTime}</Th>
            {amounts && <Th className="text-right">{m.lineRate}</Th>}
            {amounts && <Th className="text-right">{m.lineValue}</Th>}
            <Th>{m.lineReview}</Th>
          </tr>
        </thead>
        <tbody>
          {!lines && <SkeletonRows columns={amounts ? 7 : 5} rows={3} />}
          {lines?.map((line) => {
            const review = reviewStates(line.reviewState);
            const currency = line.rateCurrency ?? prebill.currency;
            return (
              <tr key={line.id} data-testid="prebill-line">
                <Td className="tabular-nums">{date(line.day)}</Td>
                <Td>
                  {kindLabel(line)}
                  {line.activityType && (
                    <span className="block text-xs text-muted-foreground">{line.activityType}</span>
                  )}
                  {line.narrative && (
                    <span className="block max-w-md text-xs whitespace-pre-line">{line.narrative}</span>
                  )}
                </Td>
                <Td>{line.billedAs ?? "—"}</Td>
                <Td className="text-right tabular-nums">{line.minutes === null ? "—" : hours(line.minutes)}</Td>
                {amounts && (
                  <Td className="text-right tabular-nums">{line.rate === null ? "—" : money(line.rate, currency)}</Td>
                )}
                {amounts && (
                  <Td className="text-right tabular-nums">{line.value === null ? "—" : money(line.value, currency)}</Td>
                )}
                <Td>
                  <span className="flex flex-wrap gap-1">
                    {review.approval && (
                      <Badge tone={review.approval === "Approved" ? "success" : "warning"}>
                        {reviewLabel(m, "approval", review.approval)}
                      </Badge>
                    )}
                    {review.billingReview && (
                      <Badge tone={review.billingReview === "Reviewed" ? "success" : "warning"}>
                        {reviewLabel(m, "billingReview", review.billingReview)}
                      </Badge>
                    )}
                  </span>
                </Td>
              </tr>
            );
          })}
        </tbody>
      </Table>
      {page.status === "ok" && (cursorStack.hasPrevious(cursors) || page.data.next) && (
        <nav className="flex items-center justify-end gap-2 text-sm" aria-label={m.pages}>
          <Button
            variant="outline"
            size="sm"
            disabled={!cursorStack.hasPrevious(cursors)}
            onClick={() => setCursors((c) => cursorStack.previous(c))}
          >
            {m.newer}
          </Button>
          <Button
            variant="outline"
            size="sm"
            disabled={!page.data.next}
            onClick={() => setCursors((c) => cursorStack.next(c, page.data.next))}
          >
            {m.older}
          </Button>
        </nav>
      )}
    </div>
  );
}

function reviewLabel(m: PrebillMessages, kind: "approval" | "billingReview", value: string): string {
  const key = `${kind}.${value}` as keyof PrebillMessages;
  return key in m ? m[key] : value;
}
