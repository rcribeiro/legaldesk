import { createContext, useContext } from "react";

/**
 * The arrangement whose Payment Terms are being edited, so the due date example counts business days on its billing office's
 * calendar (GET /api/payment-terms/rules?arrangementId=, docs/specs/invoices.md §3.5). Null (a new arrangement, a Client's default
 * terms): the firm's calendar.
 */
export const PaymentTermsArrangement = createContext<string | null>(null);

export const usePaymentTermsArrangement = () => useContext(PaymentTermsArrangement);
