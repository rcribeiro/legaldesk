import { useMemo } from "react";
import { useAuth } from "react-oidc-context";

/** A problem the API reports on a field (422), e.g. { path: "person.taxId", code: "invalid-cnpj" }. */
/** A problem the API reports; `params` carries values (ISO dates and instants) its message names, for codes that need them. */
export type ApiProblem = { path: string; code: string; message: string; params?: Record<string, string> | null };

export type ApiResult<T> =
  { ok: true; data: T } | { ok: false; status: number; message: string; problems: ApiProblem[] };

async function send<T>(token: string | undefined, method: string, path: string, body?: unknown): Promise<ApiResult<T>> {
  let response: Response;
  try {
    response = await fetch(path, {
      method,
      headers: {
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
        ...(body === undefined ? {} : { "Content-Type": "application/json" }),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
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
      get: <T>(path: string) => send<T>(token, "GET", path),
      post: <T>(path: string, body: unknown = {}) => send<T>(token, "POST", path, body),
      put: <T>(path: string, body: unknown) => send<T>(token, "PUT", path, body),
      /** DELETE; a 204 (no content) is a success with no data, else `T` is what the API answers. */
      del: <T = void>(path: string) => send<T>(token, "DELETE", path),
      /** Downloads a file the API returns (e.g. a CSV export) under the name the API gives it. */
      /** `onRefused` receives the API's problem codes when it refuses the download (e.g. 422 "export-too-large"). */
      download: async (path: string, fallbackName: string, onRefused?: (codes: string[]) => void): Promise<boolean> => {
        try {
          const response = await fetch(path, { headers: token ? { Authorization: `Bearer ${token}` } : {} });
          if (!response.ok) {
            const body = (await response.json().catch(() => ({}))) as { problems?: { code?: string }[] };
            onRefused?.((body.problems ?? []).flatMap((p) => (p.code ? [p.code] : [])));
            return false;
          }
          const name =
            /filename="?([^";]+)"?/.exec(response.headers.get("Content-Disposition") ?? "")?.[1] ?? fallbackName;
          const url = URL.createObjectURL(await response.blob());
          const link = document.createElement("a");
          link.href = url;
          link.download = name;
          link.click();
          // Revoking the URL right after the click can cancel the save in some browsers: let the download start first.
          // This whole fetch + Blob path goes away with Exports (ADR-0048 §4), which download by a signed link.
          window.setTimeout(() => URL.revokeObjectURL(url), 60_000);
          return true;
        } catch {
          return false;
        }
      },
    }),
    [token],
  );
}
