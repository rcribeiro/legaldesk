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

/**
 * Scrolls the data page's list back to its first row: a new page of the list starts at its top. A self-scrolling list goes to its
 * top; in a region with panels above the list (a Pre-bill's summary, the Timesheet's week), only as far up as the list's top, and
 * only when the User had scrolled past it. Outside a data page it does nothing (the shell's <main> scrolls those).
 */
export function useScrollDataToTop(): () => void {
  const footer = useContext(DataPageContextValue)?.footer ?? null;
  return () => {
    const page = footer?.closest("[data-page='data']");
    if (!page) return;
    for (const element of Array.from(page.querySelectorAll<HTMLElement>("[data-scroll='self']"))) element.scrollTop = 0;
    const region = page.querySelector<HTMLElement>("[data-testid='data-region']");
    if (!region) return;
    const list = region.querySelector<HTMLElement>("[data-scroll='page']");
    const above = list ? list.getBoundingClientRect().top - region.getBoundingClientRect().top : -region.scrollTop;
    if (above < 0) region.scrollTop += above;
  };
}
