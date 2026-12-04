import { useState } from "react";
import { Link } from "react-router";

import { useAccess, type Permission } from "@/auth/access";
import { EmptyState } from "@/components/list/list-controls";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { profileMessages } from "@/features/profiles/messages";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

const messages = defineMessages({
  "pt-BR": {
    forbiddenTitle: "Sem acesso",
    forbiddenBody: "O seu perfil ativo ({profile}) não abre esta página. Ela precisa de uma destas permissões:",
    forbiddenBodyNoProfile: "O seu perfil não abre esta página. Ela precisa de uma destas permissões:",
    forbiddenNext:
      "Se você tem outro perfil com ela, troque de perfil no canto superior direito. Se não, peça a um administrador do escritório que a inclua em um dos seus perfis (Administração › Perfis).",
    notFoundTitle: "Página não encontrada",
    notFoundBody: "Não há nada neste endereço. Confira o link ou volte ao início e escolha a página no menu.",
    noProfessionalTitle: "Você ainda não é um profissional",
    noProfessionalBody:
      "Esta página é de quem lança horas, e você não tem um cadastro de profissional. Peça a um administrador que crie o seu em Tempo › Profissionais; depois ela abre normalmente.",
    failedTitle: "Não foi possível abrir",
    failedBody: "A página não pôde ser carregada agora. Tente de novo em instantes.",
    home: "Voltar ao início",
    switchIntro: "Se um dos seus outros perfis tem esta permissão, troque para ele aqui; a página abre se ele a tiver:",
    switchTo: "Trocar para {name}",
    switchFailed: "Não foi possível trocar de perfil. Tente de novo.",
    stillForbidden: "O perfil {name} também não abre esta página.",
  },
  en: {
    forbiddenTitle: "No access",
    forbiddenBody: "Your active role ({profile}) can't open this page. It needs one of these permissions:",
    forbiddenBodyNoProfile: "Your role can't open this page. It needs one of these permissions:",
    forbiddenNext:
      "If another of your roles has it, switch roles at the top right. If not, ask a firm administrator to add it to one of your roles (Administration › Roles).",
    notFoundTitle: "Page not found",
    notFoundBody: "There is nothing at this address. Check the link, or go back home and pick the page from the menu.",
    noProfessionalTitle: "You aren't a timekeeper yet",
    noProfessionalBody:
      "This page is for people who record time, and you have no timekeeper record. Ask an administrator to create yours under Time › Timekeepers; then it opens as usual.",
    failedTitle: "Couldn't open this page",
    failedBody: "The page couldn't be loaded right now. Try again in a moment.",
    home: "Back to home",
    switchIntro: "If another of your roles has this permission, switch to it here; the page opens if it does:",
    switchTo: "Switch to {name}",
    switchFailed: "Couldn't switch roles. Try again.",
    stillForbidden: "The {name} role can't open this page either.",
  },
  es: {
    forbiddenTitle: "Sin acceso",
    forbiddenBody: "Tu perfil activo ({profile}) no abre esta página. Necesita uno de estos permisos:",
    forbiddenBodyNoProfile: "Tu perfil no abre esta página. Necesita uno de estos permisos:",
    forbiddenNext:
      "Si tienes otro perfil con él, cambia de perfil arriba a la derecha. Si no, pide a un administrador del despacho que lo incluya en uno de tus perfiles (Administración › Perfiles).",
    notFoundTitle: "Página no encontrada",
    notFoundBody: "No hay nada en esta dirección. Revisa el enlace o vuelve al inicio y elige la página en el menú.",
    noProfessionalTitle: "Todavía no eres un profesional",
    noProfessionalBody:
      "Esta página es de quien registra horas, y no tienes un registro de profesional. Pide a un administrador que cree el tuyo en Tiempo › Profesionales; después se abre con normalidad.",
    failedTitle: "No se pudo abrir",
    failedBody: "No se pudo cargar la página ahora. Inténtalo de nuevo en un momento.",
    home: "Volver al inicio",
    switchIntro: "Si otro de tus perfiles tiene este permiso, cambia a él aquí; la página se abre si lo tiene:",
    switchTo: "Cambiar a {name}",
    switchFailed: "No se pudo cambiar de perfil. Inténtalo de nuevo.",
    stillForbidden: "El perfil {name} tampoco abre esta página.",
  },
});

