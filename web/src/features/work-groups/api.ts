/** Work Groups as the API returns them (docs/specs/work-groups.md, "Screens and API"). */
export const PURPOSES = ["TimeEntries", "Expenses", "Agenda", "Deadlines", "Vacation", "Hr", "LegalTeam"] as const;
export type Purpose = (typeof PURPOSES)[number];

export const RIGHTS = ["Record", "Change", "Delete"] as const;
export type Right = (typeof RIGHTS)[number];

export type Role = "Leader" | "Member";

export type WorkGroupProfessional = {
  id: string;
  initials: string;
  name: string;
  displayName: string | null;
  status: "Active" | "Inactive";
};

/** A membership: from `joinedOn` until the day before `leftOn` (null while current). */
export type WorkGroupMembership = {
  professional: WorkGroupProfessional;
  role: Role;
  joinedOn: string;
  leftOn?: string | null;
};

export type WorkGroup = {
  id: string;
  version: number;
  name: string;
  active: boolean;
  purposes: Purpose[];
  leadersOverMembers: Right[];
  leadersSeeLeaders: boolean;
  leadersOverLeaders: Right[];
  members: WorkGroupMembership[];
  /** Ended memberships, latest first (at most 200). */
  pastMembers: WorkGroupMembership[];
  legacyId: string | null;
  /** Current Leaders whose sign-ins hold no Profile that approves or rejects time (ADR-0043 amendment 2026-12-01). */
  leadersWhoCannotApprove: string[];
  updatedBy: string;
  updatedAt: string;
};

export type WorkGroupListItem = {
  id: string;
  name: string;
  active: boolean;
  purposes: Purpose[];
  leadersOverMembers: Right[];
  leadersSeeLeaders: boolean;
  leadersOverLeaders: Right[];
  leaders: number;
  members: number;
  updatedAt: string;
};

export type WorkGroupPage = {
  items: WorkGroupListItem[];
  total: number;
  page: number;
  pageSize: number;
  counts: { active: number; inactive: number; all: number };
};

export type WorkGroupChange = { changedAt: string; changedBy: string; change: string };

export type WorkGroupHistoryPage = { items: WorkGroupChange[]; next: string | null };

export type ProfessionalWorkGroup = { id: string; name: string; active: boolean; purposes: Purpose[]; role: Role };

/** Purposes and rights in a fixed order, whatever order the API sends them in. */
export function ordered<T extends string>(values: readonly T[], order: readonly T[]): T[] {
  return order.filter((v) => values.includes(v));
}
