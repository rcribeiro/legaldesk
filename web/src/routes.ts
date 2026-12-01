/**
 * Every page of the signed-in app, in one table: its route (as React Router matches it) and the module that renders it.
 * App.tsx builds its <Routes> from this table, each Feature Guide's tour.json lists the routes it owns, and
 * scripts/check-feature-guides.mjs reads it (with `node`, so keep this file free of imports) to tie help to code.
 */
export const PAGES = {
  "/": "features/home-dashboard/home-dashboard-page",
  "/clients": "features/clients/clients-page",
  "/clients/new": "features/clients/client-editor",
  "/clients/:id": "features/clients/client-editor",
  "/matters": "features/matters/matters-page",
  "/matters/new": "features/matters/matter-editor",
  "/matters/:id": "features/matters/matter-editor",
  "/time-entries": "features/time-entries/time-entries-page",
  "/time-entries/new": "features/time-entries/time-entries-page",
  "/time-entries/activity-types": "features/time-entries/activity-types-page",
  "/time-entries/cutoff-exceptions": "features/time-entries/cutoff-exceptions-page",
  "/time-entries/review": "features/time-entries/review-page",
  "/time-entries/matter-review": "features/time-entries/matter-review-page",
  "/time-entries/matter-review/:matterId": "features/time-entries/matter-review-page",
  "/time-entries/rejection-reasons": "features/time-entries/rejection-reasons-page",
  "/professionals": "features/professionals/professionals-page",
  "/professionals/new": "features/professionals/professional-editor",
  "/professionals/categories": "features/professionals/categories-page",
  "/professionals/:id": "features/professionals/professional-editor",
  "/billing-arrangements": "features/billing-arrangements/arrangements-page",
  "/billing-arrangements/new": "features/billing-arrangements/arrangement-editor",
  "/billing-arrangements/fee-types": "features/billing-arrangements/fee-types-page",
  "/billing-arrangements/:id": "features/billing-arrangements/arrangement-editor",
  "/ebilling/code-sets": "features/ebilling/code-sets-page",
  "/billing-issues": "features/billing-issues/billing-issues-page",
  "/data-issues": "features/data-issues/data-issues-page",
  "/persons/merge": "features/person-merge/person-merge-page",
  "/migration-report": "features/migration-report/migration-report-page",
  "/profiles": "features/profiles/profiles-page",
  "/profiles/new": "features/profiles/profile-editor",
  "/profiles/:id": "features/profiles/profile-editor",
  "/settings": "features/tenant-settings/settings-page",
  "/firm-holidays": "features/firm-holidays/firm-holidays-page",
  "/reference-lists": "features/reference-lists/reference-lists-page",
  "/preferences/notifications": "features/notifications/notification-preferences-page",
  "/exports": "features/exports/my-exports-page",
  "/administration/exports": "features/exports/my-exports-page",
  "/work-groups": "features/work-groups/work-groups-page",
  "/work-groups/new": "features/work-groups/work-group-editor",
  "/work-groups/:id": "features/work-groups/work-group-editor",
} as const;

export type PagePath = keyof typeof PAGES;
