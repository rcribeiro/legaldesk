import { useEffect, useState, type ReactNode } from "react";

import { useApiClient } from "@/api/http";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import {
  isOpenPrebill,
  isOpenSection,
  sectionWhyNot,
  type FlowStep,
  type PrebillSectionRow,
  type PrebillState,
  type ReviewerOrigin,
  type SectionAction,
  type SectionReview,
} from "./api";
import { EDIT_TOTAL_ITEM, EditTotalMenuLabel } from "./edit-total-trigger";
import { StateDot } from "./navigator";
import { reviewMessages } from "./review-messages";
import { actError, useReviewPermissions, whyText, type ActDone } from "./review";
import { DelegateDialog, SectionStateBadge, TextDialog } from "./section-review";
import { workspaceMessages } from "./workspace-messages";

/**
 * The pinned section bar (docs/specs/prebill-review-ux-v2.md §2.2): the Matter, its reviewer flow (past steps struck through, the
 * current one marked), and the reviewer's acts, always on screen above the grid: Concluir (Ctrl+Enter), Passar a {next}, Delegar,
 * Mais (with restrictions, ask for a second review, send back, take over, the auto-advance preference) and Próximo (Alt+↓). Concluir
 * and Passar ask first.
 * When the User can't act, one line
 * under the bar says why. Every act sends the version the screen read and an Idempotency-Key; the workspace then confirms it and
 * opens the next section.
 */
