import { defineMessages } from "@/i18n/locale";

/** Why an action is disabled when the Active Profile doesn't grant it (ADR-0036; disabled actions say why). */
export const accessMessages = defineMessages({
  "pt-BR": {
    notPermitted: "Seu perfil ativo não permite",
    notPermittedLong:
      "Seu perfil ativo não permite esta ação. Troque de perfil no canto superior direito ou fale com o administrador.",
  },
  en: {
    notPermitted: "Your active role doesn't allow this",
    notPermittedLong: "Your active role doesn't allow this. Switch roles at the top right or ask your administrator.",
  },
  es: {
    notPermitted: "Tu perfil activo no lo permite",
    notPermittedLong:
      "Tu perfil activo no permite esta acción. Cambia de perfil arriba a la derecha o habla con el administrador.",
  },
});
