import { useEffect, useRef, useState } from "react";

import { useApiClient } from "@/api/http";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { DisabledReason } from "@/components/ui/disabled-reason";
import { useI18n } from "@/i18n/i18n";

import type { InterviewAnswers, InterviewPlan, InterviewView, TemplateSummary } from "./api";
import { useLabels } from "./labels";
import { workflowTemplateMessages } from "./messages";

/**
 * The interview (Assistente de escolha, docs/specs/workflow-templates.md §3.10): five questions, one per step, then the suggestion — a
 * template and its adjustments — and **Ver prévia**, which opens the normal preview with the answers. The answers live in the page,
 * so closing the dialog (to read the guide) and opening it again resumes where the User was.
 */
export function InterviewDialog({
  interview,
  templates,
  answers,
  onAnswers,
  step,
  onStep,
  onClose,
  onWhy,
  onPreview,
  profileName,
}: {
  interview: InterviewView;
  templates: TemplateSummary[];
  answers: Record<string, string>;
  onAnswers: (answers: Record<string, string>) => void;
  step: number;
  onStep: (step: number) => void;
  onClose: () => void;
  onWhy: () => void;
  onPreview: (template: TemplateSummary, interview: InterviewAnswers) => void;
  profileName: (key: string) => string;
}) {
  const api = useApiClient();
  const { m, format, text } = useI18n(workflowTemplateMessages);
  const { permissionLabel } = useLabels();
  const total = interview.questions.length;
  const question = step < total ? interview.questions[step] : undefined;
  // The plan (or failure) of the answers it was asked for: once an answer changes, the old one is neither shown nor previewed.
  const asked = JSON.stringify(answers);
  const [result, setResult] = useState<{ asked: string; plan?: InterviewPlan; failed?: string } | null>(null);
  const plan = result?.asked === asked ? (result.plan ?? null) : null;
  const failed = result?.asked === asked ? (result.failed ?? null) : null;
  const first = useRef<HTMLInputElement>(null);

  // The first answer of each step takes the focus (§3.10: keyboard first).
  useEffect(() => {
    first.current?.focus();
  }, [step]);

  // The summary asks the server for the plan: the mapping is a reviewed file, never computed in the browser.
  useEffect(() => {
    if (question) return;
    const controller = new AbortController();
    const request = JSON.stringify(answers);
    void api
      .post<InterviewPlan>(
        "/api/workflow-templates/interview/plan",
        { version: interview.version, answers },
        undefined,
        controller.signal,
      )
      .then((answer) => {
        if (controller.signal.aborted) return;
        setResult(
          answer.ok
            ? { asked: request, plan: answer.data }
            : { asked: request, failed: answer.problems[0]?.message ?? answer.message },
        );
      });
    return () => controller.abort();
  }, [api, question, interview.version, answers]);

  const template = plan ? templates.find((t) => t.key === plan.templateKey) : undefined;
  const questionText = (key: string) => interview.questions.find((q) => q.key === key);
  const adjustments = plan
    ? [...new Set(plan.adjustments.map((a) => a.question))].map((key) => ({
        question: questionText(key),
        items: plan.adjustments.filter((a) => a.question === key),
      }))
    : [];

  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={m.interviewTitle}
      description={
        question ? format(m.interviewProgress, { n: String(step + 1), m: String(total) }) : m.interviewSummary
      }
      closeLabel={m.close}
      className="max-w-xl"
      footer={
        <>
          {question && (
            <Button variant="ghost" className="mr-auto" onClick={onWhy}>
              {m.interviewWhy}
            </Button>
          )}
          <Button variant="outline" onClick={() => (step === 0 ? onClose() : onStep(step - 1))}>
            {step === 0 ? m.cancel : m.interviewBack}
          </Button>
          {question ? (
            <DisabledReason reason={answers[question.key] ? undefined : m.interviewNeedAnswer}>
              <Button onClick={() => onStep(step + 1)}>{m.interviewNext}</Button>
            </DisabledReason>
          ) : (
            <Button
              disabled={!plan || !template}
              onClick={() => template && onPreview(template, { version: interview.version, answers })}
            >
              {m.interviewSeePreview}
            </Button>
          )}
        </>
      }
    >
      {question ? (
        <fieldset className="flex flex-col gap-2" data-testid="interview-question">
          <legend className="mb-2 text-base font-semibold">{text(question.text)}</legend>
          {question.answers.map((answer, i) => (
            <label
              key={answer.key}
              className="flex items-start gap-2 rounded-md border p-2 text-sm has-[:checked]:border-primary"
            >
              <input
                ref={i === 0 ? first : undefined}
                type="radio"
                name={`interview-${question.key}`}
                value={answer.key}
                checked={answers[question.key] === answer.key}
                onChange={() => onAnswers({ ...answers, [question.key]: answer.key })}
                className="mt-1"
              />
              <span className="flex flex-col">
                <span className="font-medium">{text(answer.text)}</span>
                <span className="text-muted-foreground">{text(answer.explanation)}</span>
              </span>
            </label>
          ))}
          {question.pendingNote && <p className="text-xs text-muted-foreground">{text(question.pendingNote)}</p>}
        </fieldset>
      ) : (
        <div className="flex flex-col gap-3 text-sm" data-testid="interview-summary">
          {failed && <Banner error>{format(m.applyFailed, { message: failed })}</Banner>}
          {!plan && !failed && <p role="status">{m.previewLoading}</p>}
          {plan && template && (
            <>
              <p className="font-medium">
                {plan.adjustments.length === 0
                  ? format(m.interviewSuggestNone, { name: text(template.name) })
                  : format(m.interviewSuggest, {
                      name: text(template.name),
                      n: String(adjustments.length),
                      p: String(plan.permissions),
                    })}
              </p>
              {adjustments.map(({ question: q, items }) => (
                <div key={q?.key}>
                  <p className="font-semibold">
                    {q ? text(q.text) : ""}{" "}
                    <span className="font-normal text-muted-foreground">
                      {q ? text(q.answers.find((a) => a.key === items[0]!.answer)!.text) : ""}
                    </span>
                  </p>
                  <ul className="list-disc pl-6">
                    {items.flatMap((a) => [
                      ...a.add.map((k) => (
                        <li key={`${a.profile}+${k}`}>
                          {profileName(a.profile)}: + {permissionLabel(k)}
                        </li>
                      )),
                      ...a.remove.map((k) => (
                        <li key={`${a.profile}-${k}`}>
                          {profileName(a.profile)}: − {permissionLabel(k)}
                        </li>
                      )),
                    ])}
                  </ul>
                </div>
              ))}
              <p className="text-muted-foreground">{m.interviewPreviewHint}</p>
            </>
          )}
        </div>
      )}
    </Dialog>
  );
}
