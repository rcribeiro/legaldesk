// Opaque floating surfaces: finds menus, popovers and listboxes that would let the content under them show through.
// Used by check-contrast.mjs; cases in floating-surfaces.test.mjs.

const FLOAT_POSITION = /(?:^|\s)(?:fixed|absolute)(?=\s|$)/;
const Z_INDEX = /(?:^|\s)z-(?:\d+|\[\d+\])(?=\s|$)/;
const SHADOW = /(?:^|\s)shadow-(?:sm|md|lg|xl|2xl|\[[^\s]+\])(?=\s|$)/;
// A z-only surface counts when it says it is a menu, a listbox, a dialog or a tooltip, or lives in a popover-like component.
const POPOVER_ROLE = /role=\s*[{"']*\s*["']?(?:menu|listbox|dialog|tooltip|combobox)\b/;
const POPOVER_FILE = /(popover|dropdown|menu|select|combobox|tooltip|hover-card|command|context-menu)/i;

/** Every string literal inside a balanced `(...)` or `{...}` span starting at `open` (an index of the bracket). */
function span(text, open) {
  const pairs = { "(": ")", "{": "}" };
  const close = pairs[text[open]];
  let depth = 0;
  for (let i = open; i < text.length; i++) {
    const c = text[i];
    if (c === '"' || c === "'" || c === "`") {
      i = skipString(text, i);
      continue;
    }
    if (c === text[open]) depth++;
    else if (c === close && --depth === 0) return text.slice(open + 1, i);
  }
  return text.slice(open + 1);
}

function skipString(text, start) {
  const quote = text[start];
  for (let i = start + 1; i < text.length; i++) {
    if (text[i] === "\\") i++;
    else if (text[i] === quote) return i;
    else if (quote === "`" && text[i] === "$" && text[i + 1] === "{") {
      let depth = 0;
      for (i = i + 1; i < text.length; i++) {
        if (text[i] === "{") depth++;
        else if (text[i] === "}" && --depth === 0) break;
      }
    }
  }
  return text.length;
}

/** The string literals of an expression, template literals without their `${…}` parts, joined with spaces. */
function literals(expr) {
  const out = [];
  for (let i = 0; i < expr.length; i++) {
    const c = expr[i];
    if (c !== '"' && c !== "'" && c !== "`") continue;
    const end = skipString(expr, i);
    let body = expr.slice(i + 1, end);
    if (c === "`") body = body.replace(/\$\{(?:[^{}]|\{[^{}]*\})*\}/g, " ");
    // A hidden state (`!placed && "pointer-events-none opacity-0"`) is not the surface a User sees.
    if (!/pointer-events-none\b.*\bopacity-0\b|\bopacity-0\b.*pointer-events-none/.test(body)) out.push(body);
    i = end;
  }
  return out.join(" ");
}

/** The class strings a file declares: each `cn(...)`/`clsx(...)` call and each `className=` value, with its position. */
export function classLists(text) {
  const found = [];
  for (const m of text.matchAll(/(?<![\w.])(?:cn|clsx)\(/g)) {
    const open = m.index + m[0].length - 1;
    found.push({ at: m.index, classes: literals(span(text, open)) });
  }
  for (const m of text.matchAll(/className=(?=["'{`])/g)) {
    const start = m.index + m[0].length;
    const expr = text[start] === "{" ? span(text, start) : text.slice(start, skipString(text, start) + 1);
    // `className={cn(...)}` is read by the cn( pass above.
    if (/^\s*(?:cn|clsx)\(/.test(expr)) continue;
    found.push({ at: m.index, classes: literals(expr) });
  }
  return found;
}

function alphaOf(arbitrary) {
  const hex = /^#(?:[0-9a-f]{4}|[0-9a-f]{8})$/i.exec(arbitrary);
  if (hex) {
    const h = arbitrary.slice(1);
    const a = h.length === 4 ? h[3] + h[3] : h.slice(6);
    return parseInt(a, 16) / 255;
  }
  const fn = /^(?:rgba?|hsla?|oklch|oklab|lab|lch|hwb)\((.*)\)$/i.exec(arbitrary);
  if (!fn) return 1;
  const parts = fn[1].split(/[\s,/_]+/).filter(Boolean);
  const slash = /\/_?([\d.]+%?)/.exec(fn[1]);
  const raw = slash ? slash[1] : /^(?:rgba|hsla)$/i.test(arbitrary.slice(0, 4)) && parts.length === 4 ? parts[3] : null;
  if (raw === null || raw === undefined) return 1;
  return raw.endsWith("%") ? parseFloat(raw) / 100 : parseFloat(raw);
}

/** What makes the classes of a floating surface see-through, or "" when they do not (or when they are no floating surface). */
export function seeThroughReason(classes, context = "", file = "", content = false) {
  const floats = FLOAT_POSITION.test(` ${classes}`) && Z_INDEX.test(` ${classes}`);
  const popoverLike = Z_INDEX.test(` ${classes}`) && (content || POPOVER_ROLE.test(context) || POPOVER_FILE.test(file));
  if (!floats && !popoverLike) return "";
  // Variant-prefixed utilities (data-[state=closed]:opacity-0, disabled:opacity-50, group-hover:…) change state, not the surface.
  const tokens = classes.split(/\s+/).filter((t) => t && !/^[^[]*:/.test(t) && !/^[\w-]*\[[^\]]*\]:/.test(t));
  const base = tokens.filter((t) => !t.includes(":"));
  let backgrounds = 0;
  for (const t of base) {
    if (/^bg-\[color-mix/.test(t)) {
      backgrounds++;
      continue;
    }
    const arbitrary = /^bg-\[(?:color:)?(.+)\]$/.exec(t);
    if (arbitrary && /^(?:#|rgb|hsl|oklch|oklab|lab|lch|hwb)/i.test(arbitrary[1])) {
      backgrounds++;
      if (alphaOf(arbitrary[1]) < 1) return t;
      continue;
    }
    if (/^bg-(?:transparent)$/.test(t)) return t;
    if (/^bg-[a-z][a-z0-9-]*\/(?:\d+|\[[\d.]+\])$/.test(t)) return t;
    if (/^opacity-(?!100$)\d+$/.test(t)) return t;
    if (
      /^bg-(?!clip|origin|blend|repeat|no-repeat|fixed|local|scroll|cover|contain|auto|center|top|bottom|left|right|linear|radial|conic|gradient)[a-z]/.test(
        t,
      )
    ) {
      backgrounds++;
    }
  }
  // No background at all: only for what looks like a panel (a popover-like surface, or one with a shadow).
  if (backgrounds === 0 && !base.includes("pointer-events-none") && (popoverLike || SHADOW.test(` ${classes}`)))
    return "no bg-* class";
  return "";
}

/** Every see-through floating surface of a source file: `{ classes, reason }`. */
export function seeThroughSurfaces(text, file = "") {
  const out = [];
  for (const { at, classes } of classLists(text)) {
    const context = text.slice(Math.max(0, at - 250), at + 500);
    // A className on a Radix `<Popover.Content>`, `<Dialog.Content>`, `<DropdownMenu.Content>`, … is a floating panel.
    const tag = /<([\w.]+)[^<]*$/.exec(text.slice(Math.max(0, at - 1500), at + 1));
    const content =
      !!tag &&
      /\.Content$|^(?:Popover|Dialog|AlertDialog|DropdownMenu|Menu|Select|Tooltip|HoverCard)Content$/.test(tag[1]);
    const reason = seeThroughReason(classes, context, file, content);
    if (reason) out.push({ classes, reason });
  }
  return out;
}
