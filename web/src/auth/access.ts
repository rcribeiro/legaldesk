import { createContext, useContext } from "react";

/**
 * What the signed-in User may do in the Tenant (ADR-0036): their Profiles, the Active Profile and its Permissions, from
 * `GET /api/me/access`. The server checks every Permission; screens use `can` only to show or hide what the User may do.
 * Permission keys mirror `Permissions` in src/Platform/Identity.Contracts/Permissions.cs.
 */
export const PERMISSIONS = [
  "profiles.manage",
  "configuration.manage",
  "data-issues.manage",
  "migration-report.manage",
  "persons.merge",
  "exports.view-all",
  "clients.edit",
  "matters.edit",
  "clients.export-tax-ids",
  "persons.view-tax-ids",
  "clients.export-contacts",
  "professionals.manage",
  "activity-types.manage",
  "work-groups.manage",
  "billing-arrangements.view",
  "billing-arrangements.edit",
  "billing-arrangements.fee-types",
  "ebilling.manage",
  "billing-issues.view",
  "billing-issues.dismiss",
  "rates.view",
  "rates.edit",
  "billing.view-amounts",
  "prebills.view",
  "prebills.cancel",
  "prebills.review-edit",
  "prebills.review-own",
  "prebills.delegate",
  "prebills.recall",
  "prebills.lower-total",
  "prebills.raise-total",
  "prebill-batches.run",
  "prebill-batches.view-all",
  "indicators.manage",
  "prebills.forward",
  "invoices.view",
  "draft-invoices.issue",
  "draft-invoices.approve",
  "draft-invoices.cancel",
  "invoices.issue",
  "invoices.issue-unapproved",
  "invoices.reissue",
  "invoices.cancel",
  "invoice-series.manage",
  "time-entries.record",
  "time-entries.view-all",
  "time-entries.record-for-others",
  "time-entries.change-billed-as",
  "time-entries.unlock-periods",
  "time-entries.manage-reclassification",
  "time-entries.approve",
  "time-entries.reject",
  "time-entries.approve-any",
  "time-entries.edit-team",
  "time-entries.unlock-team-periods",
  "time-entries.unlock-own-periods",
  "time-entries.view-billing",
  "time-entries.view-own-billable-time",
  "time-entries.set-billable",
  "time-entries.billing-review",
  "time-entries.billing-review-any",
  "time-entries.edit-billable-time",
  "time-entries.edit-narrative",
  "time-entries.transfer",
  "time-entries.edit-day",
  "time-entries.record-on-review",
  "time-entries.edit-productive-time",
  "time-entries.change-activity-type",
  "time-entries.closed-matter",
  "time-entries.closed-period",
  "time-entries.over-daily-cap",
] as const;

export type Permission = (typeof PERMISSIONS)[number];

export type ProfileRef = { id: string; name: string; builtInKey: string | null };

export type Access = {
  login: string;
  activeProfile: ProfileRef | null;
  profiles: ProfileRef[];
  permissions: string[];
  /** The User holds no Profile: they act with the Tenant's default one. */
  defaultOnly: boolean;
};

export type AccessState = {
  status: "loading" | "ok" | "error";
  access: Access | null;
  can: (permission: Permission) => boolean;
  /** Switches the Active Profile; resolves to false when the server refused. */
  switchProfile: (profileId: string) => Promise<boolean>;
  reload: () => void;
};

export const AccessContext = createContext<AccessState>({
  status: "loading",
  access: null,
  can: () => false,
  switchProfile: async () => false,
  reload: () => {},
});

export function useAccess(): AccessState {
  return useContext(AccessContext);
}
