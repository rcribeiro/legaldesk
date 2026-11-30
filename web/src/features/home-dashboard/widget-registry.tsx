/**
 * How each Widget draws its data and what it is called (ADR-0040 §2: built-in Widgets have their text in defineMessages,
 * three languages). A Widget the browser doesn't know yet (a Custom Widget, slice 2) falls back to its visual's standard
 * shape. Widgets register here as their modules ship them.
 */
import type { ReactNode } from "react";

import { type BarData } from "@/components/charts/chart-data";
import { BarWidget, KpiTile, ListWidget, type ChartView } from "@/components/charts/visuals";
import { defineMessages, type Locale } from "@/i18n/locale";

import type { Visual } from "./api";

export type RenderArgs = {
  data: unknown;
  view: ChartView;
  title: string;
  locale: Locale;
  settings: Record<string, string>;
  count: (n: number) => string;
};

export type EmptyState = { message: string; action?: { label: string; to: string } };

export type WidgetRenderer = {
  title: Record<Locale, string>;
  description: Record<Locale, string>;
  /** Offers "Ver como tabela" (charts and progress). */
  hasTable: boolean;
  render: (args: RenderArgs) => ReactNode;
  /** The empty state when there is nothing to show, else null. */
  empty?: (args: RenderArgs) => EmptyState | null;
};

/** Settings every Widget may declare, with their labels. */
export const settingMessages = defineMessages({
  "pt-BR": { period: "Período", week: "Esta semana", month: "Este mês" },
  en: { period: "Period", week: "This week", month: "This month" },
  es: { period: "Período", week: "Esta semana", month: "Este mes" },
});

const genericMessages = defineMessages({
  "pt-BR": { items: "{count} itens", nothing: "Nada a mostrar por enquanto.", category: "Item" },
  en: { items: "{count} items", nothing: "Nothing to show yet.", category: "Item" },
  es: { items: "{count} ítems", nothing: "Nada que mostrar por ahora.", category: "Ítem" },
});

const RENDERERS: Record<string, WidgetRenderer> = {};

/** Adds built-in Widgets' renderers (called by each Widget module's file). */
export function registerWidgets(renderers: Record<string, WidgetRenderer>) {
  Object.assign(RENDERERS, renderers);
}

function generic(key: string, visual: Visual): WidgetRenderer {
  const name = { "pt-BR": key, en: key, es: key };
  const asBar = (data: unknown) => data as BarData;
  return {
    title: name,
    description: name,
    hasTable: visual === "bar" || visual === "stacked-bar" || visual === "line",
    render: ({ data, view, title, locale, count }) => {
      const bar = asBar(data);
      if (visual === "kpi") return <KpiTile value={bar.total} unit={bar.unit} />;
      if (visual === "list") {
        return (
          <ListWidget
            items={bar.categories.map((c) => ({ key: c.key, primary: c.label ?? c.key, link: c.link ?? undefined }))}
            more={0}
          />
        );
      }
      return (
        <BarWidget
          data={bar}
          view={view}
          title={title}
          categoryHeader={genericMessages[locale].category}
          countLabel={(n) => genericMessages[locale].items.replace("{count}", count(n))}
        />
      );
    },
    empty: ({ data, locale }) =>
      asBar(data)?.categories?.length ? null : { message: genericMessages[locale].nothing },
  };
}

export function rendererFor(key: string, visual: Visual): WidgetRenderer {
  return RENDERERS[key] ?? generic(key, visual);
}
