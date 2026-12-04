import assert from "node:assert/strict";
import { test } from "node:test";

import { seeThroughSurfaces } from "./floating-surfaces.mjs";

const bad = (code, file = "x.tsx") => assert.equal(seeThroughSurfaces(code, file).length, 1, code);
const ok = (code, file = "x.tsx") => assert.deepEqual(seeThroughSurfaces(code, file), [], code);

test("should fail: Radix Content surfaces with only z-*", () => {
  for (const c of ["Popover", "Dialog", "AlertDialog", "DropdownMenu", "Menu", "Select", "Tooltip", "HoverCard"]) {
    bad(`<${c}.Content sideOffset={4} className="z-50 rounded-md border bg-popover/90 p-3" />`);
    bad(
      `<${c}.Content onOpenAutoFocus={(e) => e.preventDefault()} className="z-50 rounded-md border p-3 shadow-[var(--x)]" />`,
    );
  }
  bad('<Radix.Content className={cn("z-50 bg-popover/90", className)} />');
  bad('<PopoverContent className="z-50 bg-[#00000080]" />');
});

test("should pass: opaque Radix Content surfaces", () => {
  ok(
    '<Popover.Content sideOffset={4} aria-label="x" className="z-50 rounded-md border bg-popover p-3 shadow-[var(--x)]" />',
  );
  ok('<Radix.Content className={cn("z-50 bg-popover", className)} />');
  ok('<Popover.Trigger className="z-50 bg-popover/90" />');
});

test("should fail: translucent token, transparent, opacity", () => {
  bad('<div className="fixed z-50 bg-popover/90 shadow-md" />');
  bad('<div className="absolute z-10 bg-transparent" />');
  bad('<div className="fixed z-50 bg-popover opacity-90" />');
});

test("should fail: z-only popover-like surfaces", () => {
  bad('<div role="menu" className="z-50 bg-popover/80 p-1" />');
  bad('<ul role="listbox" className={`z-20 bg-card/50`} />');
  bad('const x = cn("z-50 rounded border bg-background/95");', "components/ui/popover.tsx");
});

test("should fail: every string argument of cn/clsx and template literals", () => {
  bad('cn("fixed z-50 rounded border", open && "bg-popover/90", className)');
  bad("clsx('fixed z-50', cond ? 'bg-popover' : 'bg-card/70')");
  bad("<div className={`fixed z-50 ${a} bg-popover/90`} />");
});

test("should fail: arbitrary translucent backgrounds", () => {
  bad('<div className="fixed z-50 bg-[rgba(0,0,0,0.5)]" />');
  bad('<div className="fixed z-50 bg-[rgb(0_0_0_/_50%)]" />');
  bad('<div className="fixed z-50 bg-[#ffffff80]" />');
  bad('<div className="fixed z-50 bg-[#fff8]" />');
});

test("should fail: a floating surface with no background", () => {
  bad('<div className="fixed z-50 rounded border p-2 shadow-md" />');
  bad('<div role="listbox" className="z-50 p-1" />');
});

test("should pass: opaque surfaces", () => {
  ok('<div className="fixed z-50 bg-popover shadow-md" />');
  ok('<div className="fixed z-50 bg-[rgba(0,0,0,1)]" />');
  ok('<div className="fixed z-50 bg-[#ffffffff]" />');
  ok('<div role="menu" className="z-50 bg-popover p-1" />');
  ok('cn("fixed z-50 bg-popover", className)');
});

test("should pass: variant-prefixed opacity and the hidden state", () => {
  ok(
    '<div className="fixed z-50 bg-popover data-[state=closed]:opacity-0 disabled:opacity-50 group-hover:opacity-80" />',
  );
  ok('cn("fixed z-50 bg-popover shadow-md", !placed && "pointer-events-none opacity-0")');
});

test("should pass: not floating surfaces", () => {
  ok('<div className="relative z-10 bg-card/50" />');
  ok('<div className="absolute inset-0 bg-card/50" />');
  ok(
    '<div className="fixed z-[60] pointer-events-none rounded shadow-[0_0_0_9999px_color-mix(in_srgb,red_50%,transparent)]" />',
  );
});