export function SectionBar({
  prebillId,
  prebillState,
  section,
  review,
  flow,
  me,
  next,
  autoAdvance,
  onAutoAdvance,
  onNext,
  onActed,
  onStale,
  navButton,
  editTotal,
  origin,
}: {
  prebillId: string;
  prebillState: PrebillState;
  section: PrebillSectionRow;
  review: SectionReview;
  flow: FlowStep[];
  me: string | null;
  /** The next section in the navigator's order (null: the last). */
  next: { code: string } | null;
  autoAdvance: boolean;
  onAutoAdvance: (on: boolean) => void;
  onNext: () => void;
  onActed: (action: SectionAction, done: ActDone, label: string) => void;
  /** The section changed under the User (409 stale): reload it. */
  onStale: () => void;
  /** The phone's "Casos" button, shown at the start of the bar below lg. */
  navButton?: ReactNode;
  /** Mais › Editar total do caso… (docs/specs/prebill-review.md §3.5): its label, why not (undefined: allowed) and how to open it. */
  editTotal?: { label: string; why?: string; onOpen: () => void };
  /** Where the flow came from at generation (ADR-0060); no chip for the Matter's own route or none. */
  origin?: ReviewerOrigin;
}) {
  const api = useApiClient();
  const { m: w, format } = useI18n(workspaceMessages);
  const { m: r } = useI18n(reviewMessages);
  const permissions = useReviewPermissions();
  const { confirm, dialog: confirmDialog } = useConfirm();
  const [open, setOpen] = useState<null | "conclude" | "restrictions" | "return" | "delegate" | "second-review">(null);
  const [failure, setFailure] = useState<{ matterId: string; text: string } | null>(null);
  // An error belongs to the section it happened on: another section opens without it.
  const error = failure?.matterId === section.matterId ? failure.text : null;
  const setError = (text: string | null) => setFailure(text === null ? null : { matterId: section.matterId, text });
  const prebillOpen = isOpenPrebill(prebillState);
  const sectionOpen = isOpenSection(review.state);
  const code = section.matterCode;
  const at = flow.findIndex((f) => f.current);
  const nextStep = at >= 0 ? flow[at + 1] : undefined;
  const previousStep = at > 0 ? flow[at - 1] : undefined;

  const why = (action: SectionAction) => {
    const reason = sectionWhyNot(action, review, prebillOpen, permissions, me);
    return reason ? whyText(r, reason) : undefined;
  };
  const allowed = (action: SectionAction) => why(action) === undefined;

  async function act(action: SectionAction, body: Record<string, unknown>, label: string): Promise<boolean> {
    setError(null);
    const res = await api.post<ActDone>(
      `/api/prebills/${prebillId}/sections/${section.matterId}/${action}`,
      { contentVersion: review.contentVersion, ...body },
      { "Idempotency-Key": crypto.randomUUID() },
    );
    if (!res.ok) {
      setError(actError(r, res));
      if (res.code === "stale" || res.code === "invalid-state") onStale();
      return res.status !== 422;
    }
    onActed(action, res.data, label);
    return true;
  }

  async function simple(action: "reopen" | "assume" | "next-reviewer" | "previous-reviewer", label: string) {
    if (
      action === "reopen" &&
      !(await confirm({ title: format(r.reopenTitle, { code }), description: r.reopenBody, confirmLabel: r.reopen }))
    )
      return;
    if (
      action === "assume" &&
      !(await confirm({
        title: format(r.assumeTitle, { code }),
        description: format(r.assumeBody, { name: review.reviewerName ?? r.noReviewer }),
        confirmLabel: r.assume,
      }))
    )
      return;
    // Passar hands the Matter to someone else, and the User can't take it back (only the next reviewer can send it back):
    // confirm it, naming who gets it, whether it came from the button or Ctrl+Shift+Enter (§2.2).
    if (
      action === "next-reviewer" &&
      !(await confirm({
        title: format(w.passTitle, { code, name: nextStep?.name ?? r.noReviewer }),
        description: format(w.passBody, { name: nextStep?.name ?? r.noReviewer }),
        confirmLabel: label,
      }))
    )
      return;
    await act(action, {}, label);
  }

  const passLabel = nextStep?.name ? format(w.passTo, { name: firstName(nextStep.name) }) : w.passNone;
  // Ctrl+Enter concludes and Ctrl+Shift+Enter passes on (§4.4), each after its confirmation, except while typing in a field or
  // with a dialog open.
  // Subscribed again on every render, so the handler always sees this section's state.
  useEffect(() => {
    function onKey(e: KeyboardEvent) {
      if (e.key !== "Enter" || !(e.ctrlKey || e.metaKey) || e.altKey || !sectionOpen) return;
      const target = e.target as HTMLElement | null;
      if (target?.closest("input, textarea, select, [contenteditable=true], [role=dialog]")) return;
      e.preventDefault();
      if (!e.shiftKey && allowed("conclude")) setOpen("conclude");
      if (e.shiftKey && allowed("next-reviewer")) void simple("next-reviewer", passLabel);
    }
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  });

  const returnLabel = previousStep?.name
    ? format(w.returnTo, { name: firstName(previousStep.name) })
    : r.previousReviewer;
  const readOnly = !prebillOpen
    ? w.readOnlyClosed
    : !sectionOpen
      ? w.concludedNote
      : allowed("conclude")
        ? null
        : sectionWhyNot("conclude", review, prebillOpen, permissions, me) === "noReviewPermission"
          ? r.whyNoReviewPermission
          : review.reviewerName
            ? format(w.readOnly, { name: review.reviewerName })
            : w.readOnlyNone;

  return (
    <div className="flex shrink-0 flex-col gap-1 border-b pb-1.5" data-tour="workspace-section-bar">
      {confirmDialog}
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        {navButton}
        <h2 id="section-heading" className="flex min-w-0 items-center gap-2 text-sm font-semibold">
          <StateDot state={review.state} />
          <span className="tabular-nums">{code}</span>
          <span className="truncate font-normal" title={section.matterTitle}>
            {section.matterTitle}
          </span>
        </h2>
        <SectionStateBadge state={review.state} />
        <ol
          aria-label={w.flowLabel}
          className="flex flex-wrap items-center gap-1 text-xs text-muted-foreground"
          data-testid="section-flow"
          data-tour="workspace-flow"
        >
          {flow.length === 0 && <li>{w.flowNone}</li>}
          {flow.map((f, i) => (
            <li
              key={`${f.step}-${f.professionalId}`}
              className="flex items-center gap-1"
              aria-current={f.current ? "step" : undefined}
            >
              {i > 0 && <span aria-hidden>›</span>}
              <span
                title={`${f.name ?? ""}${f.current ? ` · ${w.flowCurrent}` : at >= 0 && i < at ? ` · ${w.flowDone}` : ""}`}
                className={cn(
                  f.current && "rounded-sm bg-secondary px-1 font-semibold text-[var(--ds-foreground-brand)]",
                  at >= 0 && i < at && "line-through",
                )}
              >
                {f.current && <span aria-hidden>▶ </span>}
                {f.name ? firstName(f.name) : (f.initials ?? "—")}
              </span>
            </li>
          ))}
        </ol>
        {origin && origin !== "Matter" && origin !== "None" && (
          <span
            className="rounded-sm border px-1.5 py-0.5 text-xs text-muted-foreground"
            title={w.originHelp}
            aria-label={`${w.originLabel}: ${w[`origin${origin}`]}`}
            data-testid="section-reviewer-origin"
            data-tour="workspace-reviewer-origin"
          >
            {w[`origin${origin}`]}
          </span>
        )}
        <div
          className="ml-auto flex flex-wrap items-center gap-1.5"
          role="group"
          aria-label={r.actions}
          data-tour="workspace-actions"
        >
          {sectionOpen ? (
            <Button
              size="sm"
              disabled={!allowed("conclude")}
              title={why("conclude") ?? w.concludeKeys}
              aria-description={why("conclude")}
              aria-keyshortcuts="Control+Enter"
              onClick={() => setOpen("conclude")}
              data-testid="section-conclude"
              data-tour="workspace-conclude"
            >
              <Icon name="task_alt" size="sm" /> {w.conclude}
              <kbd className="hidden font-normal opacity-80 xl:inline">{w.concludeKeys}</kbd>
            </Button>
          ) : (
            <>
              <span
                className="flex items-center gap-1 text-xs font-semibold text-success"
                data-testid="section-concluded"
              >
                <Icon name="check" size="sm" /> {w.concluded}
              </span>
              <Button
                variant="outline"
                size="sm"
                disabled={!allowed("reopen")}
                title={why("reopen")}
                aria-description={why("reopen")}
                onClick={() => void simple("reopen", r.reopen)}
                data-testid="section-reopen"
              >
                <Icon name="undo" size="sm" /> {w.reopen}
              </Button>
            </>
          )}
          {sectionOpen && (
            <Button
              variant="outline"
              size="sm"
              disabled={!allowed("next-reviewer")}
              title={why("next-reviewer")}
              aria-description={why("next-reviewer")}
              aria-keyshortcuts="Control+Shift+Enter"
              onClick={() => void simple("next-reviewer", passLabel)}
              data-testid="section-next"
              data-tour="workspace-pass"
            >
              {passLabel} <Icon name="chevron_right" size="sm" />
            </Button>
          )}
          {sectionOpen && (
            <Button
              variant="outline"
              size="sm"
              disabled={!allowed("delegate")}
              title={why("delegate")}
              aria-description={why("delegate")}
              onClick={() => setOpen("delegate")}
              data-testid="section-delegate"
              data-tour="workspace-delegate"
            >
              <Icon name="forward" size="sm" /> {w.delegate}
            </Button>
          )}
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button variant="outline" size="sm" data-testid="section-more" data-tour="workspace-more">
                {w.more} <Icon name="expand_more" size="sm" />
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end">
              <DropdownMenuItem
                disabled={!allowed("conclude")}
                reason={why("conclude")}
                onSelect={() => setOpen("restrictions")}
                data-testid="section-conclude-restrictions"
              >
                <Icon name="rule" size="sm" /> {r.concludeWithRestrictions}
              </DropdownMenuItem>
              <DropdownMenuItem
                disabled={!allowed("second-review")}
                reason={why("second-review")}
                onSelect={() => setOpen("second-review")}
                data-testid="section-second-review"
              >
                <Icon name="group_add" size="sm" /> {r.secondReview}
              </DropdownMenuItem>
              <DropdownMenuItem
                disabled={!allowed("previous-reviewer")}
                reason={why("previous-reviewer")}
                onSelect={() => void simple("previous-reviewer", returnLabel)}
                data-testid="section-previous"
              >
                <Icon name="arrow_back" size="sm" /> {returnLabel}
              </DropdownMenuItem>
              <DropdownMenuItem
                disabled={!allowed("return")}
                reason={why("return")}
                onSelect={() => setOpen("return")}
                data-testid="section-return"
              >
                <Icon name="reply" size="sm" /> {r.returnToReviewer}
              </DropdownMenuItem>
              {editTotal && (
                <DropdownMenuItem
                  disabled={editTotal.why !== undefined}
                  reason={editTotal.why}
                  onSelect={editTotal.onOpen}
                  className={EDIT_TOTAL_ITEM}
                  data-testid="section-edit-total"
                  data-tour="workspace-edit-total"
                >
                  <Icon name="calculate" size="sm" /> <EditTotalMenuLabel label={editTotal.label} why={editTotal.why} />
                </DropdownMenuItem>
              )}
              {permissions.delegate && (
                <DropdownMenuItem
                  disabled={!allowed("assume")}
                  reason={why("assume")}
                  onSelect={() => void simple("assume", r.assume)}
                  data-testid="section-assume"
                >
                  <Icon name="person_add" size="sm" /> {r.assume}
                </DropdownMenuItem>
              )}
              <DropdownMenuItem
                onSelect={() => onAutoAdvance(!autoAdvance)}
                title={w.autoAdvanceHelp}
                data-testid="section-auto-advance"
                role="menuitemcheckbox"
                aria-checked={autoAdvance}
              >
                <Icon name={autoAdvance ? "check_box" : "check_box_outline_blank"} size="sm" /> {w.autoAdvance}
              </DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
          <Button
            variant="outline"
            size="sm"
            disabled={next === null}
            title={next ? w.nextHint : w.nextNone}
            aria-description={next ? undefined : w.nextNone}
            aria-keyshortcuts="Alt+ArrowDown"
            onClick={onNext}
            data-testid="section-next-matter"
            data-tour="workspace-next"
          >
            <Icon name="arrow_downward" size="sm" /> {w.next}
          </Button>
        </div>
      </div>
      {readOnly && (
        <p className="text-xs text-muted-foreground" data-testid="section-read-only">
          <Icon name={sectionOpen ? "lock" : "check_circle"} size="sm" /> {readOnly}
        </p>
      )}
      {error && <Banner error>{error}</Banner>}

      {(open === "conclude" || open === "restrictions") && (
        <TextDialog
          title={format(open === "conclude" ? r.concludeTitle : r.restrictionsTitle, { code })}
          description={r.concludeConfirmBody}
          label={open === "restrictions" ? r.restriction : null}
          help={r.restrictionHelp}
          confirmLabel={open === "conclude" ? w.conclude : r.concludeWithRestrictions}
          onClose={() => setOpen(null)}
          onSubmit={(text) => act("conclude", open === "restrictions" ? { restriction: text } : {}, w.conclude)}
          m={r}
        />
      )}
      {open === "return" && (
        <TextDialog
          title={format(r.returnTitle, { code })}
          label={r.instruction}
          help={r.instructionHelp}
          confirmLabel={r.returnToReviewer}
          onClose={() => setOpen(null)}
          onSubmit={(text) => act("return", { instruction: text }, r.returnToReviewer)}
          m={r}
        />
      )}
      {open === "delegate" && (
        <DelegateDialog
          title={format(r.delegateTitle, { code })}
          onClose={() => setOpen(null)}
          onSubmit={(professionalId, reason) => act("delegate", { professionalId, reason }, r.delegate)}
        />
      )}
      {open === "second-review" && (
        <DelegateDialog
          title={format(r.secondReviewTitle, { code })}
          description={r.secondReviewBody}
          confirmLabel={r.secondReview}
          toLabel={r.secondReviewTo}
          toHelp={r.secondReviewToHelp}
          onClose={() => setOpen(null)}
          onSubmit={(professionalId, reason) => act("second-review", { professionalId, reason }, r.secondReview)}
        />
      )}
    </div>
  );
}

/** "Carla Souza" → "Carla": the flow names people as colleagues do; the full name is in the tooltip. */
function firstName(name: string): string {
  return name.split(/\s+/)[0] ?? name;
}
