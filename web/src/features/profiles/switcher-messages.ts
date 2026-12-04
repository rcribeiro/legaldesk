import { defineMessages } from "@/i18n/locale";

/**
 * The profile switcher's own text (top right of every page), apart from the Profiles screens' messages so the shell's
 * entry bundle carries only these few lines (web/scripts/check-bundle-budget.mjs).
 */
export const profileSwitcherMessages = defineMessages({
  "pt-BR": {
    actingAs: "Perfil ativo",
    switchProfile: "Trocar de perfil",
    switchedTo: "Agora você atua como {name}.",
    switchFailed: "Não foi possível trocar de perfil. Tente de novo.",
    defaultProfileNote: "Você ainda não tem perfil: atua com o perfil padrão.",
    onlyProfileNote: "Este é o seu único perfil.",
    manageProfiles: "Gerenciar perfis",
    noAccess: "Sem perfil",
  },
  en: {
    actingAs: "Acting as",
    switchProfile: "Switch role",
    switchedTo: "You're now acting as {name}.",
    switchFailed: "Couldn't switch roles. Try again.",
    defaultProfileNote: "You don't have a role yet: you act as the default role.",
    onlyProfileNote: "This is your only role.",
    manageProfiles: "Manage roles",
    noAccess: "No role",
  },
  es: {
    actingAs: "Perfil activo",
    switchProfile: "Cambiar de perfil",
    switchedTo: "Ahora actúas como {name}.",
    switchFailed: "No se pudo cambiar de perfil. Inténtalo de nuevo.",
    defaultProfileNote: "Todavía no tienes perfil: actúas con el perfil predeterminado.",
    onlyProfileNote: "Este es tu único perfil.",
    manageProfiles: "Gestionar perfiles",
    noAccess: "Sin perfil",
  },
});
