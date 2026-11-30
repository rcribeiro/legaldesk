/** What every Contact Point has (ADR-0035): an id once saved, a label, the main flag, archived instead of deleted. */
export type Common = {
  id?: string;
  label?: string | null;
  main: boolean;
  archived: boolean;
  /** When it was archived (ISO timestamp, from the server). */
  archivedAt?: string | null;
};
export type EmailPoint = Common & { address: string };
export type PhoneKind = "Mobile" | "Landline" | "Fax" | "Other";
export type PhonePoint = Common & { number: string; kind: PhoneKind; whatsApp: boolean };
export type SocialNetwork = "LinkedIn" | "Instagram" | "Facebook" | "X" | "YouTube" | "TikTok" | "Website" | "Other";
export type SocialPoint = Common & { handle: string; network: SocialNetwork | null; externalId?: string | null };

/** The main active entry of a list (what a role uses when it has chosen none). */
export function mainOf<T extends Common>(items: T[]): T | undefined {
  return items.find((i) => i.main && !i.archived);
}
