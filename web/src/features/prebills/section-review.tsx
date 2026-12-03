import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Badge } from "@/components/ui/badge";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Dialog } from "@/components/ui/dialog";
import { Field, Input, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import type { ProfessionalOption } from "@/features/time-entries/api";
import { ProfessionalPicker } from "@/features/time-entries/professional-picker";
import { useI18n } from "@/i18n/i18n";

import {
  isOpenPrebill,
  isOpenSection,
  sectionActions,
  type FlowStep,
  type PrebillState,
  type SectionAction,
  type SectionReview,
  type SectionState,
} from "./api";
import { reviewMessages, type ReviewMessages } from "./review-messages";
import { actError, reviewedLabel, useReviewPermissions, type ActDone } from "./review";

/** The longest restriction or instruction the API takes (PrebillMatter.TextMaxLength). */
export const TEXT_MAX = 2000;

/** The badge of a section's review state. */
export function SectionStateBadge({ state }: { state: SectionState }) {
  const { m } = useI18n(reviewMessages);
  const tone =
    state === "Concluded"
      ? "success"
      : state === "ConcludedWithRestrictions" || state === "Returned"
        ? "warning"
        : "neutral";
  return (
    <Badge tone={tone} data-testid="section-state">
      {m[`sectionState.${state}`]}
    </Badge>
  );
}

/**
 * A section's review on its page (docs/specs/prebill-review.md §3.2, §3.15): state, Section Reviewer, the reviewer flow, the
 * returned or restricted banner, and the acts the User may take, each disabled with its reason. Every act asks or collects what it
 * needs in a dialog, sends the version the page read and an `Idempotency-Key`, and confirms with a banner.
 */
export function SectionReviewPanel({
  prebillId,
  prebillState,
  matterId,
  code,
  review,
  flow,
  returnedBy,
  onDone,
}: {
  prebillId: string;
  prebillState: PrebillState;
  matterId: string;
  code: string;
  review: SectionReview;
  flow: FlowStep[];
  returnedBy: string | null;
  onDone: (done: ActDone | null) => void;
}) {
  const api = useApiClient();
  const { m, format } = useI18n(reviewMessages);
  const permissions = useReviewPermissions();
  const { confirm, dialog } = useConfirm();
  const [open, setOpen] = useState<null | "conclude" | "restrictions" | "return" | "delegate">(null);
  const [message, setMessage] = useState<{ text: string; error: boolean } | null>(null);
  const prebillOpen = isOpenPrebill(prebillState);
  const allowed = sectionActions(review, prebillOpen, permissions);
  const sectionOpen = isOpenSection(review.state);

  /** Why an act is disabled (WCAG: a disabled control says why). */
  function why(action: SectionAction): string | undefined {
    if (allowed[action]) return undefined;
    if (!prebillOpen) return m.whyNotInReview;
    if (action === "conclude" || action === "delegate" || action === "assume" || action.endsWith("reviewer")) {
      if (!sectionOpen) return m.whyConcluded;
    } else if (sectionOpen) return m.whyOpen;
    if (action === "next-reviewer" && !review.hasNext) return m.whyNoNext;
    if (action === "previous-reviewer" && !review.hasPrevious) return m.whyNoPrevious;
    if (action === "return") return m.whyNotRecall;
    if (action === "delegate" || action === "assume" || action.endsWith("reviewer")) return m.whyNotDelegate;
    return m.whyNotReviewer;
  }

  async function act(action: SectionAction, body: Record<string, unknown>, label: string): Promise<boolean> {
    const r = await api.post<ActDone>(
      `/api/prebills/${prebillId}/sections/${matterId}/${action}`,
      { contentVersion: review.contentVersion, ...body },
      { "Idempotency-Key": crypto.randomUUID() },
    );
    if (!r.ok) {
      setMessage({ text: actError(m, r), error: true });
      if (r.code === "stale") onDone(null); // reload: the page shows what changed
      return r.status === 422 ? false : true;
    }
    const rolled = r.data.prebillState !== prebillState ? reviewedLabelOrNull(r.data.prebillState) : null;
    setMessage({
      text: rolled ? format(m.rolledUp, { state: rolled }) : format(m.saved, { action: label, code }),
      error: false,
    });
    onDone(r.data);
    return true;
  }

  function reviewedLabelOrNull(state: PrebillState): string | null {
    return reviewedLabel(m, state);
  }

  async function simple(action: "reopen" | "assume" | "next-reviewer" | "previous-reviewer", label: string) {
    if (
      action === "reopen" &&
      !(await confirm({ title: format(m.reopenTitle, { code }), description: m.reopenBody, confirmLabel: m.reopen }))
    )
      return;
    if (
      action === "assume" &&
      !(await confirm({
        title: format(m.assumeTitle, { code }),
        description: format(m.assumeBody, { name: review.reviewerName ?? m.noReviewer }),
        confirmLabel: m.assume,
      }))
    )
      return;
    await act(action, {}, label);
  }

  const button = (action: SectionAction, label: string, onClick: () => void, icon: string, testId: string) => (
    <Button
      variant="outline"
      size="sm"
      disabled={!allowed[action]}
      title={why(action)}
      aria-description={why(action)}
      onClick={onClick}
      data-testid={testId}
    >
      <Icon name={icon} size="sm" /> {label}
    </Button>
  );

  return (
    <section
      aria-labelledby="section-review-heading"
      className="flex flex-col gap-3 rounded-sm border p-3"
      data-tour="section-review"
    >
      {dialog}
      <div className="flex flex-wrap items-center gap-3">
        <h2 id="section-review-heading" className="text-sm font-semibold">
          {m.reviewer}
        </h2>
        <span data-testid="section-reviewer">
          {review.reviewerName ? `${review.reviewerInitials ?? ""} · ${review.reviewerName}` : m.noReviewer}
        </span>
        <SectionStateBadge state={review.state} />
      </div>
      {review.state === "Returned" && review.returnInstruction && (
        <Banner error={false}>
          {format(m.returnedBanner, { by: returnedBy ?? "", instruction: review.returnInstruction })}
        </Banner>
      )}
      {review.state === "ConcludedWithRestrictions" && review.restriction && (
        <Banner error={false}>{format(m.restrictionBanner, { restriction: review.restriction })}</Banner>
      )}
      {message && (
        <div role="status" data-testid="section-review-message">
          <Banner error={message.error}>{message.text}</Banner>
        </div>
      )}
      <div className="flex flex-wrap gap-2" data-tour="section-review-actions" role="group" aria-label={m.actions}>
        {button("conclude", m.conclude, () => setOpen("conclude"), "task_alt", "section-conclude")}
        {button(
          "conclude",
          m.concludeWithRestrictions,
          () => setOpen("restrictions"),
          "rule",
          "section-conclude-restrictions",
        )}
        {button("reopen", m.reopen, () => void simple("reopen", m.reopen), "undo", "section-reopen")}
        {button("return", m.returnToReviewer, () => setOpen("return"), "reply", "section-return")}
        <span data-tour="section-delegate">
          {button("delegate", m.delegate, () => setOpen("delegate"), "forward", "section-delegate")}
        </span>
        <span className="flex flex-wrap gap-2" data-tour="section-flow-moves">
          {button(
            "previous-reviewer",
            m.previousReviewer,
            () => void simple("previous-reviewer", m.previousReviewer),
            "arrow_back",
            "section-previous",
          )}
          {button(
            "next-reviewer",
            m.nextReviewer,
            () => void simple("next-reviewer", m.nextReviewer),
            "arrow_forward",
            "section-next",
          )}
        </span>
        {permissions.delegate &&
          button("assume", m.assume, () => void simple("assume", m.assume), "person_add", "section-assume")}
      </div>
      <details data-tour="section-flow">
        <summary className="cursor-pointer text-sm text-muted-foreground">{m.flow}</summary>
        {flow.length === 0 ? (
          <p className="text-sm text-muted-foreground">{m.flowEmpty}</p>
        ) : (
          <ol className="mt-1 list-decimal pl-6 text-sm" data-testid="section-flow">
            {flow.map((f) => (
              <li key={`${f.step}-${f.professionalId}`} aria-current={f.current ? "step" : undefined}>
                {f.initials ? `${f.initials} · ` : ""}
                {f.name ?? "—"} {f.current && <Badge>{m.flowCurrent}</Badge>}
              </li>
            ))}
          </ol>
        )}
      </details>

      {(open === "conclude" || open === "restrictions") && (
        <TextDialog
          title={format(open === "conclude" ? m.concludeTitle : m.restrictionsTitle, { code })}
          description={m.concludeBody}
          label={open === "restrictions" ? m.restriction : null}
          help={m.restrictionHelp}
          confirmLabel={open === "conclude" ? m.conclude : m.concludeWithRestrictions}
          onClose={() => setOpen(null)}
          onSubmit={(text) => act("conclude", open === "restrictions" ? { restriction: text } : {}, m.conclude)}
          m={m}
        />
      )}
      {open === "return" && (
        <TextDialog
          title={format(m.returnTitle, { code })}
          label={m.instruction}
          help={m.instructionHelp}
          confirmLabel={m.returnToReviewer}
          onClose={() => setOpen(null)}
          onSubmit={(text) => act("return", { instruction: text }, m.returnToReviewer)}
          m={m}
        />
      )}
      {open === "delegate" && (
        <DelegateDialog
          title={format(m.delegateTitle, { code })}
          onClose={() => setOpen(null)}
          onSubmit={(professionalId, reason) => act("delegate", { professionalId, reason }, m.delegate)}
        />
      )}
    </section>
  );
}

/** A dialog that collects one text (required when it has a label) and submits it; stays open on a 422. */
export function TextDialog({
  title,
  description,
  label,
  help,
  confirmLabel,
  onClose,
  onSubmit,
  m,
}: {
  title: string;
  description?: string;
  label: string | null;
  help: string;
  confirmLabel: string;
  onClose: () => void;
  onSubmit: (text: string) => Promise<boolean>;
  m: ReviewMessages;
}) {
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const required = label !== null;
  return (
    <Dialog
      open
      onOpenChange={(o) => !o && onClose()}
      title={title}
      description={description}
      closeLabel={m.close}
      footer={
        <>
          <Button type="button" variant="outline" onClick={onClose}>
            {m.cancel}
          </Button>
          <Button
            type="submit"
            form="section-text-dialog"
            disabled={busy || (required && text.trim() === "")}
            data-testid="section-dialog-confirm"
          >
            {confirmLabel}
          </Button>
        </>
      }
    >
      <form
        id="section-text-dialog"
        onSubmit={(e) => {
          e.preventDefault();
          setBusy(true);
          void onSubmit(text.trim()).then((close) => {
            setBusy(false);
            if (close) onClose();
          });
        }}
      >
        {required && (
          <Field id="section-text" label={label} help={help} required>
            <Textarea value={text} maxLength={TEXT_MAX} onChange={(e) => setText(e.target.value)} autoFocus />
          </Field>
        )}
      </form>
    </Dialog>
  );
}

/** Pick an active Professional with a User (and an optional reason) to hand one or many sections to. */
export function DelegateDialog({
  title,
  onClose,
  onSubmit,
}: {
  title: string;
  onClose: () => void;
  onSubmit: (professionalId: string, reason: string) => Promise<boolean>;
}) {
  const { m } = useI18n(reviewMessages);
  const [who, setWho] = useState<ProfessionalOption | null>(null);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  return (
    <Dialog
      open
      onOpenChange={(o) => !o && onClose()}
      title={title}
      closeLabel={m.close}
      footer={
        <>
          <Button type="button" variant="outline" onClick={onClose}>
            {m.cancel}
          </Button>
          <Button
            type="submit"
            form="section-delegate-dialog"
            disabled={busy || who === null}
            data-testid="section-dialog-confirm"
          >
            {m.delegate}
          </Button>
        </>
      }
    >
      <form
        id="section-delegate-dialog"
        className="flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (!who) return;
          setBusy(true);
          void onSubmit(who.id, reason.trim()).then((close) => {
            setBusy(false);
            if (close) onClose();
          });
        }}
      >
        <Field id="section-delegate-to" label={m.delegateTo} help={m.delegateToHelp} required>
          <ProfessionalPicker
            value={who}
            onChange={setWho}
            placeholder={m.searchProfessional}
            searchPath="/api/professionals?status=Active&withLogin=true&pageSize=8"
          />
        </Field>
        <Field id="section-delegate-reason" label={m.delegateReason}>
          <Input value={reason} maxLength={500} onChange={(e) => setReason(e.target.value)} />
        </Field>
      </form>
    </Dialog>
  );
}
