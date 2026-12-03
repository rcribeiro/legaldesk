/**
 * A GET hook's answer carries the request it answers (`path`, and the `version` that asked it again). While the next request is on
 * its way the previous answer stays on screen, so whatever is derived and kept from it (a list's tab counts) must check that it
 * answers the request now shown.
 */
export type Answered<T> = { status: "ok"; data: T; path: string; version?: unknown };

/**
 * The answer's data when it answers `path` (at `version`, when the hook has one: a reload asks the same path again), else null:
 * the previous request's answer, still shown while the new one loads.
 */
export function answerFor<T>(
  state: { status: string } | Answered<T>,
  path: string | null,
  version: unknown = 0,
): T | null {
  if (state.status !== "ok" || !("path" in state) || state.path !== path) return null;
  return "version" in state && !Object.is(state.version, version) ? null : state.data;
}
