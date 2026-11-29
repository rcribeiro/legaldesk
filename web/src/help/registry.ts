import type { Locale } from "@/i18n/locale";

import { bestRoute } from "./routes";
import type { FeatureTours, Tour } from "./types";

/**
 * Every Feature Guide, read from `features/<feature>/guide/` at build time: the docs come from the code's own folder,
 * so the help panel always shows the guide that shipped with the screen.
 */
const tourFiles = import.meta.glob<FeatureTours>("../features/*/guide/tour.json", { eager: true, import: "default" });
/** The guides' text loads only when the help panel opens; tours stay eager, since they start on a first visit. */
const docFiles = import.meta.glob<string>("../features/*/guide/*.md", { query: "?raw", import: "default" });

export type FeatureGuide = FeatureTours & { docs: Partial<Record<Locale, () => Promise<string>>> };

export const FEATURE_GUIDES: FeatureGuide[] = Object.values(tourFiles).map((tours) => ({
  ...tours,
  docs: Object.fromEntries(
    Object.entries(docFiles)
      .filter(([path]) => path.includes(`/features/${tours.feature}/guide/`))
      .map(([path, load]) => [path.slice(path.lastIndexOf("/") + 1, -3), load]),
  ),
}));

const ALL_PAGES = FEATURE_GUIDES.flatMap((g) => g.pages);

/** The Feature and page route a URL belongs to, and the tours of that page. */
export function guideFor(pathname: string): { guide: FeatureGuide; page: string; tours: Tour[] } | undefined {
  const page = bestRoute(ALL_PAGES, pathname);
  if (!page) return undefined;
  const guide = FEATURE_GUIDES.find((g) => g.pages.includes(page))!;
  return { guide, page, tours: guide.tours.filter((t) => t.routes.includes(page)) };
}
