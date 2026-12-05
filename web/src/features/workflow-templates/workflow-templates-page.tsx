import { useState } from "react";
import { Link, useSearchParams } from "react-router";

import { Badge } from "@/components/ui/badge";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { Notice } from "@/components/ui/notice";
import { Table, Td, Th } from "@/components/ui/table";
import type { Profile } from "@/features/profiles/api";
import { useAssistance } from "@/help/assistance-context";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type {
  Application,
  ApplicationPage,
  ApplyResult,
  InterviewAnswers,
  InterviewView,
  TemplateSummary,
  TemplatesView,
} from "./api";
import { InterviewDialog } from "./interview-dialog";
import { workflowTemplateMessages } from "./messages";
import { useLabels } from "./labels";
import { PreviewDialog } from "./preview-dialog";

/** The Permissions that say who does each step on a card's "Quem faz o quê" (docs/specs/workflow-templates.md §3.4). */
const STEPS: { label: "stepGenerate" | "stepReview" | "stepIssue"; anyOf: string[] }[] = [
  { label: "stepGenerate", anyOf: ["prebill-batches.run"] },
  { label: "stepReview", anyOf: ["prebills.review-own", "prebills.review-edit"] },
  { label: "stepIssue", anyOf: ["draft-invoices.issue", "invoices.issue"] },
];

/**
 * Administração › Modelo de operação (ADR-0059; docs/specs/workflow-templates.md §3.4): the template the firm applied, the released
 * templates with who does what in each, the preview before applying, and the history of applications. For Users whose Active Profile
 * grants both `profiles.manage` and `configuration.manage` (the page gate and the menu say why otherwise).
 */
