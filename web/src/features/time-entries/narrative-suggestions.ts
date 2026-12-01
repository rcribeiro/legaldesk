import { useState } from "react";

import { useApi } from "@/useApi";

import { matching } from "./narrative-match";

/** What /api/time-entries/narrative-suggestions answers (docs/specs/timesheet-productivity.md §3.5). */
export type NarrativeSuggestions = { items: string[]; defaultNarrative: string | null };

/**
 * The Narrative field's suggestion: the Professional's own recent narratives on the Matter (read once per Matter), the best one
 * completing the typed text, Tab to accept; Alt+↓ goes to the next; Esc hides them until the text changes.
 */
export function useNarrativeSuggestion(professionalId: string, matterId: string | undefined, typed: string) {
  const path =
    professionalId && matterId
      ? `/api/time-entries/narrative-suggestions?professionalId=${professionalId}&matterId=${matterId}`
      : null;
  const result = useApi<NarrativeSuggestions>(path);
  const [skip, setSkip] = useState({ typed: "", index: 0, hidden: false });
  const items = result.status === "ok" && path ? result.data.items : [];
  const options = matching(items, typed);
  const state = skip.typed === typed ? skip : { typed, index: 0, hidden: false };
  const suggestion = state.hidden || options.length === 0 ? null : options[state.index % options.length]!;
  return {
    suggestion,
    next: () => setSkip({ ...state, index: state.index + 1 }),
    dismiss: () => setSkip({ ...state, hidden: true }),
  };
}
