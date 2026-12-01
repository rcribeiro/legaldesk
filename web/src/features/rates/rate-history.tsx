import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type { RateChange } from "./api";
import { ratesMessages } from "./messages";

/**
 * The history of a Rate Table or of a Matter's rate terms: who changed what and when, each field as "before → after"
 * (ADR-0041 §8: every rate input is audited). Field keys are translated; values are shown as stored.
 */
export function RateHistory({ path, headingId, tour }: { path: string; headingId: string; tour?: string }) {
  const { m, format, dateTime } = useI18n(ratesMessages);
  const history = useApi<RateChange[]>(path);
  const field = (key: string) => {
    if (key.startsWith("rate.")) return format(m["field.rate"], { category: key.slice(5) });
    const k = `field.${key}` as keyof typeof m;
    return k in m ? m[k] : key;
  };
  return (
    <section className="flex flex-col gap-2" aria-labelledby={headingId} data-tour={tour}>
      <h2 id={headingId} className="text-base font-semibold">
        {m.history}
      </h2>
      {history.status === "ok" && history.data.length === 0 && (
        <p className="text-sm text-muted-foreground">{m.noHistory}</p>
      )}
      {history.status === "ok" && history.data.length > 0 && (
        <ol className="flex flex-col gap-2 text-sm">
          {history.data.map((h) => (
            <li key={h.id} className="rounded-sm border p-2">
              <p>
                <span className="font-semibold">{m[`change.${h.kind}`]}</span>
                {h.month && <span> · {h.month.slice(0, 7)}</span>}{" "}
                <span className="text-xs text-muted-foreground">
                  {format(m.changeBy, { who: h.changedBy, when: dateTime(h.changedAt) })}
                </span>
              </p>
              {h.detail && (
                <ul className="mt-1 text-xs text-muted-foreground">
                  {h.detail.split("\n").map((line, i) => {
                    const at = line.indexOf(": ");
                    return <li key={i}>{at > 0 ? `${field(line.slice(0, at))}: ${line.slice(at + 2)}` : line}</li>;
                  })}
                </ul>
              )}
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
