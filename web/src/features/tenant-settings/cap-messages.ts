import { defineMessages } from "@/i18n/locale";

/** Fee cap settings (docs/specs/billing-methods-m3.md §3.4). Wording per docs/terminology.md: Limite / Fee cap / Tope. */
export const capSettingsMessages = defineMessages({
  "pt-BR": {
    title: "Limites",
    billWhenExhausted: "Emitir pré-fatura com o limite esgotado",
    billWhenExhaustedHelp:
      'Numa regra por hora com limite geral já todo faturado, a pré-fatura sai zerada ("Excedente do limite do contrato" tira os honorários) e as horas ficam faturadas. Desmarcado, a regra fica com a pendência "Limite do contrato esgotado" e as horas continuam a faturar.',
    save: "Salvar limites",
    saved: "Configurações salvas.",
  },
  en: {
    title: "Fee caps",
    billWhenExhausted: "Generate pre-bills at a used-up cap",
    billWhenExhaustedHelp:
      'On a capped hourly arrangement whose overall cap is fully billed, the pre-bill comes out at zero ("Amount over the overall cap" takes off the fees) and the time becomes billed. Unticked, the arrangement gets the issue "Fee cap used up" and the time stays unbilled.',
    save: "Save fee cap settings",
    saved: "Settings saved.",
  },
  es: {
    title: "Topes",
    billWhenExhausted: "Emitir prefacturas con el tope agotado",
    billWhenExhaustedHelp:
      'En un acuerdo por hora con tope general ya facturado por completo, la prefactura sale en cero ("Excedente del tope del contrato" quita los honorarios) y las horas quedan facturadas. Desmarcado, el acuerdo queda con la pendiente "Tope del contrato agotado" y las horas siguen por facturar.',
    save: "Guardar topes",
    saved: "Configuración guardada.",
  },
});
