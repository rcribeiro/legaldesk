import { useEffect, useRef, useState } from "react";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import type { ProfessionalOption } from "@/features/time-entries/api";
import { ProfessionalPicker } from "@/features/time-entries/professional-picker";
import { useI18n } from "@/i18n/i18n";

import { prebillReviewersMessages } from "./prebill-reviewers-messages";

const LIMIT = 10;

type Reviewer = { professionalId: string; initials: string; name: string; mayReview: boolean };
type ReviewersView = { version: number; reviewers: Reviewer[] };

/**
 * "Revisores da pré-fatura" on a Billing Arrangement (ADR-0060 §2.3; billing-arrangements.md §1.4): an ordered list of up to 10
 * people who may review Pre-bills, used for a section whose Matter's route (and its parent's) gives nobody. Saved on its own against
 * the page's current arrangement version (`version`), and hands the new one back so the rule's and Cobertura's other saves keep working
 * without losing their unsaved edits. The picker lists only people who may review; one who
 * later lost the Permission stays, marked, until removed (§5). Rows move with buttons that keep keyboard focus and announce the new
 * place, as Outros revisores on the Matter.
 */
export function PrebillReviewersEditor({
  arrangementId,
  version,
  canEdit: mayEdit,
  active,
  onSaved,
}: {
  arrangementId: string;
  /** The arrangement's version as the page has it now: every save on the page raises it. */
  version: number;
  canEdit: boolean;
  /** An inactive arrangement generates no Pre-bills, so its list is read-only, as its Cobertura (the reason is shown). */
  active: boolean;
  onSaved: (text: string, version: number) => void;
}) {
  const canEdit = mayEdit && active;
  const api = useApiClient();
  const { m, format, count, date } = useI18n(prebillReviewersMessages);
  const { m: pm } = useI18n(problemMessages);
  const [view, setView] = useState<ReviewersView | null>(null);
  const [rows, setRows] = useState<Reviewer[]>([]);
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const buttons = useRef(new Map<string, { up: HTMLButtonElement | null; down: HTMLButtonElement | null }>());
  const pending = useRef<{ id: string; dir: "up" | "down" } | null>(null);

  useEffect(() => {
    let live = true;
    void api.get<ReviewersView>(`/api/billing-arrangements/${arrangementId}/prebill-reviewers`).then((r) => {
      if (live && r.ok) {
        setView(r.data);
        setRows(r.data.reviewers);
      }
    });
    return () => {
      live = false;
    };
  }, [api, arrangementId]);

  useEffect(() => {
    const target = pending.current;
    if (!target) return;
    pending.current = null;
    const row = buttons.current.get(target.id);
    (target.dir === "up" ? (row?.up ?? row?.down) : (row?.down ?? row?.up))?.focus();
  }, [rows]);

  const full = rows.length >= LIMIT;
  const dirty =
    view !== null && rows.map((r) => r.professionalId).join() !== view.reviewers.map((r) => r.professionalId).join();
  const message = (p: ApiProblem) => (m as Record<string, string>)[p.code] ?? problemText(p, pm, date);
  // Each refused person by name ("reviewers[i]" is the row sent), so several are fixed at once.
  const named = (p: ApiProblem) => {
    const row = /^reviewers\[(\d+)\]$/.exec(p.path)?.[1];
    const who = row === undefined ? undefined : rows[Number(row)];
    return who ? format(m.refused, { name: `${who.initials} ${who.name}`, reason: message(p) }) : message(p);
  };

  function moveTo(i: number, dir: "up" | "down") {
    const r = rows[i];
    if (!r) return;
    const to = dir === "up" ? i - 1 : i + 1;
    const next = [...rows];
    next.splice(i, 1);
    next.splice(to, 0, r);
    pending.current = { id: r.professionalId, dir };
    setAnnouncement(format(m.moved, { name: r.initials, position: count(to + 1), count: count(rows.length) }));
    setRows(next);
  }

  function ref(id: string, dir: "up" | "down") {
    return (el: HTMLButtonElement | null) => {
      const row = buttons.current.get(id) ?? { up: null, down: null };
      row[dir] = el;
      buttons.current.set(id, row);
    };
  }

  function add(o: ProfessionalOption | null) {
    if (!o || full || rows.some((r) => r.professionalId === o.id)) return;
    setRows([...rows, { professionalId: o.id, initials: o.initials, name: o.displayName ?? o.name, mayReview: true }]);
  }

  async function save() {
    if (!view) return;
    if (!dirty) return setFailure(m.noChanges);
    setBusy(true);
    const result = await api
      .put<ReviewersView>(`/api/billing-arrangements/${arrangementId}/prebill-reviewers`, {
        version,
        professionalIds: rows.map((r) => r.professionalId),
      })
      .finally(() => setBusy(false));
    if (!result.ok) {
      setFailure(
        result.status === 409
          ? pm.conflict
          : result.problems.length > 0
            ? result.problems.map(named).join(" ")
            : result.message,
      );
      return;
    }
    setFailure(null);
    setView(result.data);
    setRows(result.data.reviewers);
    onSaved(m.saved, result.data.version);
  }

  return (
    <section
      className="flex flex-col gap-2"
      aria-labelledby="arrangement-prebill-reviewers-heading"
      data-tour="arrangement-prebill-reviewers"
    >
      <h2 id="arrangement-prebill-reviewers-heading" className="text-base font-semibold">
        {m.title}
      </h2>
      {failure && (
        <p role="alert" className="text-sm text-destructive">
          {failure}
        </p>
      )}
      {canEdit ? (
        <Field
          id="arrangement-prebill-reviewer-add"
          label={m.add}
          help={full ? `${m.full} ${m.help}` : m.help}
          className="sm:max-w-md"
        >
          {full ? (
            <p className="text-sm text-muted-foreground">{m.full}</p>
          ) : (
            <ProfessionalPicker
              value={null}
              onChange={add}
              placeholder={m.search}
              searchPath="/api/professionals?status=Active&withLogin=true&reviewsPrebills=true&pageSize=8"
            />
          )}
        </Field>
      ) : (
        <p className="text-sm text-muted-foreground">
          {m.help} {mayEdit ? m.inactive : m.readOnly}
        </p>
      )}
      {view && rows.length === 0 && (
        <p className="text-sm text-muted-foreground" data-testid="prebill-reviewers-empty">
          {m.empty}
        </p>
      )}
      {rows.length > 0 && (
        <ol className="flex flex-col gap-1 sm:max-w-md" aria-label={m.order}>
          {rows.map((r, i) => (
            <li
              key={r.professionalId}
              className="flex items-center gap-1 rounded-sm border bg-muted px-2 py-0.5 text-sm"
            >
              <span className="w-6 shrink-0 text-right text-muted-foreground tabular-nums">{i + 1}.</span>
              <span className="min-w-0 flex-1 truncate">
                <span className="font-semibold">{r.initials}</span> {r.name}
              </span>
              {!r.mayReview && (
                <Badge tone="warning" title={m.mayNotReviewHelp}>
                  {m.mayNotReview}
                </Badge>
              )}
              {canEdit && (
                <>
                  {i === 0 ? (
                    <span className="inline-block h-6 w-8" aria-hidden="true" />
                  ) : (
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      ref={ref(r.professionalId, "up")}
                      aria-label={format(m.moveUp, { name: r.initials })}
                      onClick={() => moveTo(i, "up")}
                    >
                      <Icon name="arrow_upward" size="sm" />
                    </Button>
                  )}
                  {i === rows.length - 1 ? (
                    <span className="inline-block h-6 w-8" aria-hidden="true" />
                  ) : (
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      ref={ref(r.professionalId, "down")}
                      aria-label={format(m.moveDown, { name: r.initials })}
                      onClick={() => moveTo(i, "down")}
                    >
                      <Icon name="arrow_downward" size="sm" />
                    </Button>
                  )}
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    aria-label={format(m.remove, { name: r.initials })}
                    onClick={() => setRows(rows.filter((x) => x.professionalId !== r.professionalId))}
                  >
                    <Icon name="close" size="sm" />
                  </Button>
                </>
              )}
            </li>
          ))}
        </ol>
      )}
      <p role="status" aria-live="polite" className="sr-only">
        {announcement}
      </p>
      {canEdit && view && (
        <div>
          <Button
            type="button"
            variant="outline"
            disabled={busy}
            onClick={() => void save()}
            data-testid="prebill-reviewers-save"
          >
            <Icon name="save" /> {m.save}
          </Button>
        </div>
      )}
    </section>
  );
}
