import { useEffect, useRef } from "react";

import { cn } from "@/lib/utils";

/**
 * The result banner of a save or an action ("Regra salva.", an error): an error is an alert, anything else a status, both
 * announced by screen readers. When it appears or its text changes while it is off-screen (the User saved at the bottom of a
 * long editor), it scrolls into view and takes the focus, so sighted and keyboard Users see the outcome where it is written
 * (WCAG 2.2 SC 3.3.1, 4.1.3); the scroll is instant when the User prefers reduced motion.
 */
export function Banner({ error, className, children }: { error: boolean; className?: string; children: string }) {
  const ref = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    const el = ref.current;
    if (!el) return;
    const box = el.getBoundingClientRect();
    if (box.top >= 0 && box.bottom <= window.innerHeight) return;
    const reduce = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches ?? false;
    el.scrollIntoView({ block: "center", behavior: reduce ? "auto" : "smooth" });
    el.focus({ preventScroll: true });
  }, [children, error]);

  return (
    <p
      ref={ref}
      tabIndex={-1}
      role={error ? "alert" : "status"}
      data-testid="result-banner"
      className={cn(error ? "text-destructive" : "text-success", "outline-none", className)}
    >
      {children}
    </p>
  );
}
