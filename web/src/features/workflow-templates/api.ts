import type { LocalizedText } from "@/i18n/locale";

/**
 * Shapes of the Workflow Templates API (src/Platform/Configuration/WorkflowTemplates/WorkflowTemplateEndpoints.cs). Only this
 * Feature imports this file (ESLint `no-restricted-imports`, docs/specs/workflow-templates.md §4): no other screen may branch on
 * the template a Tenant applied; behaviour comes from Permissions and Tenant Settings.
 */
export type TemplateSummary = {
  key: string;
  version: number;
  name: LocalizedText;
  summary: LocalizedText;
  scope: string[];
  /** Built-in Profile key → the Permissions it holds under this template (keys not shipped yet are left out). */
  grants: Record<string, string[]>;
  settings: Record<string, unknown>;
  pending: Record<string, string>;
};

export type AppliedState = {
  templateKey: string;
  templateVersion: number;
  appliedAt: string;
  appliedBy: string;
  newerVersion: boolean;
  /** Firm adjustments (ajustes do escritório) since the application. */
  adjustments: number;
};

export type TemplatesView = { templates: TemplateSummary[]; applied: AppliedState | null };

export type PreviewItemKind = "Grant" | "Revoke" | "Setting";

export type CustomChange = {
  reason: "Changed" | "Preload" | "Interview";
  changedAt: string | null;
  changedBy: string | null;
};

export type PreviewItem = {
  id: string;
  kind: PreviewItemKind;
  profile: { id: string; builtInKey: string; name: string } | null;
  permission: string | null;
  setting: string | null;
  current: unknown;
  target: unknown;
  custom: CustomChange | null;
  selected: boolean;
  /** Why this User can't apply it (`administrator-only`), or null. */
  disabled: string | null;
  /** Items that must be applied with this one (view follows edit). */
  requires: string[];
};

export type PreviewNotice = { code: "built-in-deleted" | "nobody-can"; builtInKey: string | null; step: string | null };

export type Preview = {
  templateKey: string;
  templateVersion: number;
  items: PreviewItem[];
  notices: PreviewNotice[];
  versions: { accessGeneration: number; profileVersions: Record<string, number>; configurationVersion: number };
};

export type ApplyResult = {
  applicationId: string;
  permissionsChanged: number;
  profilesChanged: number;
  settingsChanged: number;
  kept: number;
  configurationVersion: number;
};

export type AppliedItem = {
  profile: string | null;
  permission: string | null;
  setting: string | null;
  from: unknown;
  to: unknown;
};

export type Application = {
  id: string;
  templateKey: string;
  templateVersion: number;
  appliedBy: string;
  appliedAt: string;
  configurationVersion: number;
  applied: AppliedItem[];
  kept: AppliedItem[];
  interviewVersion: number | null;
  interviewAnswers: Record<string, string> | null;
};

/** A keyset page (ADR-0048), newest first; the count only on the first page. */
export type ApplicationPage = { items: Application[]; total: number | null; next: string | null; pageSize: number };

/** The interview (docs/specs/workflow-templates.md §3.10): five questions, their answers and, while keys are pending, a note. */
export type InterviewView = {
  version: number;
  questions: {
    key: string;
    text: LocalizedText;
    pendingNote: LocalizedText | null;
    answers: { key: string; text: LocalizedText; explanation: LocalizedText }[];
  }[];
};

export type InterviewAdjustment = {
  question: string;
  answer: string;
  profile: string;
  add: string[];
  remove: string[];
};

export type InterviewPlan = { templateKey: string; permissions: number; adjustments: InterviewAdjustment[] };

/** What the preview and apply carry when the template came from the interview: the answers, never adjustments. */
export type InterviewAnswers = { version: number; answers: Record<string, string> };
