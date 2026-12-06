import type { Permission } from "../auth/access";
import type { PagePath } from "../routes";

const ARRANGEMENTS: readonly Permission[] = [
  "billing-arrangements.view",
  "billing-arrangements.edit",
  "billing-arrangements.fee-types",
];
const RATES: readonly Permission[] = ["rates.view", "rates.edit"];

/**
 * Pages a User opens only with one of these Permissions in the Active Profile: exactly the ones whose content the server
 * refuses without them (the endpoint each page reads first), so the shell shows "Sem acesso" with what is missing instead
 * of the page failing with a 403 (and its Guided Tour pointing at nothing). Pages that show something to everyone (a
 * read-only list, a record a Professional may reach through a review) are not here: they decide what to show themselves.
 * Pure, so `node --test` runs it.
 */
export const PAGE_PERMISSIONS: Partial<Record<PagePath, readonly Permission[]>> = {
  "/settings": ["configuration.manage"],
  "/billing-integrity": ["configuration.manage"],
  "/time-entries/narrative-shortcuts": ["configuration.manage"],
  "/profiles": ["profiles.manage"],
  "/profiles/new": ["profiles.manage"],
  "/profiles/:id": ["profiles.manage"],
  "/admin/workflow-template": ["profiles.manage", "configuration.manage"],
  "/persons/merge": ["persons.merge"],
  "/migration-report": ["migration-report.manage"],
  "/data-issues": ["data-issues.manage"],
  "/administration/exports": ["exports.view-all"],
  "/billing-arrangements": ARRANGEMENTS,
  "/billing-arrangements/new": ["billing-arrangements.edit"],
  "/billing-arrangements/:id": ARRANGEMENTS,
  "/billing-arrangements/fee-types": ARRANGEMENTS,
  "/billing-issues": ["billing-issues.view"],
  "/prebill-batches": ["prebill-batches.run", "prebill-batches.view-all"],
  "/rates/tables": RATES,
  "/rates/tables/:id": RATES,
  "/rates/rules": RATES,
};

/**
 * Pages that need every one of these Permissions, not any one: applying a Workflow Template changes Profiles and Settings, so it needs
 * both `profiles.manage` and `configuration.manage` (docs/specs/workflow-templates.md §3.8). The page also appears in PAGE_PERMISSIONS,
 * so the menu shows it (disabled, with the reason) to a User who holds one of them.
 */
export const PAGE_ALL_PERMISSIONS: Partial<Record<PagePath, readonly Permission[]>> = {
  "/admin/workflow-template": ["profiles.manage", "configuration.manage"],
};

/**
 * The Permissions the page needs that the User lacks, or null when they may open it: for a page of PAGE_PERMISSIONS all of them
 * (any one is enough); for a page of PAGE_ALL_PERMISSIONS the ones the User doesn't hold.
 */
export function missingPermissions(
  path: PagePath,
  can: (permission: Permission) => boolean,
): readonly Permission[] | null {
  const all = PAGE_ALL_PERMISSIONS[path];
  if (all) {
    const lacking = all.filter((p) => !can(p));
    return lacking.length ? lacking : null;
  }
  const needed = PAGE_PERMISSIONS[path];
  return needed && !needed.some(can) ? needed : null;
}
