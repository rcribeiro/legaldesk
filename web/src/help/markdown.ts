/**
 * The small Markdown subset Feature Guides use (headings, paragraphs, lists, GFM tables, **bold**, *italic* or _italic_,
 * `code`, [links](/path)), parsed into blocks the help panel renders as React elements (never as HTML). Pure, so the
 * Feature Guide check uses it to validate links and anchors, and to fail on Markdown it doesn't support
 * ({@link unsupported}).
 */
export type Inline =
  | { kind: "text"; text: string }
  | { kind: "strong"; text: string }
  | { kind: "em"; text: string }
  | { kind: "code"; text: string }
  | { kind: "link"; text: string; href: string };

export type Block =
  | { kind: "heading"; level: 1 | 2 | 3; text: string; id: string }
  | { kind: "paragraph"; content: Inline[] }
  | { kind: "list"; ordered: boolean; items: Inline[][] }
  | {
      kind: "table";
      header: Inline[][];
      align: Align[];
      rows: Inline[][][];
      /** Cells past the header's columns, which the panel can't show (the guide check fails on them). */
      extra: string[];
    };

export type Align = "left" | "center" | "right" | undefined;

/** A table row's cells: "| a | b |" → ["a", "b"]; a backslash before a pipe keeps it in the cell. */
function cells(line: string): string[] {
  return line
    .replace(/^\|/, "")
    .replace(/(?<!\\)\|$/, "")
    .split(/(?<!\\)\|/)
    .map((cell) => cell.trim().replace(/\\\|/g, "|"));
}

const DELIMITER = /^\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)*\|?$/;
const isRow = (line: string) => line.startsWith("|") && line.endsWith("|") && line.length > 1;

/** A heading's anchor: lower case, no accents, words joined by dashes ("Antes de começar" → "antes-de-comecar"). */
export function slug(text: string): string {
  return text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-|-$/g, "");
}

