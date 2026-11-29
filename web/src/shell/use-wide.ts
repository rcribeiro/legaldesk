import { useSyncExternalStore } from "react";

const QUERY = "(min-width: 48rem)"; // Tailwind's md: the menu is a drawer below it

/** True on wide screens, where the menu is part of the layout (full or icon rail); false where it is a drawer. */
export function useWide(): boolean {
  return useSyncExternalStore(
    (onChange) => {
      const media = window.matchMedia(QUERY);
      media.addEventListener("change", onChange);
      return () => media.removeEventListener("change", onChange);
    },
    () => window.matchMedia(QUERY).matches,
    () => true,
  );
}
