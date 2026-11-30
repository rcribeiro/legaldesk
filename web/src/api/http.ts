import { useMemo } from "react";
import { useAuth } from "react-oidc-context";

/** A problem the API reports on a field (422), e.g. { path: "person.taxId", code: "invalid-cnpj" }. */
/** A problem the API reports; `params` carries values (ISO dates and instants) its message names, for codes that need them. */
export type ApiProblem = { path: string; code: string; message: string; params?: Record<string, string> | null };

export type ApiResult<T> =
  { ok: true; data: T } | { ok: false; status: number; message: string; problems: ApiProblem[] };

async function send<T>(
  token: string | undefined,
  method: string,
  path: string,
  body?: unknown,
  signal?: AbortSignal,
): Promise<ApiResult<T>> {
  let response: Response;
  try {
    response = await fetch(path, {
      method,
      headers: {
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
        ...(body === undefined ? {} : { "Content-Type": "application/json" }),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
      signal,
    });
  } catch (error) {
    return { ok: false, status: 0, message: String(error), problems: [] };
  }
  const text = await response.text();
  let json: Record<string, unknown> = {};
  try {
    json = text ? (JSON.parse(text) as Record<string, unknown>) : {};
  } catch {
    // Not JSON (e.g. a proxy or server error page): report the status, never throw.
  }
  if (response.ok) return { ok: true, data: json as T };
  return {
    ok: false,
    status: response.status,
    message: typeof json.message === "string" ? json.message : `HTTP ${response.status}`,
    problems: Array.isArray(json.problems) ? (json.problems as ApiProblem[]) : [],
  };
}

/** Calls to the LegalDesk API with the signed-in User's token. */
export function useApiClient() {
  const token = useAuth().user?.access_token;
  return useMemo(
    () => ({
      /** GET; pass `signal` to cancel it (an aborted request resolves as a failure with status 0). */
      get: <T>(path: string, signal?: AbortSignal) => send<T>(token, "GET", path, undefined, signal),
      post: <T>(path: string, body: unknown = {}) => send<T>(token, "POST", path, body),
      put: <T>(path: string, body: unknown) => send<T>(token, "PUT", path, body),
      /** DELETE; a 204 (no content) is a success with no data, else `T` is what the API answers. */
      del: <T = void>(path: string) => send<T>(token, "DELETE", path),
    }),
    [token],
  );
}
