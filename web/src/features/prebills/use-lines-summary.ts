import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";

import type { LinesSummary } from "./api.ts";
import type { GetState } from "./get-state";

/** A totals row read in parts: `counting` while a Descrição walk goes on ("x+ encontrados"). */
export type LinesSummaryState = GetState<LinesSummary> & { counting?: boolean };

/**
 * The lines grid's totals row (`lines/summary`), like `useGet`, plus Descrição's walk (docs/specs/prebill-review-ux-v2.md §11, step
 * 8b2b): its totals are counted by the server in parts of at most 5 s; while `walk.after` is set the hook asks for the next part
 * and adds its counts (whole numbers), so the row says "x+ encontrados" and grows until the walk ends. The value never is added
 * here: each part brings the whole walk's value so far, summed exactly and rounded once by the server. Never cached on the server,
 * so a new `version` starts the walk again.
 */
export function useLinesSummary(path: string | null, version: unknown = 0): LinesSummaryState {
  const api = useApiClient();
  const [state, setState] = useState<LinesSummaryState>({ status: "loading" });
  useEffect(() => {
    if (path === null) return;
    const controller = new AbortController();
    void (async () => {
      let merged: LinesSummary | null = null;
      let after: string | null = null;
      do {
        const url: string = after ? `${path}${path.includes("?") ? "&" : "?"}after=${encodeURIComponent(after)}` : path;
        const r = await api.get<LinesSummary>(url, controller.signal);
        if (controller.signal.aborted) return;
        if (!r.ok) {
          setState({ status: "error", httpStatus: r.status, code: r.problems[0]?.code ?? r.code });
          return;
        }
        const part: LinesSummary = r.data;
        merged = merged
          ? {
              ...part,
              rows: merged.rows + part.rows,
              lines: merged.lines + part.lines,
              minutes: merged.minutes + part.minutes,
              value: part.value,
              sections: part.sections.map((s) => ({
                position: s.position,
                rows: s.rows + (merged!.sections.find((m) => m.position === s.position)?.rows ?? 0),
              })),
            }
          : part;
        after = part.walk?.after ?? null;
        setState({ status: "ok", data: merged, path, version, counting: after !== null });
      } while (after !== null);
    })();
    return () => controller.abort();
  }, [api, path, version]);
  return state;
}
