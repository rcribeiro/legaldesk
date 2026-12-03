import { createContext, useContext, useEffect } from "react";
import { useLocation, useNavigationType } from "react-router";

/** What a data page shares with its parts (data-page.tsx): the footer the pager goes to, the region that scrolls, its title. */
export type DataPageContext = {
  footer: HTMLElement | null;
  region: HTMLElement | null;
  setRegion: (element: HTMLElement | null) => void;
  /** The id of the page's heading, which names its scrolling region for screen readers. */
  labelledBy?: string;
};

export const DataPageContextValue = createContext<DataPageContext | null>(null);

/** The element that scrolls the data page (a grid virtualizes against it), or null outside a data page. */
export function useDataRegion(): HTMLElement | null {
  return useContext(DataPageContextValue)?.region ?? null;
}

/** The data page's heading id, to name its scrolling region (undefined outside a data page). */
export function useDataPageLabel(): string | undefined {
  return useContext(DataPageContextValue)?.labelledBy;
}

/** Scroll positions by history entry, as the shell keeps <main>'s: at most this many, the oldest dropped first. */
const MAX_POSITIONS = 50;
const positions = new Map<string, number>();

/**
 * Back to a data page returns its scrolling region to where the User was (the shell does it for <main>, which doesn't scroll
 * there); a new visit starts at the top. The list may still be loading, so it tries for a moment until it is tall enough.
 */
export function useRestoredScroll(element: HTMLElement | null) {
  const { key } = useLocation();
  const navigationType = useNavigationType();
  useEffect(() => {
    if (!element) return;
    const saved = navigationType === "POP" ? positions.get(key) : undefined;
    let timer: number | undefined;
    if (saved) {
      let tries = 0;
      const restore = () => {
        element.scrollTop = saved;
        if (element.scrollTop < saved && ++tries < 20) timer = window.setTimeout(restore, 50);
      };
      restore();
    }
    const save = () => {
      positions.delete(key);
      positions.set(key, element.scrollTop);
      if (positions.size > MAX_POSITIONS) positions.delete(positions.keys().next().value!);
    };
    element.addEventListener("scroll", save, { passive: true });
    return () => {
      window.clearTimeout(timer);
      element.removeEventListener("scroll", save);
    };
  }, [element, key, navigationType]);
}
