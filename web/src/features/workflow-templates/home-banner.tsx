import { Link } from "react-router";

import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { usePreferences } from "@/shell/preferences-context";
import { useApi } from "@/useApi";

import type { TemplatesView } from "./api";
import { workflowTemplateMessages } from "./messages";

/** The User Preference that hides the banner for this User ("Decidir depois"). */
export const BANNER_PREFERENCE = "workflowTemplates.banner";

/**
 * First use on Início (docs/specs/workflow-templates.md §3.4): a Tenant Admin who may apply a template, in a Tenant that never applied
 * one, is asked how the firm bills. "Decidir depois" hides it for that User. It becomes the Setup Checklist's first step when that ships.
 */
export function WorkflowTemplateBanner() {
  const { can, status } = useAccess();
  const preferences = usePreferences();
  const { m } = useI18n(workflowTemplateMessages);
  const allowed = status === "ok" && can("profiles.manage") && can("configuration.manage");
  const wanted = allowed && preferences.loaded && preferences.values[BANNER_PREFERENCE] !== "later";
  const list = useApi<TemplatesView>(wanted ? "/api/workflow-templates" : null);
  if (!wanted || list.status !== "ok" || list.data.applied) return null;
  return (
    <div
      role="note"
      className="flex flex-wrap items-center gap-3 rounded-lg border bg-muted p-3 text-sm"
      data-testid="workflow-template-banner"
    >
      <Icon name="account_tree" />
      <span className="mr-auto">{m.bannerText}</span>
      <Button asChild>
        <Link to="/admin/workflow-template">{m.bannerChoose}</Link>
      </Button>
      <Button variant="outline" asChild>
        <Link to="/admin/workflow-template?interview=1">{m.interviewStart}</Link>
      </Button>
      <Button variant="outline" onClick={() => preferences.set(BANNER_PREFERENCE, "later")}>
        {m.bannerLater}
      </Button>
    </div>
  );
}