export function WorkflowTemplatesPage() {
  const { m, format, text, dateTime } = useI18n(workflowTemplateMessages);
  const [refresh, setRefresh] = useState(0);
  const list = useApi<TemplatesView>(`/api/workflow-templates?r=${refresh}`);
  const profiles = useApi<Profile[]>(`/api/access/profiles?r=${refresh}`);
  const [previewing, setPreviewing] = useState<TemplateSummary | null>(null);
  // The interview (§3.10): opened from here or from the Início banner (?interview=1); its answers survive closing the dialog.
  const [params, setParams] = useSearchParams();
  const [interviewing, setInterviewing] = useState(params.get("interview") === "1");
  const [answers, setAnswers] = useState<Record<string, string>>({});
  const [step, setStep] = useState(0);
  const [fromInterview, setFromInterview] = useState<InterviewAnswers | undefined>(undefined);
  const interview = useApi<InterviewView>(interviewing ? "/api/workflow-templates/interview" : null);
  const assistance = useAssistance();
  const closeInterview = () => {
    setInterviewing(false);
    if (params.has("interview")) setParams({}, { replace: true });
  };
  const [banner, setBanner] = useState<string | null>(null);

  const names = new Map(
    profiles.status === "ok"
      ? profiles.data.filter((p) => p.builtInKey).map((p) => [p.builtInKey as string, p.name] as const)
      : [],
  );
  const profileName = (key: string) =>
    names.get(key) ?? format(m.detailsDeleted, { key: m[`builtInName.${key}` as keyof typeof m] ?? key });

  const onApplied = (result: ApplyResult) => {
    setPreviewing(null);
    setFromInterview(undefined);
    setAnswers({});
    setStep(0);
    setBanner(
      format(m.appliedBanner, {
        n: String(result.permissionsChanged),
        p: String(result.profilesChanged),
        s: String(result.settingsChanged),
        k: String(result.kept),
      }),
    );
    setRefresh((r) => r + 1);
  };

  const applied = list.status === "ok" ? list.data.applied : null;
  const appliedTemplate =
    applied && list.status === "ok" ? list.data.templates.find((t) => t.key === applied.templateKey) : null;

  return (
    <section className="flex flex-col gap-4" aria-labelledby="workflow-template-heading">
      <h1 id="workflow-template-heading" className="text-xl font-semibold">
        {m.title}
      </h1>
      <p className="text-sm text-muted-foreground">{m.intro}</p>
      {banner && <Banner error={false}>{banner}</Banner>}
      {(list.status === "error" || profiles.status === "error") && <Banner error>{m.loadError}</Banner>}

      <div data-tour="workflow-template-state" data-testid="workflow-template-state">
        {list.status === "loading" && <div className="h-6 w-2/3 animate-pulse rounded bg-muted" />}
        {list.status === "ok" &&
          (applied ? (
            <p className="text-sm">
              {format(m.headerApplied, {
                name: appliedTemplate ? text(appliedTemplate.name) : applied.templateKey,
                version: String(applied.templateVersion),
                date: dateTime(applied.appliedAt),
                by: applied.appliedBy,
              })}
              {" · "}
              {applied.adjustments === 1
                ? m.headerAdjustmentsOne
                : format(m.headerAdjustmentsMany, { count: String(applied.adjustments) })}
            </p>
          ) : (
            <p className="text-sm">{m.headerNone}</p>
          ))}
      </div>

      {applied?.newerVersion && appliedTemplate && (
        <Notice icon="new_releases" data-testid="workflow-template-newer">
          {m.newerVersion}{" "}
          <Button variant="outline" size="sm" onClick={() => setPreviewing(appliedTemplate)}>
            {m.seeWhatChanges}
          </Button>
        </Notice>
      )}

      <div className="flex flex-wrap items-center gap-3 rounded-lg border p-3 text-sm">
        <span className="mr-auto">{m.interviewIntro}</span>
        <Button variant="outline" onClick={() => setInterviewing(true)} data-tour="workflow-template-interview">
          <Icon name="quiz" /> {m.interviewStart}
        </Button>
      </div>

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2" data-tour="workflow-template-cards">
        {/* Cards name the Tenant's built-in Profiles: wait for them, so a Profile never reads as deleted while loading. */}
        {(list.status === "loading" || profiles.status === "loading") &&
          [0, 1].map((i) => <div key={i} className="h-56 animate-pulse rounded-lg border bg-muted" />)}
        {list.status === "ok" &&
          profiles.status === "ok" &&
          list.data.templates.map((template, index) => (
            <TemplateCard
              key={template.key}
              template={template}
              first={index === 0}
              isApplied={applied?.templateKey === template.key}
              profileName={profileName}
              onChoose={() => {
                setBanner(null);
                setFromInterview(undefined);
                setPreviewing(template);
              }}
            />
          ))}
      </div>

      <History key={refresh} templates={list.status === "ok" ? list.data.templates : []} />

      {interviewing && interview.status === "ok" && list.status === "ok" && (
        <InterviewDialog
          interview={interview.data}
          templates={list.data.templates}
          answers={answers}
          onAnswers={setAnswers}
          step={step}
          onStep={setStep}
          onClose={closeInterview}
          onWhy={() => {
            closeInterview();
            assistance.setHelpOpen(true);
          }}
          onPreview={(template, request) => {
            closeInterview();
            setBanner(null);
            setFromInterview(request);
            setPreviewing(template);
          }}
          profileName={profileName}
        />
      )}
      {interviewing && interview.status === "error" && <Banner error>{m.loadError}</Banner>}

      {previewing && (
        <PreviewDialog
          template={previewing}
          interview={fromInterview}
          onClose={() => setPreviewing(null)}
          onApplied={onApplied}
          profileName={profileName}
        />
      )}
    </section>
  );
}

