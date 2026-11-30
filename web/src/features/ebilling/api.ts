/**
 * Shapes of the e-billing API (ADR-0037; docs/specs/ebilling.md): Code Sets (src/Modules/TimeExpense/Api/EbillingEndpoints.cs),
 * a Client's E-billing Profile (src/Modules/Billing/Api/EbillingProfileEndpoints.cs) and the codes on a Time Entry.
 */
export type CodeType = "Phase" | "Task" | "Activity" | "Expense";

export type CodeSetSummary = {
  id: string;
  version: number;
  key: string;
  name: string;
  description: string | null;
  active: boolean;
  source: string | null;
  sourceVersion: string | null;
  notice: string | null;
  seedKey: string | null;
  codes: number;
};

export type Code = { id: string; type: CodeType; code: string; name: string; phase: string | null; active: boolean };

export type CodeSetDetail = Omit<CodeSetSummary, "codes"> & { codes: Code[] };

export type SeedSet = {
  key: string;
  name: string;
  description: string | null;
  source: string;
  version: string;
  notice: string;
  phases: number;
  tasks: number;
  activities: number;
  expenses: number;
  activated: { id: string; key: string }[];
};

export const LEDES_FORMATS = [
  "Ledes1998B",
  "Ledes1998BIV2",
  "Ledes1998BIV5",
  "LedesXml20",
  "LedesXml21",
  "LedesXml22",
] as const;

export type LedesFormat = (typeof LEDES_FORMATS)[number];

/** How each LEDES Format is written; the names are the standard's own, the same in every language. */
export const LEDES_FORMAT_LABELS: Record<LedesFormat, string> = {
  Ledes1998B: "LEDES 1998B",
  Ledes1998BIV2: "LEDES 1998BI V2",
  Ledes1998BIV5: "LEDES 1998BI V5",
  LedesXml20: "LEDES XML 2.0",
  LedesXml21: "LEDES XML 2.1",
  LedesXml22: "LEDES XML 2.2",
};

export type EbillingProfile = {
  clientId: string;
  /** 0 while the Client has no Profile. */
  version: number;
  enabled: boolean;
  codeSet: { id: string; key: string; name: string; active: boolean } | null;
  requiresTask: boolean;
  requiresActivity: boolean;
  requiresExpense: boolean;
  format: LedesFormat | null;
};

/** The codes copied onto a Time Entry (ADR-0037 §4). */
export type EntryCodes = { codeSet: string; phase: string | null; task: string | null; activity: string | null };

export type CodeOption = { code: string; name: string; phase: string | null };

/** GET /api/time-entries/ebilling-context?matterId=: the Matter's effective Profile and the active codes for the pickers. */
export type EbillingContext = {
  enabled: boolean;
  codeSet: { id: string; key: string } | null;
  requiresTask: boolean;
  requiresActivity: boolean;
  phases: CodeOption[];
  tasks: CodeOption[];
  activities: CodeOption[];
};

/** The codes the time entry form holds and sends (`ebilling: { phase, task, activity }`). */
export type EntryCodeValues = { phase: string | null; task: string | null; activity: string | null };

export const NO_CODES: EntryCodeValues = { phase: null, task: null, activity: null };

/** The problem paths the form's e-billing fields show (ADR-0037 §5 refusals). */
export const EBILLING_FIELDS = ["ebilling.phase", "ebilling.task", "ebilling.activity"];

/** At most this many options show while typing in a code picker (Volumes and performance). */
export const MAX_SHOWN = 50;

/** Options whose code or name contains every word typed, ignoring case and accents. */
export function searchCodes(options: CodeOption[], text: string): CodeOption[] {
  const plain = (s: string) => s.normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();
  const words = plain(text).split(/\s+/).filter(Boolean);
  return options.filter((o) => words.every((w) => plain(`${o.code} ${o.name}`).includes(w))).slice(0, MAX_SHOWN);
}
