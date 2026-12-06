import type { Permission } from "../auth/access";

/**
 * The navigation menu's model (DS "menu-global-legaldesk"): items grouped by business area. Pure, so `node --test` runs it.
 * Labels are message keys of `appMessages`; each item carries the `data-tour` anchor Guided Tours point at.
 */
export type NavItem = {
  to: string;
  label: string;
  icon: string;
  tour: string;
  /** Only Users whose Active Profile has this Permission (or any of these) see it (ADR-0036). */
  permission?: Permission | readonly Permission[];
  /** Also every User who is a Professional, whatever their Permissions (the page decides what they see). */
  professionals?: boolean;
  /** Only Users who are a Professional (a page about one's own time that has nothing for anyone else). */
  onlyProfessionals?: boolean;
  /**
   * The page needs every Permission of `permission`, not any one: a User who holds only some sees the item disabled, with this
   * message key as the reason (docs/ux/reference-patterns.md, "Disabled actions explain why").
   */
  allRequiredReason?: string;
};

export type NavGroup = { id: string; label: string; icon: string; items: NavItem[] };

export const HOME: NavItem = { to: "/", label: "home", icon: "home", tour: "nav-home" };

export const NAV_GROUPS: NavGroup[] = [
  {
    id: "legal",
    label: "legal",
    icon: "gavel",
    items: [
      { to: "/clients", label: "clients", icon: "groups", tour: "nav-clients" },
      { to: "/matters", label: "matters", icon: "folder_open", tour: "nav-matters" },
    ],
  },
  {
    id: "time",
    label: "time",
    icon: "schedule",
    items: [
      { to: "/time-entries", label: "timesheet", icon: "more_time", tour: "nav-time-entries" },
      {
        to: "/time-entries/vacations",
        label: "vacations",
        icon: "beach_access",
        tour: "nav-vacations",
        permission: ["time-entries.record", "time-entries.record-for-others"],
      },
      {
        to: "/time-entries/shared",
        label: "sharedEntries",
        icon: "link",
        tour: "nav-shared-entries",
        permission: ["time-entries.record", "time-entries.record-for-others"],
        onlyProfessionals: true,
      },
      {
        to: "/time-entries/review",
        label: "timeReview",
        icon: "fact_check",
        tour: "nav-time-review",
        permission: ["time-entries.approve", "time-entries.reject", "time-entries.approve-any"],
      },
      {
        to: "/time-entries/matter-review",
        label: "matterReview",
        icon: "rate_review",
        tour: "nav-matter-review",
        permission: [
          "time-entries.billing-review",
          "time-entries.edit-billable-time",
          "time-entries.edit-narrative",
          "time-entries.set-billable",
          "time-entries.billing-review-any",
          // Anyone who records time may be on a Matter's route (Example 12): the screen says what their Profile allows.
          "time-entries.record",
        ],
      },
      { to: "/professionals", label: "professionals", icon: "badge", tour: "nav-professionals" },
      {
        to: "/time-entries/cutoff-exceptions",
        label: "cutoffExceptions",
        icon: "lock_open",
        tour: "nav-cutoff-exceptions",
        permission: [
          "time-entries.unlock-periods",
          "time-entries.unlock-team-periods",
          "time-entries.unlock-own-periods",
          "time-entries.manage-reclassification",
        ],
      },
    ],
  },
  {
    id: "billing",
    label: "billing",
    icon: "request_quote",
    items: [
      {
        to: "/billing-arrangements",
        label: "arrangements",
        icon: "handshake",
        tour: "nav-arrangements",
        permission: ["billing-arrangements.view", "billing-arrangements.edit", "billing-arrangements.fee-types"],
      },
      {
        to: "/prebills",
        label: "prebills",
        icon: "receipt_long",
        tour: "nav-prebills",
        // A Section Reviewer reaches *Minhas revisões* with prebills.review-own (docs/specs/prebill-review.md §3.2 "Visibility";
        // owner decision 2026-12-04: without a review Permission a lawyer has nothing to review there).
        permission: [
          "prebills.view",
          "prebills.review-own",
          "prebills.review-edit",
          "prebills.delegate",
          "prebills.recall",
        ],
      },
      {
        to: "/prebill-batches",
        label: "prebillBatches",
        icon: "dynamic_feed",
        tour: "nav-prebill-batches",
        permission: ["prebill-batches.run", "prebill-batches.view-all"],
      },
      {
        to: "/draft-invoices",
        label: "draftInvoices",
        icon: "request_page",
        tour: "nav-draft-invoices",
        // View follows edit (docs/specs/invoices.md §3.13): a Draft Invoice Permission also opens the list.
        permission: ["invoices.view", "draft-invoices.issue", "draft-invoices.approve", "draft-invoices.cancel"],
      },
      {
        to: "/invoices",
        label: "invoices",
        icon: "receipt",
        tour: "nav-invoices",
        // Who sees every Invoice (docs/specs/invoices.md §3.13, DraftInvoiceService.MaySeeAll): view, or any issue or Draft Permission.
        permission: [
          "invoices.view",
          "invoices.issue",
          "draft-invoices.issue",
          "draft-invoices.approve",
          "draft-invoices.cancel",
        ],
      },
      {
        to: "/billing-issues",
        label: "billingIssues",
        icon: "assignment_late",
        tour: "nav-billing-issues",
        permission: "billing-issues.view",
      },
      {
        to: "/rates/tables",
        label: "rateTables",
        icon: "table_chart",
        tour: "nav-rate-tables",
        permission: ["rates.view", "rates.edit"],
      },
      {
        to: "/rates/rules",
        label: "rateRules",
        icon: "tune",
        tour: "nav-rate-rules",
        permission: ["rates.view", "rates.edit"],
      },
    ],
  },
  {
    id: "admin",
    label: "admin",
    icon: "settings",
    items: [
      {
        to: "/profiles",
        label: "profiles",
        icon: "manage_accounts",
        tour: "nav-profiles",
        permission: "profiles.manage",
      },
      {
        to: "/admin/workflow-template",
        label: "workflowTemplate",
        icon: "account_tree",
        tour: "nav-workflow-template",
        permission: ["profiles.manage", "configuration.manage"],
        allRequiredReason: "workflowTemplateNeedsBoth",
      },
      { to: "/settings", label: "settings", icon: "tune", tour: "nav-settings", permission: "configuration.manage" },
      {
        to: "/firm-holidays",
        label: "firmHolidays",
        icon: "event_busy",
        tour: "nav-firm-holidays",
        permission: "configuration.manage",
      },
      {
        to: "/invoice-series",
        label: "invoiceSeries",
        icon: "pin",
        tour: "nav-invoice-series",
        permission: "invoice-series.manage",
      },
      {
        to: "/billing-integrity",
        label: "billingIntegrity",
        icon: "fact_check",
        tour: "nav-billing-integrity",
        permission: "configuration.manage",
      },
      {
        to: "/indicators",
        label: "indicators",
        icon: "currency_exchange",
        tour: "nav-indicators",
        // Every signed-in User reads them (billing-methods-m3b.md §3.5); changing them needs indicators.manage, on the page.
      },
      {
        to: "/administration/exports",
        label: "exports",
        icon: "file_download",
        tour: "nav-exports",
        permission: "exports.view-all",
      },
      {
        to: "/reference-lists",
        label: "referenceLists",
        icon: "list_alt",
        tour: "nav-reference-lists",
        permission: "configuration.manage",
      },
      {
        to: "/professionals/categories",
        label: "categories",
        icon: "category",
        tour: "nav-categories",
        permission: "professionals.manage",
      },
      {
        to: "/work-groups",
        label: "workGroups",
        icon: "diversity_3",
        tour: "nav-work-groups",
        permission: "work-groups.manage",
      },
      {
        to: "/time-entries/activity-types",
        label: "activityTypes",
        icon: "work_history",
        tour: "nav-activity-types",
        permission: "activity-types.manage",
      },
      {
        to: "/time-entries/rejection-reasons",
        label: "rejectionReasons",
        icon: "playlist_remove",
        tour: "nav-rejection-reasons",
        permission: "configuration.manage",
      },
      {
        to: "/time-entries/narrative-shortcuts",
        label: "narrativeShortcuts",
        icon: "short_text",
        tour: "nav-narrative-shortcuts",
        permission: "configuration.manage",
      },
      {
        to: "/billing-arrangements/fee-types",
        label: "feeTypes",
        icon: "request_quote",
        tour: "nav-fee-types",
        permission: "billing-arrangements.fee-types",
      },
      {
        to: "/ebilling/code-sets",
        label: "ebillingCodeSets",
        icon: "qr_code_2",
        tour: "nav-ebilling-code-sets",
        permission: "ebilling.manage",
      },
      {
        to: "/data-issues",
        label: "dataIssues",
        icon: "report",
        tour: "nav-data-issues",
        permission: "data-issues.manage",
      },
      {
        to: "/migration-report",
        label: "migrationReport",
        icon: "fact_check",
        tour: "nav-migration-report",
        permission: "migration-report.manage",
      },
    ],
  },
];

