/**
 * The pure rules of a record page (docs/ux/reference-patterns.md, "Record pages"): what counts as a change, which section
 * shows an error count or a changed dot, which problems the User sees yet, and which section the scroll is in. No React here,
 * so `node --test` checks them (record-state.test.ts).
 */

/** One section of the record, in the order of the page (for a Layout, its visible `layout.sections`). */
export type RecordSectionInfo = { key: string; label: string };

/** One unsaved change: a field (or one row of a list) that differs from what is saved, and the section it is in. */
export type RecordChange = { key: string; section: string };

/**
 * A missing or invalid field. `field` is the id of its control on the page (where the save bar's link jumps); `server` marks a
 * refusal from the last save, which shows at once, while the form's own checks show after the field is left or on Salvar.
 */
export type RecordProblem = { field: string; section: string; label: string; message: string; server?: boolean };

/** What the section jump shows beside a section: its error count (red) or, without errors, a changed dot (amber). */
export type SectionMark = { errors: number; changed: boolean };

/**
 * Two values are the same for "changed" when the User would call them the same: empty text, null and undefined are all
 * "empty", and arrays compare item by item. Typing the saved value back clears the change (the Pre-bill's "Editado" rule).
 */
export function sameValue(a: unknown, b: unknown): boolean {
  const empty = (v: unknown) => v === null || v === undefined || v === "";
  if (empty(a) && empty(b)) return true;
  if (Array.isArray(a) && Array.isArray(b)) return a.length === b.length && a.every((v, i) => sameValue(v, b[i]));
  return a === b;
}

/** The changes between the saved values and the draft, one per field named in `sections` (field → section). */
export function fieldChanges(
  saved: Record<string, unknown>,
  draft: Record<string, unknown>,
  sections: Record<string, string>,
): RecordChange[] {
  return Object.entries(sections)
    .filter(([field]) => !sameValue(saved[field], draft[field]))
    .map(([key, section]) => ({ key, section }));
}

/** The changes to a set of keys (e.g. a Profile's Permissions): one per key added or removed, so each counts once. */
export function setChanges(
  saved: readonly string[],
  draft: readonly string[],
  sectionOf: (key: string) => string,
): RecordChange[] {
  const before = new Set(saved);
  const after = new Set(draft);
  return [...[...after].filter((k) => !before.has(k)), ...[...before].filter((k) => !after.has(k))].map((k) => ({
    key: k,
    section: sectionOf(k),
  }));
}

/**
 * The problems to show: from the server always; the form's own after the User left that field or tried to save, so a new
 * record doesn't open covered in red.
 */
export function visibleProblems(
  problems: readonly RecordProblem[],
  touched: ReadonlySet<string>,
  attempted: boolean,
): RecordProblem[] {
  return problems.filter((p) => p.server || attempted || touched.has(p.field));
}

/** Per section: how many shown problems it has and whether it has changes. */
export function sectionMarks(
  sections: readonly RecordSectionInfo[],
  changes: readonly RecordChange[],
  problems: readonly RecordProblem[],
): Map<string, SectionMark> {
  const marks = new Map(sections.map((s) => [s.key, { errors: 0, changed: false }]));
  for (const p of problems) {
    const mark = marks.get(p.section);
    if (mark) mark.errors++;
  }
  for (const c of changes) {
    const mark = marks.get(c.section);
    if (mark) mark.changed = true;
  }
  return marks;
}

/**
 * The section the User is reading (scroll-spy): the last one whose top has passed the top of the scrolling region (with a
 * small allowance), or the last section once the region is scrolled to the end, so a short last section can be current.
 */
export function currentSection(
  tops: readonly { key: string; top: number }[],
  scroll: { top: number; height: number; scrollHeight: number },
  allowance = 40,
): string | undefined {
  const first = tops[0];
  const last = tops[tops.length - 1];
  if (!first || !last) return undefined;
  if (scroll.top > 0 && scroll.top + scroll.height >= scroll.scrollHeight - 4) return last.key;
  let current = first.key;
  for (const t of tops) if (t.top - allowance <= scroll.top) current = t.key;
  return current;
}

/** The section before or after `current` (Alt+↑/↓), or undefined at either end. */
export function neighbourSection(keys: readonly string[], current: string | undefined, step: 1 | -1) {
  const index = current === undefined ? -1 : keys.indexOf(current);
  return keys[index + step];
}