export type Unavailable =
  | { reason: "forbidden"; permissions: readonly Permission[] }
  | { reason: "not-found" }
  | { reason: "no-professional" }
  | { reason: "failed" };

/**
 * What a whole page shows instead of itself when the User can't use it (docs/ux/reference-patterns.md, "disabled actions say
 * why"): a heading, what is missing in the User's words and what to do next, never an HTTP status. The page-level sibling of
 * RecordUnavailable: a Permission the Active Profile lacks (named as Administração › Perfis names it), no Professional for a
 * page about one's own time, nothing at the address, or a load that failed.
 */
export function PageUnavailable(props: Unavailable) {
  const { m, format } = useI18n(messages);
  const { m: pm } = useI18n(profileMessages);
  const { access } = useAccess();
  const profile = access?.activeProfile?.name;
  const [icon, title, body] =
    props.reason === "forbidden"
      ? ["lock", m.forbiddenTitle, profile ? format(m.forbiddenBody, { profile }) : m.forbiddenBodyNoProfile]
      : props.reason === "not-found"
        ? ["search_off", m.notFoundTitle, m.notFoundBody]
        : props.reason === "no-professional"
          ? ["badge", m.noProfessionalTitle, m.noProfessionalBody]
          : ["error_outline", m.failedTitle, m.failedBody];
  return (
    <div className="flex flex-col gap-4" data-testid="page-unavailable" data-reason={props.reason}>
      <h1 className="text-xl font-semibold">{title}</h1>
      {/* Only the reason is announced; the heading is what the shell focuses on a new page. */}
      <div role="status">
        <EmptyState
          icon={icon}
          title={body}
          action={
            <div className="flex flex-col items-center gap-3">
              {props.reason === "forbidden" && (
                <>
                  <ul className="flex flex-col gap-1 text-sm">
                    {props.permissions.map((p) => (
                      <li key={p} className="font-semibold">
                        {(pm as Record<string, string>)[`permission.${p}`] ?? p}
                      </li>
                    ))}
                  </ul>
                  <p className="max-w-md text-sm text-muted-foreground">{m.forbiddenNext}</p>
                  <SwitchProfile />
                </>
              )}
              <Link to="/" className="text-primary underline-offset-2 hover:underline">
                <Icon name="arrow_back" size="sm" /> {m.home}
              </Link>
            </div>
          }
        />
      </div>
    </div>
  );
}

/**
 * The User's other Profiles as direct "Trocar para …" actions, so a User who holds the Permission in another Profile gets there
 * in one click (the page then opens where it is; the shell checks again). Which Profile grants it isn't known in the browser
 * (`/api/me/access` names Profiles, not their Permissions), so every other one is offered and a switch that doesn't help says so.
 */
function SwitchProfile() {
  const { m, format } = useI18n(messages);
  const { access, switchProfile } = useAccess();
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const others = access?.profiles.filter((p) => p.id !== access.activeProfile?.id) ?? [];
  if (others.length === 0) return null;
  return (
    <div className="flex max-w-md flex-col items-center gap-2">
      <p className="text-sm text-muted-foreground">{m.switchIntro}</p>
      <div className="flex flex-wrap justify-center gap-2">
        {others.map((p) => (
          <Button
            key={p.id}
            variant="outline"
            size="sm"
            disabled={busy}
            data-testid={`page-switch-profile-${p.builtInKey ?? p.id}`}
            onClick={() => {
              setBusy(true);
              setMessage(null);
              void switchProfile(p.id).then((ok) => {
                setBusy(false);
                // On success the shell checks the page again: it opens, or this state stays and says the new Profile can't either.
                setMessage(ok ? format(m.stillForbidden, { name: p.name }) : m.switchFailed);
              });
            }}
          >
            <Icon name="badge" size="sm" /> {format(m.switchTo, { name: p.name })}
          </Button>
        ))}
      </div>
      {message && (
        <p role="status" className="text-sm">
          {message}
        </p>
      )}
    </div>
  );
}
