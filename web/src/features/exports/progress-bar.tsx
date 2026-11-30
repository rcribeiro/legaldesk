/** A determinate progress bar (WAI-ARIA progressbar) with its text next to it. */
export function ProgressBar({ percent, label, text }: { percent: number; label: string; text?: string }) {
  return (
    <div className="flex min-w-40 flex-col gap-1">
      <div
        role="progressbar"
        aria-label={label}
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuenow={percent}
        aria-valuetext={text}
        className="h-2 w-full overflow-hidden rounded-full bg-muted"
      >
        <div className="h-full bg-primary transition-[width]" style={{ width: `${percent}%` }} />
      </div>
      {text && <span className="text-xs text-muted-foreground tabular-nums">{text}</span>}
    </div>
  );
}
