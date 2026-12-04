import { defineMessages } from "@/i18n/locale";

/**
 * Why the help panel can't play a page's Guided Tour, by what the page shows: the help panel's own text, kept out of the
 * entry bundle with the panel (helpMessages is in it, for the header button).
 */
export const tourUnavailableMessages = defineMessages({
  "pt-BR": {
    forbidden: "O tour não está disponível: ele aponta o que está na tela, e o seu perfil ativo não abre esta página.",
    "no-professional":
      "O tour não está disponível: ele aponta o que está na tela, e esta página só se abre para quem tem cadastro de profissional.",
    failed: "O tour não está disponível: a página não pôde ser carregada. Tente abri-la de novo.",
    "not-found": "O tour não está disponível: não há página neste endereço.",
    loading: "O tour fica disponível quando a página terminar de carregar o que ele mostra.",
  },
  en: {
    forbidden: "The tour isn't available: it points at what is on screen, and your active role can't open this page.",
    "no-professional":
      "The tour isn't available: it points at what is on screen, and this page opens only for people with a timekeeper record.",
    failed: "The tour isn't available: the page couldn't be loaded. Try opening it again.",
    "not-found": "The tour isn't available: there is no page at this address.",
    loading: "The tour becomes available once the page has finished loading what it shows.",
  },
  es: {
    forbidden:
      "El recorrido no está disponible: señala lo que está en pantalla, y tu perfil activo no abre esta página.",
    "no-professional":
      "El recorrido no está disponible: señala lo que está en pantalla, y esta página solo se abre para quien tiene registro de profesional.",
    failed: "El recorrido no está disponible: no se pudo cargar la página. Intenta abrirla de nuevo.",
    "not-found": "El recorrido no está disponible: no hay ninguna página en esta dirección.",
    loading: "El recorrido estará disponible cuando la página termine de cargar lo que muestra.",
  },
});

export type TourUnavailableReason = keyof (typeof tourUnavailableMessages)["pt-BR"];

/** Why no tour can play now: the reason the page states (PageUnavailable's data-reason), or that it is still loading. */
export function tourUnavailableReason(root: ParentNode = document): TourUnavailableReason {
  const reason = root.querySelector<HTMLElement>("main [data-testid='page-unavailable']")?.dataset.reason;
  return reason === "forbidden" || reason === "no-professional" || reason === "failed" || reason === "not-found"
    ? reason
    : "loading";
}
