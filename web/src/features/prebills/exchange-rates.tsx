import { useI18n } from "@/i18n/i18n";

import { previousDay, type PrebillExchangeRate } from "./api";
import { prebillMessages } from "./messages";
import { useGet } from "./use-get";

/**
 * "Câmbio da pré-fatura" (billing-methods-m3b.md §3.4, §3.9): the Exchange Rates the Pre-bill used, frozen when it was generated, with
 * their day and source. Nothing when the Pre-bill is in one currency. Rates are not amounts: every User who sees the Pre-bill sees them.
 */
export function ExchangeRatesPanel({ prebillId }: { prebillId: string }) {
  const { m, format, date } = useI18n(prebillMessages);
  const result = useGet<PrebillExchangeRate[]>(`/api/prebills/${prebillId}/exchange-rates`);
  if (result.status !== "ok" || result.data.length === 0) return null;
  const rate = (value: number) => new Intl.NumberFormat(undefined, { maximumFractionDigits: 10 }).format(value);
  return (
    <section
      aria-labelledby="prebill-exchange-rates"
      className="min-w-64 rounded-sm border p-3 text-sm"
      data-tour="prebill-exchange-rates"
      data-testid="prebill-exchange-rates"
    >
      <h2 id="prebill-exchange-rates" className="text-xs font-semibold text-muted-foreground uppercase">
        {m.exchangeRatesTitle}
      </h2>
      <ul className="mt-1 flex flex-col gap-0.5">
        {result.data.map((r) => (
          <li key={`${r.from}-${r.to}`}>
            <span className="tabular-nums">
              {format(m.exchangeRateLine, { from: r.from, to: r.to, rate: rate(r.rate) })}
            </span>
            <span className="block text-xs text-muted-foreground">
              {format(m.exchangeRateOf, { date: date(r.rateDate), source: m[`exchangeRateSource.${r.source}`] })}
              {r.lookbackDays > 0 &&
                ` · ${format(m.exchangeRateLookback, { wanted: date(previousDay(r.referenceDate)) })}`}
              {r.inverted && ` · ${m.exchangeRateInverted}`}
            </span>
          </li>
        ))}
      </ul>
      <p className="mt-1 text-xs text-muted-foreground">{m.exchangeRatesHelp}</p>
    </section>
  );
}
