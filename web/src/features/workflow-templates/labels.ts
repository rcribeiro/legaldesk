import { useMemo } from "react";

import { profileMessages } from "@/features/profiles/messages";
import { useI18n } from "@/i18n/i18n";

import type { AppliedItem } from "./api";
import { workflowTemplateMessages } from "./messages";

/** Permission and Setting names in the User's language: the Profiles screen's Permission labels, never keys. */
export function useLabels() {
  const { m } = useI18n(workflowTemplateMessages);
  const { m: pm } = useI18n(profileMessages);
  return useMemo(() => {
    const permissionLabel = (key: string) => pm[`permission.${key}` as keyof typeof pm] ?? key;
    const settingLabel = (key: string) => m[`setting.${key}` as keyof typeof m] ?? key;
    const settingValue = (value: unknown) =>
      value === true ? m.yes : value === false ? m.no : value === null || value === undefined ? "—" : String(value);
    const itemText = (item: AppliedItem) =>
      item.setting
        ? `${settingLabel(item.setting)}: ${settingValue(item.from)} → ${settingValue(item.to)}`
        : `${item.profile ? `${m[`builtInName.${item.profile}` as keyof typeof m] ?? item.profile}: ` : ""}${item.to === true ? "+" : "−"} ${permissionLabel(item.permission ?? "")}`;
    return { permissionLabel, settingLabel, settingValue, itemText };
  }, [m, pm]);
}
