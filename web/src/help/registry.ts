import type { Locale } from "@/i18n/locale";

import { bestRoute } from "./routes";
import { PAGES } from "@/routes";

import type { FeatureTours, Localized, Tour } from "./types";

/**
 * Every Feature Guide, read from `features/<feature>/guide/` at build time: the docs come from the code's own folder,
 * so the help panel always shows the guide that shipped with the screen. Which guide a page belongs to comes from the
 * route table (a page is its module's Feature's, checked by scripts/check-feature-guides.mjs), so the entry bundle holds
 * no guide content: each guide's tours and text load with the page that needs them.
 */
const tourFiles = import.meta.glob<FeatureTours>("../features/*/guide/tour.json", { import: "default" });
const docFiles = import.meta.glob<string>("../features/*/guide/*.md", { query: "?raw", import: "default" });

export type FeatureGuide = {
  feature: string;
  pages: string[];
  /** The guide's Guided Tours, loaded on demand. */
  loadTours: () => Promise<Tour[]>;
  /** The guide section about each page (tour.json "sections"), loaded with the tours. */
  loadSections: () => Promise<NonNullable<FeatureTours["sections"]>>;
  docs: Partial<Record<Locale, () => Promise<string>>>;
};

const featureOf = (module: string) => module.split("/")[1]!;

export const FEATURE_GUIDES: FeatureGuide[] = [...new Set(Object.values(PAGES).map(featureOf))].map((feature) => {
  const load = tourFiles[`../features/${feature}/guide/tour.json`];
  return {
    feature,
    pages: Object.entries(PAGES)
      .filter(([, module]) => featureOf(module) === feature)
      .map(([page]) => page),
    loadTours: async () => (load ? (await load()).tours : []),
    loadSections: async () => (load ? ((await load()).sections ?? {}) : {}),
    docs: Object.fromEntries(
      Object.entries(docFiles)
        .filter(([doc]) => doc.includes(`/features/${feature}/guide/`))
        .map(([doc, loadDoc]) => [doc.slice(doc.lastIndexOf("/") + 1, -3), loadDoc]),
    ),
  };
});

const ALL_PAGES = FEATURE_GUIDES.flatMap((g) => g.pages);

/** The Feature and page route a URL belongs to; its tours come with {@link toursFor}. */
export function guideFor(pathname: string): { guide: FeatureGuide; page: string } | undefined {
  const page = bestRoute(ALL_PAGES, pathname);
  if (!page) return undefined;
  const guide = FEATURE_GUIDES.find((g) => g.pages.includes(page))!;
  return { guide, page };
}

/** The tours of a guide's page. */
export async function toursFor(guide: FeatureGuide, page: string): Promise<Tour[]> {
  return (await guide.loadTours()).filter((t) => t.routes.includes(page));
}

/** The heading anchors, by language, of the guide section about a page (none: the panel shows the whole guide). */
export async function sectionFor(guide: FeatureGuide, page: string): Promise<Localized | undefined> {
  return (await guide.loadSections())[page];
}
