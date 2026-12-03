/**
 * The small Markdown subset Feature Guides use (headings, paragraphs, lists, **bold**, *italic*, `code`, [links](/path)),
 * parsed into blocks the help panel renders as React elements (never as HTML). Pure, so the Feature Guide check uses it
 * to validate links and anchors.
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
  | { kind: "list"; ordered: boolean; items: Inline[][] };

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

  for (const raw of source.split(/\r?\n/)) {
    const line = raw.trim();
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
  const pattern = /\*\*(.+?)\*\*|\*(.+?)\*|`(.+?)`|\[(.+?)\]\((.+?)\)/g;
  let last = 0;
  for (let match = pattern.exec(text); match; match = pattern.exec(text)) {
    if (match.index > last) parts.push({ kind: "text", text: text.slice(last, match.index) });
    if (match[1] !== undefined) parts.push({ kind: "strong", text: match[1] });
    else if (match[2] !== undefined) parts.push({ kind: "em", text: match[2] });
    else if (match[3] !== undefined) parts.push({ kind: "code", text: match[3] });
    else parts.push({ kind: "link", text: match[4]!, href: match[5]! });
    last = pattern.lastIndex;
  }
  if (last < text.length) parts.push({ kind: "text", text: text.slice(last) });
  return parts;
}

/** Every link in a guide, for the Feature Guide check. */
export function links(blocks: Block[]): string[] {
  const inlines = blocks.flatMap((b) => (b.kind === "paragraph" ? b.content : b.kind === "list" ? b.items.flat() : []));
  return inlines.flatMap((i) => (i.kind === "link" ? [i.href] : []));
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
