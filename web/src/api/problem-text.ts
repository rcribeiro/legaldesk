/**
 * The text of an API problem in the User's language: the message for its code with `{name}` placeholders filled from its
 * `params` (ISO dates as dates, ISO instants as the wall-clock date and time they were sent in, the firm's), or the API's
 * English message for an unknown code. Pure, so `node --test` runs it.
 */
export function problemText(
  problem: { code: string; message: string; params?: Record<string, string> | null },
  messages: Record<string, string>,
  date: (iso: string) => string,
): string {
  const template = messages[problem.code];
  if (template === undefined) return problem.message;
  return template.replace(/\{(\w+)\}/g, (whole, name: string) => {
    const value = problem.params?.[name];
    return value === undefined ? whole : formatParam(value, date);
  });
}

/** An ISO date as a date; an ISO instant (2026-12-02T12:00:00-03:00) as its own date and hh:mm; anything else as is. */
export function formatParam(value: string, date: (iso: string) => string): string {
  if (/^\d{4}-\d{2}-\d{2}$/.test(value)) return date(value);
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(value)) return `${date(value.slice(0, 10))} ${value.slice(11, 16)}`;
  return value;
}
