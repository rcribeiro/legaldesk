import { useCallback, useRef, useState } from "react";

import { RowQueue } from "./row-queue";

/**
 * A committed cell's outcome: saved, or refused with the reason in the User's words (and the server's code). `quiet` refusals are
 * handled by the screen itself (a justification asked under the cell), so no refusal is shown for them.
 */
export type CellOutcome = { ok: true } | { ok: false; message: string; code?: string; quiet?: boolean };

/** A refusal shown in its cell until the User edits that cell again or moves on. */
export type CellRefusal = { row: string; field: string; message: string; code?: string };

const keyOf = (row: string, field: string) => `${row}\u0000${field}`;

/**
 * Saving grid cells (docs/specs/prebill-review-ux-v2.md §4.2; docs/specs/ux-v2-other-screens.md §0): one request per committed cell,
 * queued per row ({@link RowQueue}); while it is in flight the cell shows what was typed (`pendingOf`, in italics with a spinner);
 * a refusal rolls the cell back and is kept to show in place (`refusal`). The `job` reads the row's version when it starts, so a
 * queued commit sends the version its predecessor's answer brought.
 */
export function useCellCommit() {
  const queue = useRef(new RowQueue());
  const [pending, setPending] = useState<ReadonlyMap<string, string>>(new Map());
  const [refusal, setRefusal] = useState<CellRefusal | null>(null);

  const commit = useCallback(
    (row: string, field: string, display: string, job: () => Promise<CellOutcome>): Promise<CellOutcome> => {
      const key = keyOf(row, field);
      setPending((p) => new Map(p).set(key, display));
      setRefusal((r) => (r && r.row === row && r.field === field ? null : r));
      const settle = (outcome: CellOutcome) => {
        setPending((p) => {
          if (p.get(key) !== display) return p; // a later commit of the same cell is showing its own text
          const next = new Map(p);
          next.delete(key);
          return next;
        });
        if (!outcome.ok && !outcome.quiet) setRefusal({ row, field, message: outcome.message, code: outcome.code });
        return outcome;
      };
      return queue.current
        .run(row, job)
        .then(settle, (error: unknown) =>
          settle({ ok: false, message: error instanceof Error ? error.message : String(error) }),
        );
    },
    [],
  );

  return {
    commit,
    /** What the User typed in a cell whose save is in flight; undefined when none is. */
    pendingOf: (row: string, field: string) => pending.get(keyOf(row, field)),
    /** Whether any save is in flight or queued. */
    saving: pending.size > 0,
    refusal,
    /** Shows a refusal in a cell without a request (what was typed isn't a value, or the edit can't be made at all). */
    refuse: useCallback((row: string, field: string, message: string) => setRefusal({ row, field, message }), []),
    clearRefusal: useCallback(() => setRefusal(null), []),
  };
}
