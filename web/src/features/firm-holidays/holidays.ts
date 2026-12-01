/** A Firm Holiday as GET /api/firm-holidays returns it (src/Platform/Calendar/Api/CalendarEndpoints.cs); yearly ones in year 2000. */
export type HolidayScope = "Firm" | "National" | "State" | "Municipality" | "Office";

export const HOLIDAY_SCOPES: HolidayScope[] = ["Firm", "National", "State", "Municipality", "Office"];

export type FirmHoliday = {
  id: string;
  version: number;
  date: string;
  everyYear: boolean;
  name: string;
  /** Where it applies (glossary: Holiday Scope, ADR-0054); only the scope's key is set. */
  scope: HolidayScope;
  countryCode: string | null;
  uf: string | null;
  municipalityCode: string | null;
  officeId: string | null;
  /** A partial day's hours off; null: the whole day. */
  hoursOff: number | null;
  countsForDeadlines: boolean;
  code: string | null;
  source: "Manual" | "Law" | "Curated" | "Import" | "Preload";
};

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

/**
 * Where a holiday applies, as its chip reads: the scope's word for the whole firm and the country, the UF for a state, the
 * Municipality ("São Paulo/SP") and the Office by name; the raw key when the name isn't loaded yet.
 */
export function placeLabel(
  holiday: Pick<FirmHoliday, "scope" | "countryCode" | "uf" | "municipalityCode" | "officeId">,
  words: { firm: string; national: string },
  municipalities: Record<string, { name: string; uf: string }>,
  offices: Record<string, string>,
): string {
  switch (holiday.scope) {
    case "National":
      return holiday.countryCode && holiday.countryCode !== "BR"
        ? `${words.national} (${holiday.countryCode})`
        : words.national;
    case "State":
      return holiday.uf ?? "";
    case "Municipality": {
      const m = holiday.municipalityCode ? municipalities[holiday.municipalityCode] : undefined;
      return m ? `${m.name}/${m.uf}` : (holiday.municipalityCode ?? "");
    }
    case "Office":
      return (holiday.officeId && offices[holiday.officeId]) || (holiday.officeId ?? "");
    default:
      return words.firm;
  }
}
