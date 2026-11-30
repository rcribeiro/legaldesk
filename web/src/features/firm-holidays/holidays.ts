/** A Firm Holiday as GET /api/firm-holidays returns it (src/Platform/Calendar/Api/CalendarEndpoints.cs); yearly ones in year 2000. */
export type FirmHoliday = { id: string; version: number; date: string; everyYear: boolean; name: string };

/**
 * The day a holiday falls on in `year`: its own date, or its day and month that year when it repeats; null when a yearly
 * 29 February meets a year that has none (it applies in leap years only). Pure, so `node --test` runs it.
 */
export function dayIn(holiday: Pick<FirmHoliday, "date" | "everyYear">, year: number): string | null {
  if (!holiday.everyYear) return holiday.date;
  const monthDay = holiday.date.slice(4);
  const leap = (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0;
  return monthDay === "-02-29" && !leap ? null : `${String(year).padStart(4, "0")}${monthDay}`;
}
