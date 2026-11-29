/**
 * Time worked as the User types it, and as LegalDesk shows it (h:mm). Pure functions, so they run in `node --test`.
 * The server is authoritative: it rounds up to the Tenant's increment and checks the limits on save.
 */

/** A day has at most 24 hours (1440 minutes) for one Professional. */
export const MAX_MINUTES = 24 * 60;

/**
 * Minutes from what the User typed, or null when it is empty, not understood, zero or negative. Accepted:
 * - "1:30", "01:30", "0:45", "24:00": hours and minutes (minutes below 60);
 * - "1,5", "1.5", "0,25": fractional hours, with a comma or a point;
 * - "1h30", "1h", "1h30m": hours with "h", optionally followed by minutes;
 * - "90m", "90min", "45m": minutes;
 * - "2", "08": a bare whole number means hours, as LegalDesk 12's HM field does ("08" is 8 hours, not 8 minutes).
 * Spaces are ignored and letters may be in any case. Limits (at most 24 hours) are checked by the caller.
 */
export function parseDuration(text: string): number | null {
  const value = text.replace(/\s+/g, "").toLowerCase();
  if (!value) return null;
  let minutes: number | null = null;
  let match: RegExpExecArray | null;
  if ((match = /^(\d{1,3}):(\d{2})$/.exec(value))) {
    const m = Number(match[2]);
    if (m < 60) minutes = Number(match[1]) * 60 + m;
  } else if ((match = /^(\d*)[.,](\d+)h?$/.exec(value))) {
    minutes = Math.round(Number(`${match[1] || "0"}.${match[2]}`) * 60);
  } else if ((match = /^(\d{1,3})h(?:(\d{1,2})(?:m|min)?)?$/.exec(value))) {
    const m = match[2] ? Number(match[2]) : 0;
    if (m < 60) minutes = Number(match[1]) * 60 + m;
  } else if ((match = /^(\d{1,5})(?:m|min)$/.exec(value))) {
    minutes = Number(match[1]);
  } else if ((match = /^(\d{1,3})$/.exec(value))) {
    minutes = Number(match[1]) * 60;
  }
  return minutes !== null && minutes > 0 ? minutes : null;
}

/**
 * When fractional hours with two digits look like minutes ("1,05", "2.30"), the h:mm the User may have meant ("1:05"),
 * so the form can point out that a comma means a fraction of an hour. Null otherwise.
 */
export function decimalAsClock(text: string): string | null {
  const match = /^(\d+)[.,](\d{2})h?$/.exec(text.replace(/\s+/g, "").toLowerCase());
  return match && Number(match[2]) < 60 ? `${Number(match[1])}:${match[2]}` : null;
}

/** Rounds minutes up to the next multiple of the increment (e.g. 61 → 70 with 10-minute increments). */
export function roundUp(minutes: number, increment: number): number {
  if (increment <= 1) return Math.ceil(minutes);
  return Math.ceil(minutes / increment) * increment;
}

/** Minutes as h:mm, e.g. 90 → "1:30", 5 → "0:05", 600 → "10:00". */
export function formatDuration(minutes: number): string {
  const total = Math.max(0, Math.round(minutes));
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, "0")}`;
}

/** Adds days to an ISO date (yyyy-MM-dd), in UTC so no time zone shifts the day. */
export function addDays(iso: string, days: number): string {
  const date = new Date(`${iso}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

/** The Monday that starts the week of an ISO date (weeks start on Monday, as in Brazil's ISO 8601 usage). */
export function weekStart(iso: string): string {
  const day = new Date(`${iso}T00:00:00Z`).getUTCDay(); // 0 = Sunday
  return addDays(iso, day === 0 ? -6 : 1 - day);
}