function TemplateCard({
  template,
  first,
  isApplied,
  profileName,
  onChoose,
}: {
  template: TemplateSummary;
  first: boolean;
  isApplied: boolean;
  profileName: (key: string) => string;
  onChoose: () => void;
}) {
  const { m, text } = useI18n(workflowTemplateMessages);
  const { permissionLabel, settingLabel, settingValue } = useLabels();
  const [open, setOpen] = useState(false);
  const holders = (anyOf: string[]) =>
    Object.entries(template.grants)
      .filter(([, granted]) => anyOf.some((p) => granted.includes(p)))
      .map(([key]) => profileName(key));

  return (
    <article
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      aria-labelledby={`template-${template.key}`}
      data-testid={`template-card-${template.key}`}
    >
      <div className="flex items-center gap-2">
        <h2 id={`template-${template.key}`} className="mr-auto text-base font-semibold">
          {text(template.name)}
        </h2>
        {isApplied && <Badge>{m.appliedBadge}</Badge>}
      </div>
      <p className="text-sm text-muted-foreground">{text(template.summary)}</p>
      <div>
        <h3 className="text-sm font-semibold">{m.whoDoesWhat}</h3>
        <dl className="mt-1 grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm">
          {STEPS.map((step) => {
            const who = holders(step.anyOf);
            return (
              <div key={step.label} className="contents">
                <dt className="text-muted-foreground">{m[step.label]}</dt>
                <dd>{who.length ? who.join(", ") : m.nobody}</dd>
              </div>
            );
          })}
        </dl>
      </div>
      {open && (
        <div className="flex flex-col gap-2" id={`template-details-${template.key}`}>
          <Table>
            <thead>
              <tr>
                <Th>{m.detailsProfile}</Th>
                <Th>{m.detailsPermissions}</Th>
              </tr>
            </thead>
            <tbody>
              {Object.entries(template.grants).map(([key, granted]) => (
                <tr key={key}>
                  <Td className="align-top text-sm whitespace-nowrap">{profileName(key)}</Td>
                  <Td className="text-sm">
                    {granted.length ? granted.map(permissionLabel).join(" · ") : m.detailsNoPermissions}
                  </Td>
                </tr>
              ))}
            </tbody>
          </Table>
          {Object.keys(template.settings).length > 0 && (
            <div className="text-sm">
              <h3 className="font-semibold">{m.detailsSettings}</h3>
              <ul className="list-disc pl-6">
                {Object.entries(template.settings).map(([key, value]) => (
                  <li key={key}>
                    {settingLabel(key)}: {settingValue(value)}
                  </li>
                ))}
              </ul>
            </div>
          )}
        </div>
      )}
      <div className="mt-auto flex flex-wrap gap-2">
        <Button
          variant="outline"
          aria-expanded={open}
          aria-controls={`template-details-${template.key}`}
          onClick={() => setOpen((o) => !o)}
          data-tour={first ? "workflow-template-details" : undefined}
        >
          <Icon name={open ? "expand_less" : "expand_more"} /> {open ? m.hideDetails : m.showDetails}
        </Button>
        <Button onClick={onChoose} data-tour={first ? "workflow-template-choose" : undefined}>
          {isApplied ? m.applyAgain : m.choose}
        </Button>
      </div>
    </article>
  );
}

/** The applications, newest first, 25 at a time (keyset, ADR-0048); each expands to the items applied and kept. */
function History({ templates }: { templates: TemplateSummary[] }) {
  const { m, format, text, dateTime } = useI18n(workflowTemplateMessages);
  const [pages, setPages] = useState<string[]>([""]);
  return (
    <section
      className="flex flex-col gap-2"
      aria-labelledby="workflow-template-history"
      data-tour="workflow-template-history"
    >
      <h2 id="workflow-template-history" className="text-base font-semibold">
        {m.historyTitle}
      </h2>
      {pages.map((after, index) => (
        <HistoryPage
          key={after}
          after={after}
          last={index === pages.length - 1}
          onMore={(next) => setPages((p) => [...p, next])}
          nameOf={(key) => {
            const t = templates.find((x) => x.key === key);
            return t ? text(t.name) : (m[`templateName.${key}` as keyof typeof m] ?? key);
          }}
          format={format}
          dateTime={dateTime}
        />
      ))}
    </section>
  );
}

