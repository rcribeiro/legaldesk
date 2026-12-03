import { useEffect, useState } from "react";

import { accessToken } from "@/auth/token";

/** A refusal's problems (`problems` of a 400/422 body), so a page can say why in the User's language. */
export type ApiStateProblem = { path: string; code: string; message: string; params?: Record<string, string> | null };

type State<T> =
  | { status: "loading" }
  | { status: "ok"; data: T; path: string }
  | { status: "error"; message: string; problems?: ApiStateProblem[] };

class HttpError extends Error {
  constructor(
    message: string,
    readonly problems: ApiStateProblem[],
  ) {
    super(message);
  }
}

/**
 * GET a JSON endpoint of the LegalDesk API, with the signed-in User's token. `null` skips the call (stays loading). It
 * refetches only when `path` changes: the token is read when the request is sent, so a silent renewal refetches nothing.
 */
export function useApi<T>(path: string | null): State<T> {
  const [state, setState] = useState<State<T>>({ status: "loading" });

  useEffect(() => {
    if (path === null) return;
    const controller = new AbortController();
    const token = accessToken();
    fetch(path, {
      headers: token ? { Authorization: `Bearer ${token}` } : {},
      signal: controller.signal,
    })
      .then(async (response) => {
        if (!response.ok) {
          let problems: ApiStateProblem[] = [];
          try {
            const body = (await response.json()) as { problems?: ApiStateProblem[] };
            problems = Array.isArray(body.problems) ? body.problems : [];
          } catch {
            // not JSON: the status says enough
          }
          throw new HttpError(`HTTP ${response.status}`, problems);
        }
        setState({ status: "ok", data: (await response.json()) as T, path });
      })
      .catch((error: unknown) => {
        if (!controller.signal.aborted)
          setState({
            status: "error",
            message: error instanceof HttpError ? error.message : String(error),
            problems: error instanceof HttpError ? error.problems : undefined,
          });
      });
    return () => controller.abort();
  }, [path]);

  return state;
}
