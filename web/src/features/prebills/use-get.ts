import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";

import type { GetState } from "./get-state";

export type { GetState } from "./get-state";
export { answerFor } from "@/api/answer";

/**
 * GET `path` again whenever `path` or `version` changes, without a cache-busting parameter in the URL. `keep` keeps the last
 * good answer when a later request fails (a poll that misses once), so the page never turns into "not found" mid-way; it is then marked `stale`.
 */
export function useGet<T>(path: string | null, version: unknown = 0, keep = false): GetState<T> {
  const api = useApiClient();
  const [state, setState] = useState<GetState<T>>({ status: "loading" });
  useEffect(() => {
    if (path === null) return;
    const controller = new AbortController();
    void api.get<T>(path, controller.signal).then((r) => {
      if (controller.signal.aborted) return;
      setState((previous) =>
        r.ok
          ? { status: "ok", data: r.data, path, version }
          : keep && previous.status === "ok"
            ? { ...previous, stale: true }
            : { status: "error", httpStatus: r.status, code: r.problems[0]?.code ?? r.code },
      );
    });
    return () => controller.abort();
  }, [api, path, version, keep]);
  return state;
}