function HistoryPage({
  after,
  last,
  onMore,
  nameOf,
  format,
  dateTime,
}: {
  after: string;
  last: boolean;
  onMore: (next: string) => void;
  nameOf: (key: string) => string;
  format: (text: string, values: Record<string, string>) => string;
  dateTime: (iso: string) => string;
}) {
  const { m } = useI18n(workflowTemplateMessages);
  const page = useApi<ApplicationPage>(
    `/api/workflow-templates/applications${after ? `?after=${encodeURIComponent(after)}` : ""}`,
  );
  if (page.status === "loading") return <div className="h-10 animate-pulse rounded bg-muted" />;
  if (page.status === "error") return <Banner error>{m.loadError}</Banner>;
  if (page.data.items.length === 0 && !after)
    return (
      <p className="text-sm text-muted-foreground" data-testid="workflow-template-history-empty">
        {m.historyEmpty}
      </p>
    );
  return (
    <>
      <ul className="flex flex-col divide-y rounded-lg border">
        {page.data.items.map((application) => (
          <HistoryRow
            key={application.id}
            application={application}
            name={nameOf(application.templateKey)}
            format={format}
            dateTime={dateTime}
          />
        ))}
      </ul>
      {last && page.data.next && (
        <Button variant="outline" className="self-start" onClick={() => onMore(page.data.next!)}>
          {m.historyMore}
        </Button>
      )}
    </>
  );
}

function HistoryRow({
  application,
  name,
  format,
  dateTime,
}: {
  application: Application;
  name: string;
  format: (text: string, values: Record<string, string>) => string;
  dateTime: (iso: string) => string;
}) {
  const { m, text } = useI18n(workflowTemplateMessages);
  const { itemText } = useLabels();
  const [open, setOpen] = useState(false);
  // The questions, to show the answers in words; read only when an interview application is opened.
  const interview = useApi<InterviewView>(
    open && application.interviewAnswers ? "/api/workflow-templates/interview" : null,
  );
  const list = (items: Application["applied"]) =>
    items.length ? (
      <ul className="list-disc pl-6">
        {items.map((item, i) => (
          <li key={i}>
            {itemText(item)}{" "}
            <Link className="text-xs underline" to={item.setting ? "/settings" : "/profiles?tab=history"}>
              {item.setting ? m.historySettingLink : m.historyProfileLink}
            </Link>
          </li>
        ))}
      </ul>
    ) : (
      <p className="text-muted-foreground">{m.historyNoItems}</p>
    );
  return (
    <li className="flex flex-col gap-1 px-3 py-2 text-sm" data-testid="workflow-template-application">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <span className="font-medium">
          {format(m.historyRow, { name, version: String(application.templateVersion) })}
        </span>
        <span className="text-muted-foreground">
          {format(m.historyWhen, { date: dateTime(application.appliedAt), by: application.appliedBy })}
        </span>
        <span className="text-muted-foreground">
          {format(m.historyCounts, { n: String(application.applied.length), k: String(application.kept.length) })}
        </span>
        <Button variant="ghost" size="sm" aria-expanded={open} onClick={() => setOpen((o) => !o)}>
          {open ? m.historyHideItems : m.historyShowItems}
        </Button>
      </div>
      {open && application.interviewAnswers && interview.status === "ok" && (
        <p className="text-muted-foreground" data-testid="workflow-template-answers">
          {m.historyAnswers}:{" "}
          {Object.entries(application.interviewAnswers)
            .map(([question, answer]) => {
              const q =
                interview.status === "ok" ? interview.data.questions.find((x) => x.key === question) : undefined;
              const a = q?.answers.find((x) => x.key === answer);
              return q && a ? `${text(q.text)} ${text(a.text)}` : null;
            })
            .filter((line) => line !== null)
            .join(" · ")}
        </p>
      )}
      {open && (
        <div className="grid gap-2 md:grid-cols-2">
          <div>
            <h3 className="font-semibold">{m.historyApplied}</h3>
            {list(application.applied)}
          </div>
          <div>
            <h3 className="font-semibold">{m.historyKept}</h3>
            {list(application.kept)}
          </div>
        </div>
      )}
    </li>
  );
}
