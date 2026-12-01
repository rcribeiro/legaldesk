import type { Locale } from "@/i18n/locale";

import type { Arrangement, DiscountKind, ItemKind } from "./api";
import { fromMonthInput, toMonthInput } from "./api";
import { formatDecimalInput, parseDecimalInput } from "./decimal-input";

/** A discount as the screen edits it (spec §3). */
export type DiscountRow = {
  key: string;
  id: string | null;
  label: string;
  kind: DiscountKind;
  value: string;
  appliesTo: ItemKind[];
  allMatters: boolean;
  matterIds: string[];
  base: "Gross" | "AfterAbove";
  fromMonth: string;
  toMonth: string;
  itemise: boolean;
};

export type PresentationRow = {
  mode: "EachMatter" | "AsOneMatter";
  matterId: string;
  title: string;
  showLineMatter: boolean;
};

export type MatterOption = { id: string; label: string };

export const discountRowsOf = (a: Arrangement, locale: Locale): DiscountRow[] =>
  a.discounts.map((d) => ({
    key: d.id,
    id: d.id,
    label: d.label,
    kind: d.kind,
    value: formatDecimalInput(d.value, locale),
    appliesTo: d.appliesTo,
    allMatters: !d.matterIds,
    matterIds: d.matterIds ?? [],
    base: d.base,
    fromMonth: toMonthInput(d.fromMonth),
    toMonth: toMonthInput(d.toMonth),
    itemise: d.itemise,
  }));

export const discountsBody = (rows: DiscountRow[], locale: Locale) =>
  rows.map((r) => ({
    id: r.id,
    label: r.label.trim(),
    kind: r.kind,
    value: parseDecimalInput(r.value, locale) ?? 0,
    appliesTo: r.appliesTo,
    matterIds: r.allMatters ? null : r.matterIds,
    base: r.base,
    fromMonth: fromMonthInput(r.fromMonth),
    toMonth: fromMonthInput(r.toMonth),
    itemise: r.itemise,
  }));

export const presentationOf = (a: Arrangement): PresentationRow => ({
  mode: a.presentation.mode,
  matterId: a.presentation.presentedAsMatterId ?? "",
  title: a.presentation.presentedAsTitle ?? "",
  showLineMatter: a.presentation.showLineMatter,
});

export const presentationBody = (p: PresentationRow) => ({
  mode: p.mode,
  presentedAsMatterId: p.mode === "AsOneMatter" && p.matterId ? p.matterId : null,
  presentedAsTitle: p.mode === "AsOneMatter" && !p.matterId ? p.title.trim() || null : null,
  showLineMatter: p.mode === "AsOneMatter" && p.showLineMatter,
});

/** The covered matters, once each, in matter number order. */
export const matterOptionsOf = (a: Arrangement | null): MatterOption[] => {
  const seen = new Map<string, MatterOption>();
  for (const c of a?.coverage ?? [])
    if (!seen.has(c.matterId))
      seen.set(c.matterId, { id: c.matterId, label: `${c.matterNumber ?? ""} ${c.matterTitle ?? ""}`.trim() });
  return [...seen.values()];
};

/** The discounts whose value isn't a number in the User's language, as the server names them (discounts[0].value). */
export const discountNumberErrors = (rows: DiscountRow[], locale: Locale): string[] =>
  rows.flatMap((r, i) => (Number.isNaN(parseDecimalInput(r.value, locale)) ? [`discounts[${i}].value`] : []));