/** Lower case, without accents or extra spaces: "Relatório" and "relatorio" match. */
export function normalize(text: string): string {
  return text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase()
    .replace(/\s+/g, " ")
    .trim();
}

/**
 * The groups and items this User sees (by their Active Profile's Permissions) for a search. An item matches when every word typed appears in its label or in
 * its group's label (translated, accent-insensitive); groups with no match disappear. An empty search keeps everything.
 */
export function filterNav(
  groups: NavGroup[],
  query: string,
  labelOf: (key: string) => string,
  can: (permission: Permission) => boolean,
  isProfessional = false,
): NavGroup[] {
  const words = normalize(query).split(" ").filter(Boolean);
  return groups
    .map((group) => {
      const visible = group.items.filter(
        (item) =>
          (!item.onlyProfessionals || isProfessional) &&
          (!item.permission ||
            (item.professionals && isProfessional) ||
            (Array.isArray(item.permission) ? item.permission : [item.permission]).some(can)),
      );
      const items = words.length
        ? visible.filter((item) => {
            const text = normalize(`${labelOf(item.label)} ${labelOf(group.label)}`);
            return words.every((w) => text.includes(w));
          })
        : visible;
      return { ...group, items };
    })
    .filter((group) => group.items.length > 0);
}

/** Why a visible menu item can't be opened (a message key), or null: it needs every Permission and the User lacks some. */
export function disabledReason(item: NavItem, can: (permission: Permission) => boolean): string | null {
  if (!item.allRequiredReason || !item.permission) return null;
  const all = Array.isArray(item.permission) ? item.permission : [item.permission];
  return all.every(can) ? null : item.allRequiredReason;
}

