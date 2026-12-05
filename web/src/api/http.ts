import { accessToken } from "@/auth/token";

/** A problem the API reports on a field (422), e.g. { path: "person.taxId", code: "invalid-cnpj" }. */
/** A problem the API reports; `params` carries values (ISO dates and instants) its message names, for codes that need them. */
export type ApiProblem = { path: string; code: string; message: string; params?: Record<string, string> | null };

/**
 * A failure carries the API's `message`, its field `problems` (422) and, for a conflict or a refusal (409, 403), the `code` it
 * answers with (`stale`, `text-exists`, `prebill-not-in-review`), so the screen can say what to do.
 */
export type ApiResult<T> =
  | { ok: true; data: T }
  | {
      ok: false;
      status: number;
      message: string;
      problems: ApiProblem[];
      code?: string;
      /** The answer's other fields, e.g. a 409 `stale`'s `contentVersion` (the version to send next). */
      body?: Record<string, unknown>;
    };

async function send<T>(
  method: string,
  path: string,
  body?: unknown,
  signal?: AbortSignal,
  extra?: Record<string, string>,
): Promise<ApiResult<T>> {
  const token = accessToken(); // read now, never captured: a renewed token reaches the next call without new clients
  let response: Response;
  try {
    response = await fetch(path, {
      method,
      headers: {
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
        ...(body === undefined ? {} : { "Content-Type": "application/json" }),
        ...extra,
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
    code: typeof json.code === "string" ? json.code : undefined,
    body: json,
  };
}

/**
 * Calls to the LegalDesk API with the signed-in User's token. One stable object for the app's lifetime: effects that depend on
 * it never rerun because the token was renewed (the token is read when each request is sent).
 */
const apiClient = {
  /** GET; pass `signal` to cancel it (an aborted request resolves as a failure with status 0). */
  get: <T>(path: string, signal?: AbortSignal) => send<T>("GET", path, undefined, signal),
  /**
   * POST; `headers` adds request headers, e.g. an `Idempotency-Key` so a repeated create returns the first result; pass `signal`
   * to cancel a read sent as a POST (an aborted request resolves as a failure with status 0).
   */
  post: <T>(path: string, body: unknown = {}, headers?: Record<string, string>, signal?: AbortSignal) =>
    send<T>("POST", path, body, signal, headers),
  put: <T>(path: string, body: unknown) => send<T>("PUT", path, body),
  /** DELETE; a 204 (no content) is a success with no data, else `T` is what the API answers. */
  del: <T = void>(path: string) => send<T>("DELETE", path),
};

export function useApiClient() {
  return apiClient;
}
