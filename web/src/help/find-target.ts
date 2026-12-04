/** The first element for a step's selector that is on screen (an off-canvas menu or a hidden tab doesn't count). */
export function findTarget(selector: string): HTMLElement | null {
  for (const element of document.querySelectorAll<HTMLElement>(selector)) {
    const rect = element.getBoundingClientRect();
    if (rect.width === 0 && rect.height === 0) continue;
    if (rect.right <= 0 || rect.left >= window.innerWidth) continue;
    if (getComputedStyle(element).visibility === "hidden") continue;
    return element;
  }
  return null;
}

/** Whether any step of a tour finds its anchor on screen now: a tour with none (a page the User can't use) is not offered. */
export function playableTour(steps: readonly { target: string }[]): boolean {
  return steps.some((s) => findTarget(s.target));
}
