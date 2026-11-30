import type { PickerOption } from "@/components/record-picker";

import { entryLabel, type ReferenceEntry } from "./reference-lists";

/** An entry as records carry it (a Matter's Office, a Client's Client Group). */
export type EntryRef = Pick<ReferenceEntry, "id" | "code" | "name" | "nameEn" | "nameEs">;

/** The picker option of an entry, in the User's language. */
export function entryOption(entry: EntryRef | null | undefined, locale: string): PickerOption | null {
  return entry ? { id: entry.id, label: entryLabel(entry, locale) } : null;
}
