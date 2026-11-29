import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { useLocation } from "react-router";

import { usePreferences } from "@/shell/preferences-context";

import { AssistanceContext, type Assistance } from "./assistance-context";
import { findTarget } from "./find-target";
import { HelpPanel } from "./help-panel";
import { FEATURE_GUIDES, guideFor, type FeatureGuide } from "./registry";
import { TourRunner } from "./tour-runner";
import { AUTO_TOURS_PREFERENCE, tourPreference, type Tour } from "./types";

/**
 * Assisted first use (ADR-0013, glossary "Guided Tour"): the first time a User opens a page, its Guided Tour starts by
 * itself; the help panel replays it and shows the page's Feature Guide and field help. Which tours a User has seen is a
 * User preference on the server, so it follows them across browsers.
 *
 * The User Preference `tours.auto` = "off" ("Não iniciar tours automaticamente" in the help panel) stops tours starting
 * by themselves; the help button still plays them. End-to-end tests set it for the demo Users.
 */
export function AssistanceProvider({ children }: { children: ReactNode }) {
  const { pathname } = useLocation();
  const preferences = usePreferences();
  const [helpOpen, setHelpOpen] = useState(false);
  const [started, setStarted] = useState<{ guide: FeatureGuide; tour: Tour; path: string; auto: boolean } | null>(null);
  const autoTours = preferences.values[AUTO_TOURS_PREFERENCE] !== "off";
  const current = useMemo(() => guideFor(pathname), [pathname]);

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
      if (unseen.steps.some((s) => findTarget(s.target))) {
        window.clearInterval(timer);
        setActive({ guide: current.guide, tour: unseen, auto: true });
      } else if (tries > 40) {
        window.clearInterval(timer);
      }
    }, 150);
    return () => window.clearInterval(timer);
  }, [current, unseen, preferences.loaded, active, helpOpen, autoTours, setActive]);

  const finish = useCallback(
    (outcome: "done" | "skipped") => {
      if (active) preferences.set(tourPreference(active.guide.feature, active.tour.id), outcome);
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
        // Let the panel close before measuring the page.
        window.setTimeout(() => setActive({ guide, tour }), 50);
      },
      autoTours,
      setAutoTours: (on) => preferences.set(AUTO_TOURS_PREFERENCE, on ? null : "off"),
      resetTours: () => {
        for (const guide of FEATURE_GUIDES) {
          for (const tour of guide.tours) {
            const name = tourPreference(guide.feature, tour.id);
            if (preferences.values[name]) preferences.set(name, null);
          }
        }
      },
    }),
    [current, helpOpen, autoTours, preferences, setActive],
  );

  return (
    <AssistanceContext.Provider value={context}>
      {children}
      <HelpPanel />
      {active && (
        <TourRunner
          key={`${active.guide.feature}.${active.tour.id}`}
          steps={active.tour.steps}
          autoStarted={active.auto}
          onClose={finish}
        />
      )}
    </AssistanceContext.Provider>
  );
}
