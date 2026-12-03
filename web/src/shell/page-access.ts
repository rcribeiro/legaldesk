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
  "/time-entries/narrative-shortcuts": ["configuration.manage"],
  "/profiles": ["profiles.manage"],
  "/profiles/new": ["profiles.manage"],
  "/profiles/:id": ["profiles.manage"],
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

/** The Permissions the page needs that the User lacks (all of them, any one is enough), or null when they may open it. */
export function missingPermissions(
  path: PagePath,
  can: (permission: Permission) => boolean,
): readonly Permission[] | null {
  const needed = PAGE_PERMISSIONS[path];
  return needed && !needed.some(can) ? needed : null;
}
