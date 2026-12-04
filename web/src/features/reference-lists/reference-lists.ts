/** The Reference Lists and their entries as the API returns them (docs/specs/pilot-fields.md §1). Pure, so `node --test` runs it. */

export const REFERENCE_LISTS = [
  "offices",
  "practice-areas",
  "practice-subareas",
  "practice-groups",
  "client-groups",
] as const;

export type ReferenceListSlug = (typeof REFERENCE_LISTS)[number];

export type ReferenceEntry = {
  id: string;
  version: number;
  code: string | null;
  name: string;
  nameEn: string | null;
  nameEs: string | null;
  active: boolean;
  /** Sub-areas only. */
  practiceAreaId: string | null;
  /** Sub-areas only: the Practice Area's names ("Área › Subárea"). */
  practiceArea?: { name: string; nameEn: string | null; nameEs: string | null } | null;
  /** Offices only (ADR-0054): the country, and in Brazil the IBGE Municipality, its name and UF. */
  countryCode?: string | null;
  municipalityCode?: string | null;
  municipalityName?: string | null;
  uf?: string | null;
};

/** A page of a Reference List; `next` is the cursor of the next page (after=), null on the last one (keyset, ADR-0048). */
/** `total` is counted on the first page only (or with count=true): null on the next ones, which keep the first page's. */
export type ReferenceEntryPage = {
  items: ReferenceEntry[];
  total: number | null;
  next: string | null;
  pageSize: number;
};

/** The name a User reading in `locale` sees: its translation, or the pt-BR name. */
export function entryName(entry: Pick<ReferenceEntry, "name" | "nameEn" | "nameEs">, locale: string): string {
  if (locale === "en") return entry.nameEn || entry.name;
  if (locale === "es") return entry.nameEs || entry.name;
  return entry.name;
}

/** "SP · São Paulo", or the name alone when the entry has no code. */
export function entryLabel(
  entry: Pick<ReferenceEntry, "code" | "name" | "nameEn" | "nameEs"> & Partial<Pick<ReferenceEntry, "practiceArea">>,
  locale: string,
): string {
  const name = entry.practiceArea
    ? `${entryName(entry.practiceArea, locale)} › ${entryName(entry, locale)}`
    : entryName(entry, locale);
  return entry.code ? `${entry.code} · ${name}` : name;
}

export function isReferenceList(value: string | null): value is ReferenceListSlug {
  return (REFERENCE_LISTS as readonly string[]).includes(value ?? "");
}
