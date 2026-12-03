/**
 * A GET's state. An answer carries the `path` it answers: while the next request is on its way the previous answer stays on
 * screen, so whatever is derived and kept from it (a list's tab counts) must check that it answers the request now shown.
 */
export type GetState<T> =
  | { status: "loading" }
  | { status: "ok"; data: T; path: string; version: unknown; stale?: boolean }
  | { status: "error"; httpStatus: number };

/**
 * The answer's data when it answers `path` at `version` (a reload asks the same path again), else null: the previous request's
 * answer, still shown while the new one loads.
 */
export function answerFor<T>(state: GetState<T>, path: string | null, version: unknown = 0): T | null {
  return state.status === "ok" && state.path === path && Object.is(state.version, version) ? state.data : null;
}
