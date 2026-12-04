import type { Locale } from "@/i18n/locale";

/**
 * A Feature's `guide/tour.json` (ADR-0013): the page routes the Feature owns (as App.tsx declares them) and the Guided
 * Tours of those pages. Each step points at a `data-tour` anchor in the Feature's code; scripts/check-feature-guides.mjs
 * fails the build when an anchor, route or guide link goes missing.
 */
export type Localized = Record<Locale, string>;

export type TourStep = {
  target: string;
  title: Localized;
  body: Localized;
  /** Shown only when the page is in a state that has it (e.g. a form opened by a button, data that may not exist). */
  optional?: boolean;
  /** Expected only on these of the tour's routes (e.g. a status button on an existing record, not on "new"). */
  only?: string[];
};

export type Tour = {
  /** Unique within the Feature; the User's progress is stored as `tour.<feature>.<id>`. */
  id: string;
  /** The page routes where this tour starts by itself on the User's first visit. */
  routes: string[];
  steps: TourStep[];
};

export type FeatureTours = {
  feature: string;
  pages: string[];
  tours: Tour[];
  /**
   * The guide section about each page, by the heading's anchor in each language ("gerar-pre-faturas"): the help panel shows
   * it first, so a long guide opens at what the User is looking at. A page without one shows the whole guide.
   */
  sections?: Record<string, Localized>;
};

/** The preference that records a User finished or skipped a tour. */
export const tourPreference = (feature: string, tour: string) => `tour.${feature}.${tour}`;

/** "off" stops Guided Tours starting by themselves for this User. */
export const AUTO_TOURS_PREFERENCE = "tours.auto";

/**
 * "off" turns one-key shortcuts off for this User (docs/specs/prebill-review-ux-v2.md §13.1, WCAG 2.1.4): keys without Ctrl, Alt
 * or Meta, which otherwise act only while focus is in a workspace (its grid or list). On unless "off".
 */
export const SINGLE_KEY_PREFERENCE = "shortcuts.single-key";
