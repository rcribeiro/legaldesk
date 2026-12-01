import { useCallback, useEffect, useRef, useState } from "react";
import { accessToken } from "@/auth/token";

import { MAX_WIDGETS, streamBatch, type BatchError, type LayoutWidget } from "./api";

export type WidgetState =
  | { status: "loading"; previous?: Loaded }
  | ({ status: "ok"; notice?: "refresh-too-soon" } & Loaded)
  | { status: "error"; error: BatchError; previous?: Loaded }
  | { status: "hidden" };

type Loaded = { data: unknown; asOf: string | null; link: string | null };

/** How far below the viewport a Widget starts loading (spec §2, "Loading"; LegalDesk 12 RES §7). */
export const LOAD_MARGIN = "400px";

/**
 * Widget data in batches (docs/specs/home-dashboard.md §7): every Widget that comes within 400 px of the viewport in the same
 * moment goes into one `POST /api/dashboard/data`, never one request per Widget; results render as each streams in. A
 * newer request for a key makes older answers for it stale, and they are dropped; leaving the page aborts everything.
 */
export function useWidgetData(widgets: readonly LayoutWidget[]) {
  const [states, setStates] = useState<Record<string, WidgetState>>({});
  const requested = useRef(new Map<string, number>());
  const sequence = useRef(0);
  const controllers = useRef(new Set<AbortController>());
  const queue = useRef(new Set<string>());
  const flushTimer = useRef<number | null>(null);
  const settingsOf = useRef(new Map<string, Record<string, string> | null | undefined>());
  useEffect(() => {
    settingsOf.current = new Map(widgets.map((w) => [w.key, w.settings]));
  }, [widgets]);

  useEffect(() => {
    const all = controllers.current;
    return () => all.forEach((c) => c.abort());
  }, []);

  const load = useCallback(
    (keys: string[], refresh = false) => {
      if (keys.length === 0) return;
      const id = ++sequence.current;
      keys.forEach((k) => requested.current.set(k, id));
      setStates((s) => {
        const next = { ...s };
        for (const k of keys) {
          const current = s[k];
          const previous =
            current?.status === "ok" ? { data: current.data, asOf: current.asOf, link: current.link } : undefined;
          next[k] = { status: "loading", previous };
        }
        return next;
      });
      const controller = new AbortController();
      controllers.current.add(controller);
      void streamBatch(
        accessToken(),
        keys.map((key) => ({ key, settings: settingsOf.current.get(key) })),
        refresh,
        controller.signal,
        (line) => {
          if (requested.current.get(line.key) !== id) return; // a newer request owns this Widget
          setStates((s) => {
            const current = s[line.key];
            const previous =
              current?.status === "loading" ? current.previous : current?.status === "ok" ? current : undefined;
            if (!line.error) {
              return {
                ...s,
                [line.key]: { status: "ok", data: line.data, asOf: line.asOf ?? null, link: line.link ?? null },
              };
            }
            if (line.error === "widget-not-available" || line.error === "unknown-widget") {
              return { ...s, [line.key]: { status: "hidden" } };
            }
            if (line.error === "refresh-too-soon" && previous) {
              return { ...s, [line.key]: { status: "ok", ...previous, notice: "refresh-too-soon" } };
            }
            return { ...s, [line.key]: { status: "error", error: line.error, previous } };
          });
        },
      ).finally(() => controllers.current.delete(controller));
    },
    [], // the token is read per batch: a renewal reloads nothing
  );

  /** Queues Widgets that came near the viewport; the ones queued together go in one batch. */
  const want = useCallback(
    (key: string) => {
      if (requested.current.has(key)) return;
      queue.current.add(key);
      if (flushTimer.current !== null) return;
      flushTimer.current = window.setTimeout(() => {
        flushTimer.current = null;
        const keys = [...queue.current];
        queue.current.clear();
        for (let i = 0; i < keys.length; i += MAX_WIDGETS) load(keys.slice(i, i + MAX_WIDGETS)); // the server takes 24 keys a batch
      }, 30);
    },
    [load],
  );

  /** Forgets a Widget's data, so it loads again (after its settings change). */
  const forget = useCallback((key: string) => {
    requested.current.delete(key);
    setStates((s) => {
      const next = { ...s };
      delete next[key];
      return next;
    });
  }, []);

  return { states, want, load, forget };
}
