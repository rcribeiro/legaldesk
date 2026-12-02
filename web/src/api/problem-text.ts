/**
 * The text of an API problem in the User's language: the message for its code with `{name}` placeholders filled from its
 * `params` (ISO dates as dates, ISO instants as the wall-clock date and time they were sent in, the firm's), or the API's
 * English message for an unknown code. Pure, so `node --test` runs it.
 */
export function problemText(
  problem: { code: string; message: string; params?: Record<string, string> | null },
  messages: Record<string, string>,
  date: (iso: string) => string,
  endOfDay = "",
): string {
  const template = messages[problem.code];
  if (template === undefined) return problem.message;
  return template.replace(/\{(\w+)\}/g, (whole, name: string) => {
    const value = problem.params?.[name];
    return value === undefined ? whole : formatParam(value, date, endOfDay);
  });
}

/**
 * An ISO date as a date; an ISO month (2026-07) as 07/2026; an ISO instant (2026-12-02T12:00:00-03:00) as its own date and hh:mm, or, at 00:00 and with an
 * `endOfDay` label, as the day before and that label ("30/11/2026, fim do dia"); anything else as is.
 */
export function formatParam(value: string, date: (iso: string) => string, endOfDay = ""): string {
  if (/^\d{4}-\d{2}-\d{2}$/.test(value)) return date(value);
  if (/^\d{4}-\d{2}$/.test(value)) return `${value.slice(5, 7)}/${value.slice(0, 4)}`; // a month, as 07/2026 in every language
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(value)) return wallClock(value, date, endOfDay);
  return value;
}

/** An instant sent in the firm's time zone, as that wall-clock date and time; a close at 00:00 is the end of the day before. */
export function wallClock(iso: string, date: (iso: string) => string, endOfDay = ""): string {
  const day = iso.slice(0, 10);
  const time = iso.slice(11, 16);
  if (time === "00:00" && endOfDay) {
    const before = new Date(`${day}T00:00:00Z`);
    before.setUTCDate(before.getUTCDate() - 1);
    // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
    return `${date(before.toISOString().slice(0, 10))}, ${endOfDay}`;
  }
  return `${date(day)} ${time}`;
}
