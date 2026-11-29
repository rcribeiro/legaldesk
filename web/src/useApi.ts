import { useEffect, useState } from "react";
import { useAuth } from "react-oidc-context";

type State<T> = { status: "loading" } | { status: "ok"; data: T } | { status: "error"; message: string };

/** GET a JSON endpoint of the LegalDesk API, with the signed-in User's token. `null` skips the call (stays loading). */
export function useApi<T>(path: string | null): State<T> {
  const auth = useAuth();
  const token = auth.user?.access_token;
  const [state, setState] = useState<State<T>>({ status: "loading" });

  useEffect(() => {
    if (path === null) return;
    const controller = new AbortController();
    fetch(path, {
      headers: token ? { Authorization: `Bearer ${token}` } : {},
      signal: controller.signal,
    })
      .then(async (response) => {
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        setState({ status: "ok", data: (await response.json()) as T });
      })
      .catch((error: unknown) => {
        if (!controller.signal.aborted) setState({ status: "error", message: String(error) });
      });
    return () => controller.abort();
  }, [path, token]);

  return state;
}
