import type { TimeEntry } from "./api";

/** A Shared Entry offer as the API answers it (docs/specs/timesheet-productivity.md §3.10). */
export type SharedEntry = {
  id: string;
  version: number;
  status: SharedStatus;
  colleagueProfessionalId: string;
  colleagueInitials: string;
  syncTime: boolean;
  syncNarrative: boolean;
  colleagueEntryId: string | null;
  offeredBy: string;
  offeredAt: string;
  answeredBy: string | null;
  answeredAt: string | null;
  rejectionNote: string | null;
  /** The source entry as it is now; null when it was deleted. */
  source: TimeEntry | null;
};

export type SharedStatus = "Pending" | "Accepted" | "Rejected" | "Withdrawn";

export const SHARED_STATUSES: SharedStatus[] = ["Pending", "Accepted", "Rejected", "Withdrawn"];

/** A page of the colleague's inbox, newest first, with the counts per status and the cursor of the next page. */
export type SharedInbox = { items: SharedEntry[]; counts: Partial<Record<SharedStatus, number>>; next: string | null };

/** At most this many offers answered at once (SharedEntryService.MaxBulk). */
export const MAX_BULK = 50;

/** Colleagues who may get an offer: active Professionals with a sign-in. */
export const COLLEAGUE_SEARCH = "/api/professionals?status=Active&withLogin=true&pageSize=8";
