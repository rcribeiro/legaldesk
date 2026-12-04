import { Checkbox } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";

import { EMPTY_TERMS, type PaymentTerms } from "./payment-terms";
import { PaymentTermsOffice } from "./payment-terms-calendar";
import { PaymentTermsEditor } from "./payment-terms-editor";
import { paymentTermsMessages } from "./payment-terms-messages";

/** A Payor's own Payment Terms (docs/specs/invoices.md §3.5): off uses the arrangement's. */
export function PayorPaymentTerms({
  index,
  value,
  onChange,
  officeId,
}: {
  index: number;
  /** The Payor's own billing office (null: the arrangement's), whose calendar the due date example uses. */
  officeId: string | null;
  value: PaymentTerms | null;
  onChange: (terms: PaymentTerms | null) => void;
}) {
  const { m } = useI18n(paymentTermsMessages);
  return (
    <div className="flex flex-col gap-2" data-tour={index === 0 ? "payor-payment-terms" : undefined}>
      <label className="flex items-center gap-2 text-xs font-semibold">
        <Checkbox checked={value !== null} onChange={(e) => onChange(e.target.checked ? { ...EMPTY_TERMS } : null)} />
        {m.title}
      </label>
      {value === null ? (
        <p className="text-xs text-muted-foreground">{m.payorHelp}</p>
      ) : (
        <PaymentTermsOffice.Provider value={officeId}>
          <PaymentTermsEditor id={`payor-${index}-payment-terms`} value={value} onChange={onChange} />
        </PaymentTermsOffice.Provider>
      )}
    </div>
  );
}
