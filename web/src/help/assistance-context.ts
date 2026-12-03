import { createContext, useContext } from "react";

import type { FeatureGuide, guideFor } from "./registry";
import type { Localized, Tour } from "./types";

export type Assistance = {
  /** The page's guide and its tours (empty until they load). */
  current: (NonNullable<ReturnType<typeof guideFor>> & { tours: Tour[]; section?: Localized }) | undefined;
  helpOpen: boolean;
  setHelpOpen: (open: boolean) => void;
  playTour: (guide: FeatureGuide, tour: Tour) => void;
  /** Whether tours start by themselves on a first visit (the User Preference `tours.auto`). */
  autoTours: boolean;
  setAutoTours: (on: boolean) => void;
  resetTours: () => void;
};

export const AssistanceContext = createContext<Assistance | null>(null);

export function useAssistance(): Assistance {
  const context = useContext(AssistanceContext);
  if (!context) throw new Error("useAssistance must be used inside AssistanceProvider");
  return context;
}