export function parseMarkdown(source: string): Block[] {
  const blocks: Block[] = [];
  let paragraph: string[] = [];
  let list: { ordered: boolean; items: string[] } | null = null;

  const flush = () => {
    if (paragraph.length) blocks.push({ kind: "paragraph", content: parseInline(paragraph.join(" ")) });
    if (list) blocks.push({ kind: "list", ordered: list.ordered, items: list.items.map(parseInline) });
    paragraph = [];
    list = null;
  };

  const lines = source.split(/\r?\n/);
  for (let n = 0; n < lines.length; n++) {
    const raw = lines[n]!;
    const line = raw.trim();
    // A GFM table: a header row, a delimiter row (|---|:--:|) and body rows, each starting and ending with a pipe.
    if (isRow(line) && DELIMITER.test(lines[n + 1]?.trim() ?? "")) {
      flush();
      const header = cells(line);
      const align = cells(lines[n + 1]!.trim()).map((d): Align =>
        d.startsWith(":") && d.endsWith(":")
          ? "center"
          : d.endsWith(":")
            ? "right"
            : d.startsWith(":")
              ? "left"
              : undefined,
      );
      const rows: Inline[][][] = [];
      const extra: string[] = [];
      for (n += 2; n < lines.length && isRow(lines[n]!.trim()); n++) {
        const row = cells(lines[n]!.trim());
        rows.push(header.map((_, i) => parseInline(row[i] ?? "")));
        extra.push(...row.slice(header.length));
      }
      n--;
      blocks.push({
        kind: "table",
        header: header.map(parseInline),
        align: header.map((_, i) => align[i]),
        rows,
        extra,
      });
      continue;
    }
    const heading = /^(#{1,3})\s+(.*)$/.exec(line);
    const bullet = /^[-*]\s+(.*)$/.exec(line);
    const numbered = /^\d+\.\s+(.*)$/.exec(line);
    if (!line) {
      flush();
    } else if (heading) {
      flush();
      const text = heading[2]!.trim();
      blocks.push({ kind: "heading", level: heading[1]!.length as 1 | 2 | 3, text, id: slug(text) });
    } else if (bullet || numbered) {
      const ordered = !!numbered;
      if (paragraph.length || (list && list.ordered !== ordered)) flush();
      list ??= { ordered, items: [] };
      list.items.push((bullet ?? numbered)![1]!);
    } else if (list && /^\s{2,}/.test(raw)) {
      list.items[list.items.length - 1] += ` ${line}`;
    } else {
      if (list) flush();
      paragraph.push(line);
    }
  }
  flush();
  return blocks;
}

export function parseInline(text: string): Inline[] {
  const parts: Inline[] = [];
  // _italic_ only between non-word characters, so snake_case or a file_name stays text.
  const pattern =
    /\*\*(.+?)\*\*|\*(.+?)\*|(?<![\p{L}\p{N}_])_([^_\s](?:.*?[^_\s])??)_(?![\p{L}\p{N}_])|`(.+?)`|\[(.+?)\]\((.+?)\)/gu;
  let last = 0;
  for (let match = pattern.exec(text); match; match = pattern.exec(text)) {
    if (match.index > last) parts.push({ kind: "text", text: text.slice(last, match.index) });
    if (match[1] !== undefined) parts.push({ kind: "strong", text: match[1] });
    else if (match[2] !== undefined) parts.push({ kind: "em", text: match[2] });
    else if (match[3] !== undefined) parts.push({ kind: "em", text: match[3] });
    else if (match[4] !== undefined) parts.push({ kind: "code", text: match[4] });
    else parts.push({ kind: "link", text: match[5]!, href: match[6]! });
    last = pattern.lastIndex;
  }
  if (last < text.length) parts.push({ kind: "text", text: text.slice(last) });
  return parts;
}

/** Every inline of a block (paragraph, list items, table cells). */
function inlinesOf(block: Block): Inline[] {
  switch (block.kind) {
    case "paragraph":
      return block.content;
    case "list":
      return block.items.flat();
    case "table":
      return [...block.header.flat(), ...block.rows.flat(2)];
    default:
      return [];
  }
}

/**
 * Bold and italic show their text as is: the marks inside them (a [link](/x), `code`) are parsed here only so the check
 * finds them, as the text the User would see.
 */
const nested = (part: Inline): Inline[] => (part.kind === "strong" || part.kind === "em" ? parseInline(part.text) : []);

/** Every link in a guide, for the Feature Guide check (inside bold or italic too). */
export function links(blocks: Block[]): string[] {
  return blocks
    .flatMap(inlinesOf)
    .flatMap((i) => [i, ...nested(i)])
    .flatMap((i) => (i.kind === "link" ? [i.href] : []));
}

/** Where a link may go: an app path, a #heading of the guide, or an https or mailto address. Others render as text. */
export const isSafeHref = (href: string) => /^(\/(?![/\\])|#|https:\/\/|mailto:)/.test(href);

/**
 * Markdown the renderer doesn't support, as the User would see it: markup left in the rendered text (table pipes,
 * unpaired * or _, backticks, raw HTML, [broken](links), deeper headings, quotes, fences) and links that render as text.
 * The Feature Guide check fails on any of them, so a guide never shows raw Markdown.
 */
export function unsupported(blocks: Block[]): string[] {
  const problems: string[] = [];
  const check = (text: string, inTable: boolean) => {
    const shown = text.length > 60 ? `${text.slice(0, 57)}...` : text;
    // In a table cell, a pipe is one the guide escaped on purpose (\|).
    if (!inTable && text.includes("|"))
      problems.push(`a table pipe (a table needs | at both ends of every row and a |---| row): "${shown}"`);
    if (/[*_]/.test(text)) problems.push(`an unpaired * or _ (bold is **text**, italic *text* or _text_): "${shown}"`);
    if (text.includes("`")) problems.push(`an unpaired backtick: "${shown}"`);
    if (/<\/?[a-z!]/i.test(text)) problems.push(`raw HTML (not rendered): "${shown}"`);
    if (/\]\(|\[[^\]]*\]\[/.test(text)) problems.push(`a link the renderer doesn't read ([text](/path)): "${shown}"`);
    if (/^(#|>|~~~|-{3,}$|={3,}$)/.test(text.trim()))
      problems.push(`a heading past ###, a quote, a fence or a rule (not supported): "${shown}"`);
  };
  for (const block of blocks) {
    if (block.kind === "heading") check(block.text, false);
    if (block.kind === "table" && block.extra.length)
      problems.push(`a table row with more cells than the header (not shown): "${block.extra.join(" | ")}"`);
    for (const part of inlinesOf(block)) {
      if (part.kind === "text") check(part.text, block.kind === "table");
      // Bold or italic shows its text as is: a mark inside it would show raw.
      else if ((part.kind === "strong" || part.kind === "em") && nested(part).some((i) => i.kind !== "text"))
        problems.push(`a mark inside bold or italic, shown raw: "${part.text}"`);
      else if (part.kind === "link" && !isSafeHref(part.href))
        problems.push(`a link to ${part.href}, which shows as text (only /paths, #headings, https: and mailto:)`);
    }
  }
  return problems;
}

/**
 * The blocks of one section: the heading with this anchor and what follows it, up to the next heading of the same or a
 * higher level (its subsections stay in). Empty when the guide has no such heading.
 */
export function section(blocks: Block[], id: string): Block[] {
  const start = blocks.findIndex((b) => b.kind === "heading" && b.id === id);
  if (start < 0) return [];
  const level = (blocks[start] as Extract<Block, { kind: "heading" }>).level;
  const end = blocks.findIndex((b, i) => i > start && b.kind === "heading" && b.level <= level);
  return blocks.slice(start, end < 0 ? undefined : end);
}