/** Whether a key press should open the menu search: Ctrl+K / Cmd+K anywhere, or "/" outside a text field. */
export function isSearchShortcut(e: {
  key: string;
  ctrlKey: boolean;
  metaKey: boolean;
  altKey: boolean;
  target: unknown;
}): boolean {
  if ((e.ctrlKey || e.metaKey) && !e.altKey && e.key.toLowerCase() === "k") return true;
  if (e.key !== "/" || e.ctrlKey || e.metaKey || e.altKey) return false;
  const t = e.target as { tagName?: string; isContentEditable?: boolean } | null;
  const tag = t?.tagName?.toLowerCase();
  return !(tag === "input" || tag === "textarea" || tag === "select" || t?.isContentEditable);
}

/**
 * The menu item for a page: the one whose path is the longest prefix of it, so "/time-entries/new" highlights
 * Timesheet and "/professionals/categories" highlights Categories (not Professionals as well).
 */
export function activeItem(pathname: string, items: NavItem[]): NavItem | undefined {
  return items
    .filter((i) => (i.to === "/" ? pathname === "/" : pathname === i.to || pathname.startsWith(`${i.to}/`)))
    .sort((a, b) => b.to.length - a.to.length)[0];
}

/** The shortcut that opens the menu search, as this platform writes it. */
export function searchShortcut(platform: string): { label: string; aria: string } {
  return /mac|iphone|ipad/i.test(platform)
    ? { label: "⌘K", aria: "Meta+K /" }
    : { label: "Ctrl+K", aria: "Control+K /" };
}
