import { createContext, useContext } from "react";

/** What a data page shares with its parts (data-page.tsx): the footer the pager goes to and the region that scrolls. */
export type DataPageContext = {
  footer: HTMLElement | null;
  region: HTMLElement | null;
  setRegion: (element: HTMLElement | null) => void;
};

export const DataPageContextValue = createContext<DataPageContext | null>(null);

/** The element that scrolls the data page (a grid virtualizes against it), or null outside a data page. */
export function useDataRegion(): HTMLElement | null {
  return useContext(DataPageContextValue)?.region ?? null;
}
