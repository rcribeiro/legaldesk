import { useState } from "react";

import { Dialog } from "@/components/ui/dialog";
import { useI18n } from "@/i18n/i18n";

import type { CorrectionTrace } from "./api";
import { prebillMessages } from "./messages";

/**
 * "Memória da correção" (billing-methods-m3b.md §3.3, §3.9): a corrected line's summary (index, base × factor = corrected, in the fixed
 * fee's currency) as a button that opens the months and index values used, so the arithmetic can be checked by hand.
 */
export function CorrectionMemory({ correction, currency }: { correction: CorrectionTrace; currency: string }) {
  const { m, format, money, rate, monthYear } = useI18n(prebillMessages);
  const [open, setOpen] = useState(false);
  const amounts = {
    index: correction.index ?? "",
    base: money(correction.base, currency),
    factor: rate(correction.factor),
    corrected: money(correction.corrected, currency),
  };
  return (
    <>
      <button
        type="button"
        className="block max-w-full truncate text-left text-xs text-[var(--ds-foreground-brand)] hover:underline"
        data-testid="prebill-line-correction"
        data-tour="prebill-line-correction"
        aria-haspopup="dialog"
        onClick={(e) => {
          e.stopPropagation();
          setOpen(true);
        }}
      >
        {format(m.correctionLine, amounts)}
      </button>
      <Dialog open={open} onOpenChange={setOpen} title={m.correctionTitle} closeLabel={m.close}>
        <p className="text-sm">{format(m.correctionLine, amounts)}</p>
        {correction.kind === "conversionTable" ? (
          <p className="text-sm text-muted-foreground">
            {format(m.correctionByRate, {
              base: correction.rateAtBase === null ? "—" : rate(correction.rateAtBase),
              target: correction.rateAtTarget === null ? "—" : rate(correction.rateAtTarget),
            })}
          </p>
        ) : correction.months.length === 0 ? (
          <p className="text-sm text-muted-foreground">{m.correctionNoAnniversary}</p>
        ) : (
          <table className="w-full text-sm" data-testid="correction-months">
            <thead>
              <tr className="text-left text-xs text-muted-foreground">
                <th className="font-normal">{m.correctionMonth}</th>
                <th className="text-right font-normal">{m.correctionValue}</th>
              </tr>
            </thead>
            <tbody>
              {correction.months.map((x) => (
                <tr key={x.month}>
                  <td>{monthYear(x.month)}</td>
                  <td className="text-right tabular-nums">{rate(x.rate)}%</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        <p className="text-xs text-muted-foreground">{m.correctionHelp}</p>
      </Dialog>
    </>
  );
}
