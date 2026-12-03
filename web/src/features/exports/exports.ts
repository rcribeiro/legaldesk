import type { ApiResult } from "@/api/http";
import { parseCondition, type Condition } from "@/components/list/list-query";
import { useApi } from "@/useApi";
import type { Locale } from "@/i18n/locale";

/** An Export as `GET /api/exports/{id}` returns it (ADR-0048). */
export type ExportView = {
  id: string;
  list: string;
  listNames: Partial<Record<Locale, string>>;
  query: string;
  /** The filters as the requester's screen showed them, in their language; empty on older Exports (then read `query`). */
  filters?: string[];
  format: string;
  mode: "Inline" | "Background";
  requestedBy: string;
  fullTaxIds: boolean;
  /** The file has the Clients' main e-mail, phone and social profile (clients.export-contacts). */
  contacts: boolean;
  state: ExportState;
  rowsExpected: number;
  rowsWritten: number;
  percent: number | null;
  secondsLeft: number | null;
  bytes: number;
  fileName: string;
  errorCode: string | null;
  requestedAt: string;
  startedAt: string | null;
  finishedAt: string | null;
  expiresAt: string | null;
  canceledBy: string | null;
};

export type ExportState = "Queued" | "Running" | "Ready" | "Failed" | "Canceled" | "Expired";

export type ExportLimits = { inlineRowLimit: number; safetyLimit: number; perUser: number };

/** Until the server answers: the ADR-0048 §3 defaults. */
const DEFAULT_LIMITS: ExportLimits = { inlineRowLimit: 10_000, safetyLimit: 1_000_000, perUser: 3 };

/**
 * The server's Export limits (`GET /api/exports/limits`): above `inlineRowLimit` rows the button asks before a background Export,
 * above `safetyLimit` it says the list is too large. The server decides either way; this only shapes the question.
 */
export function useExportLimits(): ExportLimits {
  const limits = useApi<ExportLimits>("/api/exports/limits");
  return limits.status === "ok" ? limits.data : DEFAULT_LIMITS;
}

export const FINAL_STATES: readonly ExportState[] = ["Ready", "Failed", "Canceled", "Expired"];

export function isFinal(state: ExportState): boolean {
  return FINAL_STATES.includes(state);
}

/** The lists that can be exported, by key, for the filter of the Exports lists (the server's sources hold the same names). */
export const LIST_NAMES: Record<string, Record<Locale, string>> = {
  clients: { "pt-BR": "Clientes", en: "Clients", es: "Clientes" },
  matters: { "pt-BR": "Casos", en: "Matters", es: "Asuntos" },
  "time-entries": { "pt-BR": "Lançamentos de horas", en: "Time entries", es: "Registros de horas" },
  professionals: { "pt-BR": "Profissionais", en: "Timekeepers", es: "Profesionales" },
  "data-issues": { "pt-BR": "Pendências de cadastro", en: "Data issues", es: "Pendientes de registro" },
  "billing-arrangements": {
    "pt-BR": "Regras de faturamento",
    en: "Billing arrangements",
    es: "Acuerdos de facturación",
  },
  "fee-types": { "pt-BR": "Tipos de honorário", en: "Fee types", es: "Tipos de honorarios" },
  "billing-issues": { "pt-BR": "Pendências de faturamento", en: "Billing issues", es: "Pendientes de facturación" },
  prebills: { "pt-BR": "Pré-faturas", en: "Pre-bills", es: "Prefacturas" },
  "prebill-lines": { "pt-BR": "Lançamentos da pré-fatura", en: "Pre-bill entries", es: "Registros de la prefactura" },
  "migration-problems": {
    "pt-BR": "Registros que ficaram para trás",
    en: "Records left behind",
    es: "Registros que quedaron atrás",
  },
  "reference-lists": { "pt-BR": "Tabelas de apoio", en: "Reference lists", es: "Listas de referencia" },
  exports: { "pt-BR": "Exportações", en: "Exports", es: "Exportaciones" },
};

/**
 * An older Export's filters (no `filters` recorded), from its query string: the search, the status tab, each condition and any
 * other parameter, leaving out sort and paging. Field keys stay as the list calls them; the page puts operators in words.
 */
export function queryFilters(query: string): {
  search: string | null;
  tab: string | null;
  conditions: Condition[];
  other: [string, string][];
} {
  const params = new URLSearchParams(query);
  const conditions = params.getAll("f").flatMap((raw) => parseCondition(raw) ?? []);
  const other = [...params.entries()].filter(
    ([k, v]) => v !== "" && !["f", "sort", "search", "tab", "page", "pageSize", "after", "r"].includes(k),
  );
  return { search: params.get("search") || null, tab: params.get("tab") || null, conditions, other };
}

/** The list's name in the User's language, as the source declared it. */
export function listName(e: Pick<ExportView, "list" | "listNames">, locale: Locale): string {
  return e.listNames[locale] ?? LIST_NAMES[e.list]?.[locale] ?? e.listNames["pt-BR"] ?? e.list;
}

/** The problem code of a refused call, e.g. "too-many-exports". */
export function problemCode(result: ApiResult<unknown>): string | null {
  return result.ok ? null : (result.problems[0]?.code ?? null);
}

/**
 * Saves the file: the link the API gives (5 minutes, the store's signed link or the API's one-use link) is opened as a normal
 * navigation, so the browser's download manager writes it straight to disk. The page never holds the file (ADR-0048 §4).
 */
export function openDownload(url: string): void {
  const link = document.createElement("a");
  link.href = url;
  link.rel = "noopener";
  link.download = "";
  document.body.appendChild(link);
  link.click();
  link.remove();
}

/** Remaining time as "2 min" / "45 s" in the User's language. */
export function shortDuration(seconds: number, locale: Locale): string {
  const unit = seconds >= 90 ? "minute" : "second";
  const value = unit === "minute" ? Math.round(seconds / 60) : Math.max(1, Math.round(seconds));
  return new Intl.NumberFormat(locale, { style: "unit", unit, unitDisplay: "short" }).format(value);
}
