import { createContext, useContext } from "react";

export type Preferences = {
  values: Record<string, string>;
  /** True once the API answered (or failed): only then may "not set" be trusted, e.g. to start a Guided Tour. */
  loaded: boolean;
  /** Sets (or, with null, removes) a preference. The screen changes at once; the API call follows. */
  set: (name: string, value: string | null) => void;
};

export const PreferencesContext = createContext<Preferences>({ values: {}, loaded: false, set: () => {} });

export function usePreferences(): Preferences {
  return useContext(PreferencesContext);
}
