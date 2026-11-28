import { useCallback, useEffect, useSyncExternalStore } from "react";

/**
 * Theme preference: "system" (default) follows the operating system and updates live when it changes;
 * "light" and "dark" are explicit choices remembered in this browser. public/theme-init.js applies it
 * before first paint. Later this becomes a User preference stored by the API (same three values).
 */
export type ThemeChoice = "system" | "light" | "dark";

const STORAGE_KEY = "legaldesk.theme";
const darkQuery = () => window.matchMedia("(prefers-color-scheme: dark)");
const listeners = new Set<() => void>();

function readChoice(): ThemeChoice {
  try {
    const value = localStorage.getItem(STORAGE_KEY);
    return value === "light" || value === "dark" ? value : "system";
  } catch {
    return "system";
  }
}

function apply(choice: ThemeChoice) {
  const dark = choice === "dark" || (choice === "system" && darkQuery().matches);
  document.documentElement.classList.toggle("dark", dark);
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function useTheme() {
  const choice = useSyncExternalStore(subscribe, readChoice, () => "system" as const);

  useEffect(() => {
    apply(choice);
    if (choice !== "system") return;
    const query = darkQuery();
    const onChange = () => apply("system");
    query.addEventListener("change", onChange);
    return () => query.removeEventListener("change", onChange);
  }, [choice]);

  const setChoice = useCallback((next: ThemeChoice) => {
    try {
      if (next === "system") localStorage.removeItem(STORAGE_KEY);
      else localStorage.setItem(STORAGE_KEY, next);
    } catch {
      // storage blocked: the choice lasts until the page reloads
    }
    apply(next);
    listeners.forEach((listener) => listener());
  }, []);

  return { choice, setChoice };
}
