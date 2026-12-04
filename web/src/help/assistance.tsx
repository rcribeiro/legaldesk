import { lazy, Suspense, useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { useLocation } from "react-router";

import { usePreferences } from "@/shell/preferences-context";

import { AssistanceContext, type Assistance } from "./assistance-context";
import { playableTour } from "./find-target";
import { guideFor, sectionFor, toursFor, type FeatureGuide } from "./registry";
import { AUTO_TOURS_PREFERENCE, tourPreference, type Localized, type Tour } from "./types";

/**
 * Assisted first use (ADR-0013, glossary "Guided Tour"): the first time a User opens a page, its Guided Tour starts by
 * itself; the help panel replays it and shows the page's Feature Guide and field help. Which tours a User has seen is a
 * User preference on the server, so it follows them across browsers.
 *
 * The User Preference `tours.auto` = "off" ("Não iniciar tours automaticamente" in the help panel) stops tours starting
 * by themselves; the help button still plays them. End-to-end tests set it for the demo Users.
 */
// The help panel (and its guide renderer) loads the first time a User opens it: it is not on the way to any page.
const HelpPanel = lazy(() => import("./help-panel").then((m) => ({ default: m.HelpPanel })));
// The tour runner loads when a tour starts.
const TourRunner = lazy(() => import("./tour-runner").then((m) => ({ default: m.TourRunner })));

export function AssistanceProvider({ children }: { children: ReactNode }) {
  const { pathname } = useLocation();
  const preferences = usePreferences();
  const [helpOpen, setHelpOpen] = useState(false);
  // Once opened, the panel stays mounted (closed), so it reopens at once and its closing animation plays.
  const [panelLoaded, setPanelLoaded] = useState(false);
  if (helpOpen && !panelLoaded) setPanelLoaded(true);
  const [started, setStarted] = useState<{ guide: FeatureGuide; tour: Tour; path: string; auto: boolean } | null>(null);
  const autoTours = preferences.values[AUTO_TOURS_PREFERENCE] !== "off";
  const found = useMemo(() => guideFor(pathname), [pathname]);
  // The page's tours load with it (they are kept out of the entry bundle).
  const [loaded, setLoaded] = useState<{ page: string; tours: Tour[]; section?: Localized } | null>(null);
  useEffect(() => {
    if (!found) return;
    let live = true;
    void Promise.all([toursFor(found.guide, found.page), sectionFor(found.guide, found.page)]).then(
      ([tours, section]) => live && setLoaded({ page: found.page, tours, section }),
    );
    return () => {
      live = false;
    };
  }, [found]);
  const current = useMemo(
    () =>
      found &&
      (loaded?.page === found.page
        ? { ...found, tours: loaded.tours, section: loaded.section }
        : { ...found, tours: [] }),
    [found, loaded],
  );

  // Leaving the page ends its tour (without recording it, so it is offered again next time).
  const active = started?.path === pathname ? started : null;
  const setActive = useCallback(
    (tour: { guide: FeatureGuide; tour: Tour; auto?: boolean } | null) =>
      setStarted(tour && { ...tour, auto: !!tour.auto, path: window.location.pathname }),
    [],
  );

  // First visit: wait until the page has drawn the tour's first anchor, then start it.
  const unseen = current?.tours.find((t) => !preferences.values[tourPreference(current.guide.feature, t.id)]);
  useEffect(() => {
    if (!current || !unseen || !preferences.loaded || active || helpOpen || !autoTours) return;
    let tries = 0;
    const timer = window.setInterval(() => {
      tries++;
      if (playableTour(unseen.steps)) {
        window.clearInterval(timer);
        setActive({ guide: current.guide, tour: unseen, auto: true });
      } else if (tries > 40) {
        window.clearInterval(timer);
      }
    }, 150);
    return () => window.clearInterval(timer);
  }, [current, unseen, preferences.loaded, active, helpOpen, autoTours, setActive]);

  const finish = useCallback(
    (outcome: "done" | "skipped" | "unplayable") => {
      if (active && outcome !== "unplayable")
        preferences.set(tourPreference(active.guide.feature, active.tour.id), outcome);
      setActive(null);
    },
    [active, preferences, setActive],
  );

  const context = useMemo<Assistance>(
    () => ({
      current,
      helpOpen,
      setHelpOpen,
      playTour: (guide, tour) => {
        setHelpOpen(false);
        // Let the panel close before measuring the page; a tour with nothing on screen doesn't start (the panel says why).
        window.setTimeout(() => playableTour(tour.steps) && setActive({ guide, tour }), 50);
      },
      autoTours,
      setAutoTours: (on) => preferences.set(AUTO_TOURS_PREFERENCE, on ? null : "off"),
      resetTours: () => {
        // Every tour's progress (tour.<feature>.<id>), without loading every guide's tours.
        for (const name of Object.keys(preferences.values)) {
          if (name.startsWith("tour.") && preferences.values[name]) preferences.set(name, null);
        }
      },
    }),
    [current, helpOpen, autoTours, preferences, setActive],
  );

  return (
    <AssistanceContext.Provider value={context}>
      {children}
      {(helpOpen || panelLoaded) && (
        <Suspense fallback={null}>
          <HelpPanel />
        </Suspense>
      )}
      <Suspense fallback={null}>
        {active && (
          <TourRunner
            key={`${active.guide.feature}.${active.tour.id}`}
            steps={active.tour.steps}
            autoStarted={active.auto}
            onClose={finish}
          />
        )}
      </Suspense>
    </AssistanceContext.Provider>
  );
}
