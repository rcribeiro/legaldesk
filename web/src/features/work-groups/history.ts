/**
 * A Work Group history row in the User's language (docs/specs/work-groups.md, "History"). The API stores it as data
 * (`{"v":1,"items":[...]}`); rows written before that, and the Pre-load's, hold plain text, shown as it is. Pure, so
 * `node --test` runs it.
 */

type Item =
  | {
      t: "created";
      name: string;
      active: boolean;
      purposes: string[];
      overMembers: string[];
      seeLeaders: boolean;
      overLeaders: string[];
    }
  | { t: "name"; before: string; after: string }
  | { t: "active"; after: boolean }
  | { t: "purposes"; added: string[]; removed: string[] }
  | { t: "overMembers" | "overLeaders"; before: string[]; after: string[] }
  | { t: "seeLeaders"; after: boolean }
  | { t: "members"; changes: MemberChange[]; more?: number };

/** One membership change (ADR-0043 §6); days ISO, absent when they were the day of the change. */
type MemberChange =
  | { k: "Added"; who: string; role: string; from?: string; until?: string }
  | { k: "RoleChanged"; who: string; before: string; after: string; from?: string; until?: string }
  | { k: "StartMoved"; who: string; role: string; was: string; day: string }
  | { k: "Ended"; who: string; role: string; day: string }
  | { k: "Removed"; who: string; role?: string; day?: string };

export type WorkGroupHistoryWords = {
  created: string; // "Grupo criado: {name}"
  activated: string;
  deactivated: string;
  name: string;
  purposes: string;
  overMembers: string;
  seeLeaders: string;
  overLeaders: string;
  members: string;
  yes: string;
  no: string;
  none: string;
  more: string; // "e mais {count}"
  from: string; // "desde {day}"
  until: string; // "até {day}"
  on: string; // "em {day}"
  startMoved: string; // "início {was} → {day}"
  date: (iso: string) => string;
  purpose: Record<string, string>;
  right: Record<string, string>;
  role: Record<string, string>;
};

/** The lines to show, or null when the row holds plain text. */
export function workGroupHistoryLines(change: string, w: WorkGroupHistoryWords): string[] | null {
  // Anything unexpected (a newer format, a damaged row) falls back to the text as stored, never breaking the history.
  try {
    const parsed = JSON.parse(change) as { v?: number; items?: Item[]; more?: number };
    if (parsed?.v !== 1 || !Array.isArray(parsed.items)) return null;
    const result = parsed.items.flatMap((item) => lines(item, w));
    if (parsed.more) result.push(fill(w.more, { count: String(parsed.more) }));
    return result;
  } catch {
    return null;
  }
}

function lines(item: Item, w: WorkGroupHistoryWords): string[] {
  const rights = (list: string[]) => (list.length ? list.map((r) => w.right[r] ?? r).join(", ") : w.none);
  const purposes = (list: string[]) => (list.length ? list.map((p) => w.purpose[p] ?? p).join(", ") : w.none);
  switch (item.t) {
    case "created":
      return [
        fill(w.created, { name: item.name }) + (item.active ? "" : ` (${w.deactivated})`),
        `${w.purposes}: ${purposes(item.purposes)}`,
        `${w.overMembers}: ${rights(item.overMembers)}`,
        `${w.seeLeaders}: ${item.seeLeaders ? w.yes : w.no}`,
        `${w.overLeaders}: ${rights(item.overLeaders)}`,
      ];
    case "name":
      return [`${w.name}: ${item.before} → ${item.after}`];
    case "active":
      return [item.after ? w.activated : w.deactivated];
    case "purposes":
      return [
        `${w.purposes}: ${[...item.added.map((p) => `+${w.purpose[p] ?? p}`), ...item.removed.map((p) => `−${w.purpose[p] ?? p}`)].join(", ")}`,
      ];
    case "overMembers":
    case "overLeaders":
      return [`${w[item.t]}: ${rights(item.before)} → ${rights(item.after)}`];
    case "seeLeaders":
      return [`${w.seeLeaders}: ${item.after ? w.yes : w.no}`];
    case "members": {
      const day = (template: string, iso?: string) => (iso ? ` ${fill(template, { day: w.date(iso) })}` : "");
      const role = (r?: string) => (r ? ` (${w.role[r] ?? r})` : "");
      const parts = item.changes.map((c) => {
        switch (c.k) {
          case "Added":
            return `+${c.who}${role(c.role)}${day(w.from, c.from)}${day(w.until, c.until)}`;
          case "RoleChanged":
            return `${c.who}: ${w.role[c.before] ?? c.before} → ${w.role[c.after] ?? c.after}${day(w.from, c.from)}${day(w.until, c.until)}`;
          case "StartMoved":
            return `${c.who}${role(c.role)}: ${fill(w.startMoved, { was: w.date(c.was), day: w.date(c.day) })}`;
          case "Ended":
            return `−${c.who}${role(c.role)}${day(w.on, c.day)}`;
          default:
            return `−${c.who}${role(c.role)}${day(w.on, c.day)}`;
        }
      });
      if (item.more) parts.push(fill(w.more, { count: String(item.more) }));
      return [`${w.members}: ${parts.join(", ")}`];
    }
    default:
      return [];
  }
}

function fill(template: string, values: Record<string, string>): string {
  return template.replace(/\{(\w+)\}/g, (whole, name: string) => values[name] ?? whole);
}
